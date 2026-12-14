using Microsoft.Extensions.Time.Testing;
using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

/// <summary>A pretend output with two sticks, recording calls like FakeOutput.</summary>
internal sealed class FakePadOutput : IOutputModule, IHasMoveControls
{
    public List<string> Calls { get; } = new();
    public Exception? FailOnPress { get; set; }
    public Exception? FailOnMove { get; set; }
    public Exception? FailOnRelease { get; set; }
    public Exception? FailOnCentre { get; set; }
    public string Id => "pad";
    public string DisplayName => "Fake pad";
    public IReadOnlyList<string> Controls { get; } = new[] { "A", "B", "LeftStick", "RightStick" };
    public IReadOnlyList<string> MoveControls { get; } = new[] { "LeftStick", "RightStick" };
    public void Start() { }
    public void Stop() { }
    public void Press(string control)
    {
        if (FailOnPress is not null) throw FailOnPress;
        Calls.Add($"press {control}");
    }
    public void Release(string control)
    {
        Calls.Add($"release {control}");
        if (FailOnRelease is not null) throw FailOnRelease;
    }
    public void Move(string control, float x, float y)
    {
        // FailOnMove only fails real moves, so a test can still see the stick being centred.
        if (FailOnMove is not null && (x != 0 || y != 0)) throw FailOnMove;
        if (FailOnCentre is not null && x == 0 && y == 0)
        {
            Calls.Add($"move {control} 0 0");
            throw FailOnCentre;
        }
        Calls.Add(FormattableString.Invariant($"move {control} {x} {y}"));
    }
}

public class OutputTesterTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly FakePadOutput _pad = new();
    private readonly List<string> _status = new();
    private readonly List<bool> _sending = new();
    private readonly OutputTester _tester;

    public OutputTesterTests()
    {
        _tester = new OutputTester(_clock)
        {
            HoldTime = TimeSpan.FromSeconds(1),
            StepTime = TimeSpan.FromMilliseconds(100),
            TickTime = TimeSpan.FromMilliseconds(50),
        };
        _tester.Status += _status.Add;
        _tester.SendingChanged += _sending.Add;
    }

    private void Advance(int milliseconds) => _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));

    // Advance in small steps, the way real time passes, so every tick fires.
    private void AdvanceInSteps(int milliseconds, int step = 10)
    {
        for (int t = 0; t < milliseconds; t += step) Advance(step);
    }

    [Fact]
    public void Holds_a_button_for_the_hold_time_then_releases_it()
    {
        _tester.Try(_pad, "A");

        Assert.Equal(new[] { "press A" }, _pad.Calls);
        Advance(999);
        Assert.Equal(new[] { "press A" }, _pad.Calls);
        Advance(1);

        Assert.Equal(new[] { "press A", "release A" }, _pad.Calls);
        Assert.Equal(new[] { "Holding A for 1 second.", "Done: A." }, _status);
    }

    [Fact]
    public void Waits_first_when_asked()
    {
        _tester.Try(_pad, "A", wait: TimeSpan.FromSeconds(3));

        Advance(2999);
        Assert.Empty(_pad.Calls);
        Assert.Equal("Trying A in 3 seconds. Switch to the program you want to test.", Assert.Single(_status));

        Advance(1);
        Assert.Equal(new[] { "press A" }, _pad.Calls);
        Advance(1000);
        Assert.Equal(new[] { "press A", "release A" }, _pad.Calls);
    }

    [Fact]
    public void Moves_a_stick_up_right_down_left_then_centres_it()
    {
        _tester.Try(_pad, "LeftStick");
        AdvanceInSteps(400);

        // Each direction is repeated every tick; collapse the repeats to see the order.
        var distinct = _pad.Calls.Where((call, i) => i == 0 || call != _pad.Calls[i - 1]).ToList();
        Assert.Equal(new[]
        {
            "move LeftStick 0 -1", "move LeftStick 1 0", "move LeftStick 0 1", "move LeftStick -1 0", "move LeftStick 0 0",
        }, distinct);
        Assert.DoesNotContain(_pad.Calls, c => c.StartsWith("press") || c.StartsWith("release"));
        Assert.Equal(new[] { "Moving LeftStick up.", "Moving LeftStick right.", "Moving LeftStick down.", "Moving LeftStick left.", "Done: LeftStick." }, _status);
    }

    [Fact]
    public void Each_direction_is_repeated_every_tick_so_a_cursor_keeps_moving()
    {
        _tester.Try(_pad, "LeftStick");
        AdvanceInSteps(400);

        // 100 ms per direction at one Move per 50 ms tick: 2 Moves per direction, plus the final centre.
        Assert.Equal(2, _pad.Calls.Count(c => c == "move LeftStick 0 -1"));
        Assert.Equal(2, _pad.Calls.Count(c => c == "move LeftStick -1 0"));
        Assert.Equal("move LeftStick 0 0", _pad.Calls[^1]);
    }

    [Fact]
    public void Stop_releases_a_held_button_straight_away()
    {
        _tester.Try(_pad, "A");
        Advance(300);

        _tester.Stop();

        Assert.Equal(new[] { "press A", "release A" }, _pad.Calls);
        Assert.Equal("Stopped A.", _status[^1]);
    }

    [Fact]
    public void Stop_centres_a_stick_straight_away()
    {
        _tester.Try(_pad, "RightStick");
        Advance(10);

        _tester.Stop();

        Assert.Equal("move RightStick 0 0", _pad.Calls[^1]);
        Assert.Equal("Stopped RightStick.", _status[^1]);
    }

    [Fact]
    public void Stopping_during_the_wait_presses_nothing()
    {
        _tester.Try(_pad, "A", wait: TimeSpan.FromSeconds(3));
        Advance(1000);

        _tester.Stop();
        Advance(5000);

        Assert.Empty(_pad.Calls);
        Assert.Empty(_sending);
        Assert.Equal("Stopped A.", _status[^1]);
    }

    [Fact]
    public void A_new_try_stops_the_previous_one_first()
    {
        _tester.Try(_pad, "A");
        Advance(200);

        _tester.Try(_pad, "B");
        Advance(1000);

        Assert.Equal(new[] { "press A", "release A", "press B", "release B" }, _pad.Calls);
    }

    [Fact]
    public void Stop_with_nothing_running_does_nothing()
    {
        _tester.Stop();
        Assert.Empty(_pad.Calls);
        Assert.Empty(_status);
    }

    [Fact]
    public void Sending_is_on_only_while_the_output_is_driven()
    {
        var log = new List<string>();
        _tester.SendingChanged += on => log.Add(on ? "sending on" : "sending off");
        var pad = new FakePadOutput();
        // Interleave the pad's calls with the sending events in one list.
        _tester.Try(new LoggingOutput(pad, log), "A", wait: TimeSpan.FromSeconds(1));

        Advance(1000);
        Advance(1000);

        Assert.Equal(new[] { "sending on", "press A", "release A", "sending off" }, log);
    }

    [Fact]
    public void An_output_error_is_reported_not_thrown()
    {
        _pad.FailOnPress = new InvalidOperationException("driver missing");

        _tester.Try(_pad, "A");

        Assert.Equal("A failed: driver missing", _status[^1]);
        Assert.Equal(new[] { true, false }, _sending);
    }

    [Fact]
    public void Is_busy_while_waiting_or_running_and_not_after()
    {
        Assert.False(_tester.IsBusy);
        _tester.Try(_pad, "A", wait: TimeSpan.FromSeconds(1));
        Assert.True(_tester.IsBusy);
        Advance(1000);
        Assert.True(_tester.IsBusy);
        Advance(1000);
        Assert.False(_tester.IsBusy);
    }

    [Fact]
    public void A_stopped_try_does_nothing_more_when_its_time_comes()
    {
        _tester.Try(_pad, "A");
        _tester.Stop();
        Advance(5000);

        Assert.Equal(new[] { "press A", "release A" }, _pad.Calls);
    }

    [Fact]
    public void An_error_while_holding_still_releases()
    {
        var pad = new FakePadOutput();
        _tester.Try(pad, "LeftStick");
        pad.FailOnMove = new InvalidOperationException("unplugged");

        Advance(50); // the next tick's Move fails

        Assert.Equal("LeftStick failed: unplugged", _status[^1]);
        Assert.Equal("move LeftStick 0 0", pad.Calls[^1]);
        Assert.False(_tester.IsBusy);
        Assert.Equal(new[] { true, false }, _sending);
    }

    [Fact]
    public void Stopping_mid_hold_or_mid_sweep_turns_sending_off_once()
    {
        _tester.Try(_pad, "A");
        _tester.Stop();
        _tester.Try(_pad, "LeftStick");
        Advance(60);
        _tester.Stop();

        Assert.Equal(new[] { true, false, true, false }, _sending);
    }

    [Fact]
    public void A_release_that_fails_during_Stop_is_reported_and_the_tester_is_free_again()
    {
        _pad.FailOnRelease = new InvalidOperationException("pad gone");
        _tester.Try(_pad, "A");

        _tester.Stop();

        Assert.Equal(new[] { "press A", "release A" }, _pad.Calls);
        Assert.Equal("A failed: pad gone", _status[^1]);
        Assert.Equal(new[] { true, false }, _sending);
        Assert.False(_tester.IsBusy);
    }

    [Fact]
    public void Centring_that_fails_during_Stop_is_reported_and_the_tester_is_free_again()
    {
        _pad.FailOnCentre = new InvalidOperationException("pad gone");
        _tester.Try(_pad, "LeftStick");

        _tester.Stop();

        Assert.Equal("LeftStick failed: pad gone", _status[^1]);
        Assert.Equal(new[] { true, false }, _sending);
        Assert.False(_tester.IsBusy);
    }

    [Fact]
    public void A_new_try_mid_sweep_centres_the_old_stick_first()
    {
        _tester.Try(_pad, "LeftStick");
        Advance(60);

        _tester.Try(_pad, "RightStick");

        var centred = _pad.Calls.IndexOf("move LeftStick 0 0");
        var firstRight = _pad.Calls.FindIndex(c => c.StartsWith("move RightStick"));
        Assert.True(centred >= 0 && centred < firstRight, string.Join(", ", _pad.Calls));
    }

    [Fact]
    public void Stop_called_from_a_status_handler_mid_sweep_still_leaves_the_stick_centred()
    {
        _tester.Status += message => { if (message == "Moving LeftStick right.") _tester.Stop(); };

        _tester.Try(_pad, "LeftStick");
        AdvanceInSteps(400);

        Assert.Equal("move LeftStick 0 0", _pad.Calls[^1]);
        Assert.False(_tester.IsBusy);
        Assert.Equal("Stopped LeftStick.", _status[^1]);
    }

    [Fact]
    public void Try_called_from_a_sending_handler_releases_the_first_control()
    {
        var once = true;
        _tester.SendingChanged += on =>
        {
            if (on && once) { once = false; _tester.Try(_pad, "B"); }
        };

        _tester.Try(_pad, "A");
        Advance(1000);

        Assert.Equal(new[] { "press A", "release A", "press B", "release B" }, _pad.Calls);
        Assert.False(_tester.IsBusy);
    }

    [Fact]
    public void A_handler_that_throws_does_not_stop_the_try()
    {
        _tester.Status += _ => throw new InvalidOperationException("bad handler");
        _tester.SendingChanged += _ => throw new InvalidOperationException("bad handler");

        _tester.Try(_pad, "A");
        Advance(1000);

        Assert.Equal(new[] { "press A", "release A" }, _pad.Calls);
        Assert.Equal("Done: A.", _status[^1]);
    }

    [Fact]
    public void Short_times_are_described_in_milliseconds()
    {
        var tester = new OutputTester(_clock) { HoldTime = TimeSpan.FromMilliseconds(30) };
        var status = new List<string>();
        tester.Status += status.Add;

        tester.Try(_pad, "A");

        Assert.Equal("Holding A for 30 milliseconds.", status[0]);
    }

    [Fact]
    public void Random_tries_and_stops_with_the_real_clock_leave_nothing_held()
    {
        var tester = new OutputTester(TimeProvider.System)
        {
            HoldTime = TimeSpan.FromMilliseconds(5),
            StepTime = TimeSpan.FromMilliseconds(3),
            TickTime = TimeSpan.FromMilliseconds(1),
        };
        var pad = new FakePadOutput();
        var sending = new List<bool>();
        tester.SendingChanged += sending.Add; // raised one at a time, under the tester's lock
        var random = new Random(12345);
        var controls = new[] { "A", "B", "LeftStick", "RightStick" };

        for (int i = 0; i < 200; i++)
        {
            if (random.Next(4) == 0) tester.Stop();
            else tester.Try(pad, controls[random.Next(controls.Length)]);
            Thread.Sleep(random.Next(3));
        }
        tester.Stop();

        Assert.False(tester.IsBusy);
        List<string> calls;
        lock (pad.Calls) calls = pad.Calls.ToList();
        foreach (var button in new[] { "A", "B" })
            Assert.Equal(calls.Count(c => c == $"press {button}"), calls.Count(c => c == $"release {button}"));
        foreach (var stick in new[] { "LeftStick", "RightStick" })
        {
            var last = calls.LastOrDefault(c => c.StartsWith($"move {stick}"));
            Assert.True(last is null || last == $"move {stick} 0 0", $"{stick} was left at '{last}'");
        }
        Assert.Equal(sending.Count(on => on), sending.Count(on => !on));
    }

    [Fact]
    public void Works_with_the_real_clock()
    {
        var tester = new OutputTester(TimeProvider.System) { HoldTime = TimeSpan.FromMilliseconds(20) };
        var pad = new FakePadOutput();

        tester.Try(pad, "A");

        Assert.True(SpinWait.SpinUntil(() => !tester.IsBusy, TimeSpan.FromSeconds(5)), "The try never finished.");
        Assert.Equal(new[] { "press A", "release A" }, pad.Calls);
    }

    [Fact]
    public void Move_controls_come_from_IHasMoveControls_and_ignore_case()
    {
        Assert.True(OutputTester.IsMoveControl(_pad, "LeftStick"));
        Assert.True(OutputTester.IsMoveControl(_pad, "leftstick"));
        Assert.False(OutputTester.IsMoveControl(_pad, "A"));
        Assert.False(OutputTester.IsMoveControl(new FakeOutput(), "LeftStick"));
    }

    [Fact]
    public void Hold_time_is_described_in_seconds()
    {
        var tester = new OutputTester(_clock) { HoldTime = TimeSpan.FromSeconds(1.5) };
        var status = new List<string>();
        tester.Status += status.Add;

        tester.Try(_pad, "A");
        Advance(1500);

        Assert.Equal("Holding A for 1.5 seconds.", status[0]);
    }

    /// <summary>Passes calls to another output and writes them into a shared log.</summary>
    private sealed class LoggingOutput(FakePadOutput inner, List<string> log) : IOutputModule, IHasMoveControls
    {
        public string Id => inner.Id;
        public string DisplayName => inner.DisplayName;
        public IReadOnlyList<string> Controls => inner.Controls;
        public IReadOnlyList<string> MoveControls => inner.MoveControls;
        public void Start() { }
        public void Stop() { }
        public void Press(string control) => log.Add($"press {control}");
        public void Release(string control) => log.Add($"release {control}");
        public void Move(string control, float x, float y) => log.Add($"move {control}");
    }

    [Fact]
    public void A_wall_clock_change_doesnt_keep_a_stick_pushed()
    {
        // The wall clock is stuck (as if Windows had just set it back); the steady clock and timers carry on.
        var tester = new OutputTester(new FrozenWallClock(_clock))
        {
            StepTime = TimeSpan.FromMilliseconds(100),
            TickTime = TimeSpan.FromMilliseconds(50),
        };
        var pad = new FakePadOutput();

        tester.Try(pad, "LeftStick");
        for (int t = 0; t < 1000; t += 10) Advance(10);

        Assert.False(tester.IsBusy);
        Assert.Equal("move LeftStick 0 0", pad.Calls[^1]);
    }

    private sealed class FrozenWallClock(TimeProvider inner) : TimeProvider
    {
        private readonly DateTimeOffset _now = inner.GetUtcNow();
        public override DateTimeOffset GetUtcNow() => _now;
        public override long GetTimestamp() => inner.GetTimestamp();
        public override long TimestampFrequency => inner.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            inner.CreateTimer(callback, state, dueTime, period);
    }
}
