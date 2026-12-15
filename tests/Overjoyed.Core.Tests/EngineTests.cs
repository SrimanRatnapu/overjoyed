using Microsoft.Extensions.Time.Testing;
using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

/// <summary>A pretend output that just writes down what it was asked to do.</summary>
internal sealed class FakeOutput : IOutputModule
{
    public FakeOutput(string id = "fake") => Id = id;

    public List<string> Calls { get; } = new();
    public string Id { get; }
    public string DisplayName => "Fake";
    public IReadOnlyList<string> Controls => Array.Empty<string>();

    public void Start() => Calls.Add("start");
    public void Stop() => Calls.Add("stop");
    public void Press(string control) => Calls.Add($"press {control}");
    public void Release(string control) => Calls.Add($"release {control}");
    public void Move(string control, float x, float y) => Calls.Add(FormattableString.Invariant($"move {control} {x} {y}"));
}

/// <summary>A pretend input the tests can "press".</summary>
internal sealed class FakeInput : IInputModule
{
    public string Id => "fake";
    public string DisplayName => "Fake";
    public IReadOnlyList<string> Triggers => Array.Empty<string>();
    public event Action<Signal>? SignalRaised;
    public void Start() { }
    public void Stop() { }
    public void Raise(Signal signal) => SignalRaised?.Invoke(signal);
}

public class EngineTests
{
    private readonly FakeTimeProvider _clock = new();

    private (Engine engine, FakeOutput output) Setup(Behavior behavior, float scale = 1f)
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.Start(); // the engine ignores signals unless it runs
        output.Calls.Clear();
        engine.UseLayout(new Layout
        {
            Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "A", Behavior = behavior, Scale = scale } },
        });
        return (engine, output);
    }

    [Fact]
    public void Hold_presses_then_releases()
    {
        var (engine, output) = Setup(Behavior.Hold);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Hold_ignores_a_second_press_while_held()
    {
        var (engine, output) = Setup(Behavior.Hold);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Press));

        Assert.Equal(new[] { "press A" }, output.Calls);
    }

    [Fact]
    public void Tap_holds_for_the_tap_time_so_games_see_it()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        Assert.Equal(new[] { "press A" }, output.Calls); // the trigger's release doesn't matter for a tap

        _clock.Advance(TimeSpan.FromMilliseconds(49));
        Assert.Equal(new[] { "press A" }, output.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_second_tap_before_the_first_ends_is_a_second_press()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(20));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        for (int t = 0; t < 200; t += 10) _clock.Advance(TimeSpan.FromMilliseconds(10)); // time passes in small steps

        Assert.Equal(new[] { "press A", "release A", "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Switching_layout_lets_go_of_a_tap_and_its_timer_does_nothing_later()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.UseLayout(Layout.Empty);
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Switching_layout_centres_a_stick_that_was_pushed()
    {
        var (engine, output) = Setup(Behavior.Hold);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.stick", Output = "fake", Control = "LeftStick" } } });

        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.UseLayout(Layout.Empty);

        Assert.Equal(new[] { "move LeftStick 1 0", "move LeftStick 0 0" }, output.Calls);
    }

    [Fact]
    public void A_stick_already_back_in_the_centre_isnt_centred_again()
    {
        var (engine, output) = Setup(Behavior.Hold);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.stick", Output = "fake", Control = "LeftStick" } } });

        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 0, 0));
        engine.UseLayout(Layout.Empty);

        Assert.Equal(new[] { "move LeftStick 1 0", "move LeftStick 0 0" }, output.Calls);
    }

    [Fact]
    public void An_output_that_fails_to_release_doesnt_leave_other_keys_stuck_or_block_Stop()
    {
        var pad = new FailingOutput("pad") { FailRelease = true };
        var keyboard = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { pad, keyboard }, time: _clock);
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.UseLayout(new Layout
        {
            Bindings =
            {
                new Binding { Trigger = "dial.north", Output = "pad", Control = "A" },
                new Binding { Trigger = "dial.north", Output = "keyboard", Control = "W" },
            },
        });
        engine.Start();
        engine.Handle(new Signal("dial.north", SignalKind.Press));

        engine.Stop();
        engine.Stop(); // a second Stop (or layout switch) doesn't throw again

        Assert.Contains("release W", keyboard.Calls);
        Assert.Contains("stop", keyboard.Calls);
        Assert.Contains(logs, l => l.Contains("pad A failed"));
    }

    [Fact]
    public void One_failing_output_doesnt_skip_the_other_bindings_of_a_signal()
    {
        var pad = new FailingOutput("pad") { FailRelease = true };
        var keyboard = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { pad, keyboard }, time: _clock);
        engine.Start(); // the engine ignores signals unless it runs
        keyboard.Calls.Clear();
        engine.UseLayout(new Layout
        {
            Bindings =
            {
                new Binding { Trigger = "dial.north", Output = "pad", Control = "A" },
                new Binding { Trigger = "dial.north", Output = "keyboard", Control = "W" },
            },
        });

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release)); // the pad's release throws: must not escape

        Assert.Equal(new[] { "press W", "release W" }, keyboard.Calls);
    }

    [Fact]
    public void An_output_that_fails_to_stop_doesnt_keep_the_others_running()
    {
        var pad = new FailingOutput("pad") { FailStop = true };
        var keyboard = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { pad, keyboard }, time: _clock);
        engine.Start();

        engine.Stop();

        Assert.Contains("stop", keyboard.Calls);
    }

    [Fact]
    public void A_quick_second_tap_waits_so_a_game_polling_each_frame_sees_two_full_presses()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(30));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        Assert.Equal(new[] { "press A" }, output.Calls);              // the first isn't cut short...
        _clock.Advance(TimeSpan.FromMilliseconds(20));
        Assert.Equal(new[] { "press A", "release A" }, output.Calls); // ...it's down its full 50 ms

        _clock.Advance(TimeSpan.FromMilliseconds(39));
        Assert.Equal(2, output.Calls.Count);                          // up for the whole gap
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(new[] { "press A", "release A", "press A" }, output.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(new[] { "press A", "release A", "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_tap_soon_after_the_last_one_ended_still_waits_out_the_gap()
    {
        var (engine, output) = Setup(Behavior.Tap);
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        for (int t = 0; t < 60; t += 5) _clock.Advance(TimeSpan.FromMilliseconds(5)); // up at 50

        engine.Handle(new Signal("dial.north", SignalKind.Press)); // at 60: only 10 ms after letting go
        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
        for (int t = 60; t < 90; t += 5) _clock.Advance(TimeSpan.FromMilliseconds(5));

        Assert.Equal(new[] { "press A", "release A", "press A" }, output.Calls); // at 90
    }

    [Fact]
    public void Every_tap_is_down_its_full_time_and_up_at_least_the_gap_whatever_the_timing()
    {
        var random = new Random(7);
        for (int run = 0; run < 200; run++)
        {
            var output = new TimedOutput(_clock);
            var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
            engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "t", Output = "fake", Control = "A", Behavior = Behavior.Tap } } });
            engine.Start();
            for (int ms = 0; ms < 600; ms++)
            {
                if (random.Next(25) == 0) engine.Handle(new Signal("t", SignalKind.Press));
                _clock.Advance(TimeSpan.FromMilliseconds(1));
            }
            for (int ms = 0; ms < 500; ms++) _clock.Advance(TimeSpan.FromMilliseconds(1));

            var events = output.Events;
            Assert.True(events.Count % 2 == 0, $"run {run}: something is still down");
            for (int i = 0; i < events.Count; i++)
            {
                Assert.Equal(i % 2 == 0 ? "press" : "release", events[i].What);
                if (i % 2 == 1) Assert.Equal(engine.TapTime, events[i].At - events[i - 1].At);
                else if (i > 0) Assert.True(events[i].At - events[i - 1].At >= engine.TapGap, $"run {run}: a gap of {(events[i].At - events[i - 1].At).TotalMilliseconds} ms");
            }
        }
    }

    private sealed class TimedOutput(TimeProvider time) : IOutputModule
    {
        public List<(string What, TimeSpan At)> Events { get; } = new();
        private readonly long _start = time.GetTimestamp();
        public string Id => "fake";
        public string DisplayName => "Fake";
        public IReadOnlyList<string> Controls => new[] { "A" };
        public void Start() { }
        public void Stop() { }
        public void Press(string control) => Events.Add(("press", time.GetElapsedTime(_start)));
        public void Release(string control) => Events.Add(("release", time.GetElapsedTime(_start)));
        public void Move(string control, float x, float y) { }
    }

    [Fact]
    public void Switching_layout_during_a_taps_gap_presses_nothing_more()
    {
        var (engine, output) = Setup(Behavior.Tap);
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Press)); // now waiting out the gap

        engine.UseLayout(Layout.Empty);
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_slice_still_held_keeps_working_after_a_layout_switch()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.Start(); // the engine ignores signals unless it runs
        output.Calls.Clear();
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "W" } } });
        engine.Handle(new Signal("dial.north", SignalKind.Press));

        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "Up" } } });
        engine.Handle(new Signal("dial.north", SignalKind.Release));

        Assert.Equal(new[] { "press W", "release W", "press Up", "release Up" }, output.Calls);
    }

    [Fact]
    public void Taps_and_toggles_arent_repeated_by_a_layout_switch()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.Start(); // the engine ignores signals unless it runs
        output.Calls.Clear();
        engine.Handle(new Signal("dial.north", SignalKind.Press));

        engine.UseLayout(new Layout
        {
            Bindings =
            {
                new Binding { Trigger = "dial.north", Output = "fake", Control = "T", Behavior = Behavior.Tap },
                new Binding { Trigger = "dial.north", Output = "fake", Control = "G", Behavior = Behavior.Toggle },
            },
        });

        Assert.Empty(output.Calls);
    }

    [Fact]
    public void A_stick_still_pushed_keeps_working_after_a_layout_switch()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.Start(); // the engine ignores signals unless it runs
        output.Calls.Clear();
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 0.5f, 0));

        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.stick", Output = "fake", Control = "LeftStick" } } });

        Assert.Equal(new[] { "move LeftStick 0.5 0" }, output.Calls);
    }

    [Fact]
    public void After_Stop_nothing_is_remembered_as_held()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.Start();
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Stop();
        output.Calls.Clear();

        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "W" } } });

        Assert.Empty(output.Calls);
    }

    [Fact]
    public void An_input_that_fails_to_start_is_reported_and_the_rest_still_work()
    {
        var output = new FakeOutput();
        var good = new FakeInput();
        var engine = new Engine(new IInputModule[] { new BrokenInput(), good }, new[] { output }, time: _clock);
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "fake.a", Output = "fake", Control = "W" } } });

        engine.Start();
        good.Raise(new Signal("fake.a", SignalKind.Press));
        engine.Stop();

        Assert.Contains(logs, l => l.Contains("Broken") && l.Contains("unavailable"));
        Assert.Contains("press W", output.Calls);
        Assert.Contains("release W", output.Calls);
    }

    [Fact]
    public void A_processor_that_throws_drops_the_signal_and_says_so()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, new[] { new ThrowingProcessor() }, _clock);
        engine.Start(); // the engine ignores signals unless it runs
        output.Calls.Clear();
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "W" } } });

        engine.Handle(new Signal("dial.north", SignalKind.Press));

        Assert.Empty(output.Calls);
        Assert.Contains(logs, l => l.Contains("processor failed"));
    }

    [Fact]
    public void A_signal_that_arrives_after_Stop_presses_nothing()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.a", Output = "fake", Control = "Space" } } });
        engine.Start();
        engine.Stop();

        engine.Handle(new Signal("pad.a", SignalKind.Press)); // e.g. from a gamepad poll already under way

        Assert.Equal(new[] { "start", "stop" }, output.Calls);
    }

    [Fact]
    public void A_signal_before_Start_doesnt_drive_outputs_that_arent_started()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.a", Output = "fake", Control = "Space" } } });

        engine.Handle(new Signal("pad.a", SignalKind.Press));

        Assert.Empty(output.Calls);
    }

    [Fact]
    public void A_tap_whose_timer_fires_at_once_is_still_released()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock) { TapTime = TimeSpan.Zero };
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.a", Output = "fake", Control = "A", Behavior = Behavior.Tap } } });
        engine.Start();
        output.Calls.Clear();

        engine.Handle(new Signal("pad.a", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_negative_tap_time_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Engine(Array.Empty<IInputModule>(), Array.Empty<IOutputModule>()) { TapTime = TimeSpan.FromMilliseconds(-1) });

    [Fact]
    public void A_Log_handler_that_stops_the_engine_mid_signal_stops_the_rest_of_its_bindings()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { output }, time: _clock);
        engine.UseLayout(new Layout
        {
            Bindings =
            {
                new Binding { Trigger = "pad.a", Output = "missing", Control = "X" }, // logs "unknown output"
                new Binding { Trigger = "pad.a", Output = "fake", Control = "A" },
            },
        });
        engine.Start();
        engine.Log += _ => engine.Stop(); // against the rules, but it mustn't leave A stuck

        engine.Handle(new Signal("pad.a", SignalKind.Press));

        Assert.DoesNotContain("press A", output.Calls);
    }

    [Fact]
    public void A_stick_whose_centring_failed_is_centred_again_by_a_layout_switch()
    {
        var output = new CentreFailsOnce();
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { output }, time: _clock);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.stick", Output = "pad", Control = "LeftStick" } } });
        engine.Start();

        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 0, 0)); // throws this once
        engine.UseLayout(Layout.Empty);

        Assert.Equal(new[] { "move 1 0", "move 0 0 (failed)", "move 0 0" }, output.Calls);
    }

    private sealed class CentreFailsOnce : IOutputModule
    {
        private bool _failed;
        public List<string> Calls { get; } = new();
        public string Id => "pad";
        public string DisplayName => "Pad";
        public IReadOnlyList<string> Controls => Array.Empty<string>();
        public void Start() { }
        public void Stop() { }
        public void Press(string control) { }
        public void Release(string control) { }
        public void Move(string control, float x, float y)
        {
            if (x == 0 && y == 0 && !_failed)
            {
                _failed = true;
                Calls.Add("move 0 0 (failed)");
                throw new InvalidOperationException("pad busy");
            }
            Calls.Add(FormattableString.Invariant($"move {x} {y}"));
        }
    }

    [Fact]
    public void Many_copies_of_one_binding_press_once()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        var layout = new Layout();
        for (int i = 0; i < 1000; i++)
            layout.Bindings.Add(new Binding { Trigger = "dial.north", Output = "fake", Control = i % 2 == 0 ? "Enter" : "ENTER", Behavior = Behavior.Tap });
        engine.UseLayout(layout);
        engine.Start();
        output.Calls.Clear();

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        for (int t = 0; t < 1000; t++) _clock.Advance(TimeSpan.FromMilliseconds(10));

        Assert.Equal(1, output.Calls.Count(c => c.StartsWith("press")));
    }

    [Fact]
    public void A_burst_of_taps_queues_at_most_two_more()
    {
        var (engine, output) = Setup(Behavior.Tap);
        for (int i = 0; i < 50; i++) engine.Handle(new Signal("dial.north", SignalKind.Press)); // within one gap

        for (int t = 0; t < 2000; t += 10) _clock.Advance(TimeSpan.FromMilliseconds(10));

        Assert.Equal(1 + 2, output.Calls.Count(c => c == "press A")); // the first, then 2 queued
    }

    [Fact]
    public void Two_bindings_to_one_key_spelled_differently_share_its_state()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        var layout = new Layout();
        layout.Bindings.Add(new Binding { Trigger = "dial.north", Output = "fake", Control = "Space", Behavior = Behavior.Hold });
        layout.Bindings.Add(new Binding { Trigger = "dial.east", Output = "FAKE", Control = "space", Behavior = Behavior.Hold });
        engine.UseLayout(layout);
        engine.Start();
        output.Calls.Clear();

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.east", SignalKind.Press)); // already down: no second key-down
        engine.Handle(new Signal("dial.east", SignalKind.Release));
        engine.Handle(new Signal("dial.north", SignalKind.Release)); // already up

        Assert.Equal(new[] { "press Space", "release space" }, output.Calls);
    }

    [Fact]
    public void Switching_layout_lets_go_of_keys_the_new_one_doesnt_hold_and_keeps_the_rest_down()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        Binding Hold(string key) => new() { Trigger = "dial.north", Output = "fake", Control = key, Behavior = Behavior.Hold };
        engine.UseLayout(new Layout { Bindings = { Hold("W"), Hold("Shift") } });
        engine.Start();
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        output.Calls.Clear();

        engine.UseLayout(new Layout { Bindings = { Hold("w"), Hold("Space") } });

        Assert.Equal(new[] { "release Shift", "press Space" }, output.Calls); // W stays down: no second key-down
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        Assert.Contains("release w", output.Calls); // let go by the new layout's binding, as it spells it
    }

    private sealed class BrokenInput : IInputModule
    {
        public string Id => "broken";
        public string DisplayName => "Broken";
        public IReadOnlyList<string> Triggers => Array.Empty<string>();
        public event Action<Signal>? SignalRaised { add { } remove { } }
        public void Start() => throw new InvalidOperationException("no driver");
        public void Stop() { }
    }

    private sealed class ThrowingProcessor : IProcessor
    {
        public Signal? Process(Signal signal) => throw new InvalidOperationException("bug");
    }

    // Records like FakeOutput, but each call can be made to throw (e.g. SendInput on the lock screen).
    private sealed class SometimesFailingOutput : IOutputModule
    {
        public bool FailPress { get; set; }
        public bool FailRelease { get; set; }
        public List<string> Calls { get; } = new();
        public string Id => "fake";
        public string DisplayName => "Fake";
        public IReadOnlyList<string> Controls => new[] { "A" };
        public void Start() { }
        public void Stop() { }
        public void Press(string control) { if (FailPress) throw new InvalidOperationException("refused"); Calls.Add($"press {control}"); }
        public void Release(string control) { if (FailRelease) throw new InvalidOperationException("refused"); Calls.Add($"release {control}"); }
        public void Move(string control, float x, float y) { }
    }

    private (Engine, SometimesFailingOutput) SetupFailing(Behavior behavior)
    {
        var output = new SometimesFailingOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "A", Behavior = behavior } } });
        engine.Start();
        return (engine, output);
    }

    private void Tap(Engine engine)
    {
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        for (int t = 0; t < 200; t += 10) _clock.Advance(TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public void A_tap_whose_press_fails_doesnt_leave_the_control_dead()
    {
        var (engine, output) = SetupFailing(Behavior.Tap);
        output.FailPress = true;
        Tap(engine);
        output.FailPress = false;

        Tap(engine);

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_tap_whose_release_fails_is_let_go_again_by_Stop()
    {
        var (engine, output) = SetupFailing(Behavior.Tap);
        output.FailRelease = true;
        Tap(engine);
        output.FailRelease = false;

        engine.Stop();

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_tap_whose_release_fails_is_let_go_by_the_next_tap()
    {
        var (engine, output) = SetupFailing(Behavior.Tap);
        output.FailRelease = true;
        Tap(engine);
        output.FailRelease = false;

        Tap(engine);

        Assert.Equal(new[] { "press A", "release A", "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_queued_tap_whose_press_fails_lets_the_next_tap_start_afresh()
    {
        var (engine, output) = SetupFailing(Behavior.Tap);
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Press)); // queued
        for (int t = 0; t < 60; t += 5) _clock.Advance(TimeSpan.FromMilliseconds(5));
        output.FailPress = true;
        for (int t = 60; t < 100; t += 5) _clock.Advance(TimeSpan.FromMilliseconds(5)); // the queued press fails
        output.FailPress = false;

        Tap(engine);

        Assert.Equal(new[] { "press A", "release A", "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void With_no_tap_time_a_tap_whose_release_fails_is_still_let_go_by_the_next_tap()
    {
        var output = new SometimesFailingOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock) { TapTime = TimeSpan.Zero };
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "A", Behavior = Behavior.Tap } } });
        engine.Start();
        output.FailRelease = true;
        Tap(engine); // the fake clock fires the zero-length release timer inside CreateTimer: it fails
        output.FailRelease = false;

        Tap(engine);
        Tap(engine);

        Assert.Equal("release A", output.Calls[^1]);
    }

    [Theory]
    [InlineData(Behavior.Hold)]
    [InlineData(Behavior.Toggle)]
    public void A_key_whose_release_fails_is_let_go_again_by_Stop(Behavior behavior)
    {
        var (engine, output) = SetupFailing(behavior);
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        output.FailRelease = true;
        if (behavior == Behavior.Toggle) engine.Handle(new Signal("dial.north", SignalKind.Release));
        engine.Handle(new Signal("dial.north", behavior == Behavior.Toggle ? SignalKind.Press : SignalKind.Release));
        output.FailRelease = false;

        engine.Stop();

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Theory]
    [InlineData(Behavior.Hold)]
    [InlineData(Behavior.Toggle)]
    public void A_key_whose_press_fails_can_be_pressed_again(Behavior behavior)
    {
        var (engine, output) = SetupFailing(behavior);
        output.FailPress = true;
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        output.FailPress = false;

        engine.Handle(new Signal("dial.north", SignalKind.Press));

        Assert.Equal(new[] { "press A" }, output.Calls);
    }

    private sealed class FailingOutput(string id) : IOutputModule
    {
        public bool FailRelease { get; init; }
        public bool FailStop { get; init; }
        public string Id => id;
        public string DisplayName => id;
        public IReadOnlyList<string> Controls => Array.Empty<string>();
        public void Start() { }
        public void Stop() { if (FailStop) throw new InvalidOperationException("driver gone"); }
        public void Press(string control) { }
        public void Release(string control) { if (FailRelease) throw new InvalidOperationException("pad gone"); }
        public void Move(string control, float x, float y) { }
    }

    [Fact]
    public void Toggle_holds_until_the_next_press()
    {
        var (engine, output) = Setup(Behavior.Toggle);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        Assert.Equal(new[] { "press A" }, output.Calls);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Move_is_scaled()
    {
        var (engine, output) = Setup(Behavior.Hold, scale: 2f);

        engine.Handle(new Signal("dial.north", SignalKind.Move, 0.5f, -0.25f));

        Assert.Equal(new[] { "move A 1 -0.5" }, output.Calls);
    }

    [Fact]
    public void Unbound_trigger_does_nothing()
    {
        var (engine, output) = Setup(Behavior.Hold);

        engine.Handle(new Signal("dial.south", SignalKind.Press));

        Assert.Empty(output.Calls);
    }

    [Fact]
    public void Switching_layout_releases_held_outputs()
    {
        var (engine, output) = Setup(Behavior.Hold);
        engine.Handle(new Signal("dial.north", SignalKind.Press));

        engine.UseLayout(Layout.Empty);

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Stop_releases_held_outputs_and_stops_listening()
    {
        var input = new FakeInput();
        var output = new FakeOutput();
        var engine = new Engine(new[] { input }, new[] { output });
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "fake.go", Output = "fake", Control = "A" } } });
        engine.Start();

        input.Raise(new Signal("fake.go", SignalKind.Press));
        engine.Stop();
        input.Raise(new Signal("fake.go", SignalKind.Press)); // after Stop: ignored

        Assert.Equal(new[] { "start", "press A", "release A", "stop" }, output.Calls);
    }

    [Fact]
    public void A_processor_can_drop_signals()
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, new[] { new DropEverything() });
        engine.Start(); // the engine ignores signals unless it runs
        output.Calls.Clear();
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "A" } } });

        engine.Handle(new Signal("dial.north", SignalKind.Press));

        Assert.Empty(output.Calls);
    }

    [Fact]
    public void Unknown_output_is_logged_not_thrown()
    {
        var engine = new Engine(Array.Empty<IInputModule>(), Array.Empty<IOutputModule>());
        engine.Start(); // the engine ignores signals unless it runs
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "missing", Control = "A" } } });

        engine.Handle(new Signal("dial.north", SignalKind.Press));

        Assert.Contains(logs, message => message.Contains("missing"));
    }

    [Fact]
    public void A_failing_output_does_not_stop_the_engine_starting()
    {
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { new BrokenOutput() });
        var logs = new List<string>();
        engine.Log += logs.Add;

        engine.Start();

        Assert.Contains(logs, message => message.Contains("unavailable"));
    }

    private sealed class DropEverything : IProcessor
    {
        public Signal? Process(Signal signal) => null;
    }

    private sealed class BrokenOutput : IOutputModule
    {
        public string Id => "broken";
        public string DisplayName => "Broken";
        public IReadOnlyList<string> Controls => Array.Empty<string>();
        public void Start() => throw new InvalidOperationException("driver not installed");
        public void Stop() { }
        public void Press(string control) { }
        public void Release(string control) { }
        public void Move(string control, float x, float y) { }
    }
}
