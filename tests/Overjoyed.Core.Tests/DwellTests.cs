using Microsoft.Extensions.Time.Testing;
using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public class DwellTests
{
    private static readonly Signal NorthPress = new("dial.north", SignalKind.Press);
    private static readonly Signal NorthRelease = new("dial.north", SignalKind.Release);
    private static readonly Signal EastPress = new("dial.east", SignalKind.Press);
    private static readonly Signal EastRelease = new("dial.east", SignalKind.Release);

    private readonly FakeTimeProvider _clock = new();
    private readonly DialInput _dial;
    private readonly List<Signal> _signals = new();

    public DwellTests()
    {
        _dial = new DialInput(_clock) { DwellTime = TimeSpan.FromMilliseconds(500) };
        _dial.SignalRaised += _signals.Add;
    }

    private void Advance(int milliseconds) => _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
    private void North() => _dial.PointerMoved(0, -100);
    private void East() => _dial.PointerMoved(100, 0);
    private void Centre() => _dial.PointerMoved(0, 0);

    [Fact]
    public void Dwell_is_off_by_default()
    {
        var dial = new DialInput();
        Assert.Equal(TimeSpan.Zero, dial.DwellTime);
        Assert.Same(TimeProvider.System, dial.Time);
    }

    [Fact]
    public void With_dwell_off_a_fake_clock_changes_nothing()
    {
        var dial = new DialInput(_clock);
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;

        dial.PointerMoved(0, -100);

        Assert.Equal(new[] { NorthPress }, signals);
        Assert.Equal(0, dial.CurrentSlice);
        Assert.Null(dial.PendingDwell);
    }

    [Fact]
    public void A_slice_presses_only_after_the_dwell_time()
    {
        North();
        Assert.Empty(_signals);
        Assert.Null(_dial.CurrentSlice);

        Advance(499);
        Assert.Empty(_signals);

        Advance(1);
        Assert.Equal(new[] { NorthPress }, _signals);
        Assert.Equal(0, _dial.CurrentSlice);
        Assert.Null(_dial.PendingDwell);
    }

    [Fact]
    public void Leaving_before_the_dwell_time_sends_nothing()
    {
        North();
        Advance(400);
        _dial.PointerLeft();
        Advance(1000);

        Assert.Empty(_signals);
        Assert.Null(_dial.CurrentSlice);
    }

    [Fact]
    public void Going_into_the_dead_zone_before_the_dwell_time_sends_nothing()
    {
        North();
        Advance(400);
        Centre();
        Advance(1000);

        Assert.Empty(_signals);
    }

    [Fact]
    public void Switching_slices_starts_the_wait_again()
    {
        North();
        Advance(300);
        East();
        Advance(300); // 600 ms since north, only 300 in east
        Assert.Empty(_signals);

        Advance(200);
        Assert.Equal(new[] { EastPress }, _signals);
    }

    [Fact]
    public void Coming_back_to_a_slice_starts_the_wait_again()
    {
        North();
        Advance(400);
        Centre();
        North();
        Advance(400);
        Assert.Empty(_signals);

        Advance(100);
        Assert.Equal(new[] { NorthPress }, _signals);
    }

    [Fact]
    public void Moving_inside_the_same_slice_does_not_restart_the_wait()
    {
        North();
        Advance(300);
        _dial.PointerMoved(10, -90);
        Advance(200);

        Assert.Equal(new[] { NorthPress }, _signals);
    }

    [Fact]
    public void Leaving_after_the_press_releases()
    {
        North();
        Advance(500);
        East();

        Assert.Equal(new[] { NorthPress, NorthRelease }, _signals);
        Advance(500);
        Assert.Equal(new[] { NorthPress, NorthRelease, EastPress }, _signals);

        _dial.PointerLeft();
        Assert.Equal(new[] { NorthPress, NorthRelease, EastPress, EastRelease }, _signals);
    }

    [Fact]
    public void Stop_cancels_a_waiting_slice()
    {
        North();
        Advance(400);
        _dial.Stop();
        Advance(1000);

        Assert.Empty(_signals);
        Assert.Null(_dial.PendingDwell);
    }

    [Fact]
    public void Stop_releases_a_pressed_slice()
    {
        North();
        Advance(500);
        _dial.Stop();
        Advance(1000);

        Assert.Equal(new[] { NorthPress, NorthRelease }, _signals);
    }

    [Fact]
    public void PendingDwell_says_which_slice_is_waiting_and_how_far_it_has_got()
    {
        var start = _clock.GetUtcNow();
        East();

        var dwell = Assert.IsType<DialDwell>(_dial.PendingDwell);
        Assert.Equal(1, dwell.Slice);
        Assert.Equal(start, dwell.StartedAt);
        Assert.Equal(start.AddMilliseconds(500), dwell.EndsAt);

        Advance(250);
        Assert.Equal(0.5, dwell.ProgressAt(_clock.GetUtcNow()), precision: 6);
        Assert.Equal(1.0, dwell.ProgressAt(_clock.GetUtcNow().AddSeconds(5)));
        Assert.Equal(0.0, dwell.ProgressAt(start.AddSeconds(-1)));
    }

    [Fact]
    public void StateChanged_is_raised_when_waiting_pressing_and_releasing()
    {
        int changes = 0;
        _dial.StateChanged += () => changes++;

        North();         // waiting
        Assert.Equal(1, changes);
        Advance(500);    // pressed
        Assert.Equal(2, changes);
        _dial.PointerMoved(10, -90); // same slice: no change
        Assert.Equal(2, changes);
        _dial.PointerLeft(); // released
        Assert.Equal(3, changes);
        _dial.PointerLeft(); // nothing to do
        Assert.Equal(3, changes);
    }

    [Fact]
    public void Changing_the_dwell_time_restarts_a_waiting_slice()
    {
        North();
        Advance(400);
        _dial.DwellTime = TimeSpan.FromMilliseconds(800);
        Advance(700);
        Assert.Empty(_signals);

        Advance(100);
        Assert.Equal(new[] { NorthPress }, _signals);
    }

    [Fact]
    public void Turning_dwell_off_presses_a_waiting_slice_at_once()
    {
        North();
        Advance(100);
        _dial.DwellTime = TimeSpan.Zero;

        Assert.Equal(new[] { NorthPress }, _signals);
        Advance(1000);
        Assert.Equal(new[] { NorthPress }, _signals);
    }

    [Fact]
    public void Turning_dwell_on_keeps_a_pressed_slice_pressed()
    {
        var dial = new DialInput(_clock);
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;
        dial.PointerMoved(0, -100);

        dial.DwellTime = TimeSpan.FromMilliseconds(500);
        Advance(1000);

        Assert.Equal(new[] { NorthPress }, signals);
        Assert.Equal(0, dial.CurrentSlice);
    }

    [Fact]
    public void A_negative_dwell_time_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _dial.DwellTime = TimeSpan.FromMilliseconds(-1));

    [Fact]
    public void A_handler_that_throws_on_the_timer_does_not_escape()
    {
        _dial.SignalRaised += _ => throw new InvalidOperationException("output broke");
        North();

        Advance(500); // would throw out of Advance if the dial let it through

        Assert.Equal(new[] { NorthPress }, _signals);
        // Off the timer, a throwing handler reaches the caller, as it did before dwell existed.
        Assert.Throws<InvalidOperationException>(() => _dial.PointerLeft());
        Assert.Null(_dial.CurrentSlice);
    }

    [Fact]
    public void With_the_real_clock_the_press_comes_from_the_timer()
    {
        var dial = new DialInput { DwellTime = TimeSpan.FromMilliseconds(20) };
        using var pressed = new ManualResetEventSlim();
        dial.SignalRaised += signal => { if (signal.Kind == SignalKind.Press) pressed.Set(); };

        dial.PointerMoved(0, -100);

        Assert.True(pressed.Wait(TimeSpan.FromSeconds(10)), "no press within 10 seconds");
        Assert.Equal(0, dial.CurrentSlice);
        dial.Stop();
    }

    [Fact]
    public void A_dwell_press_that_fails_is_reported()
    {
        Exception? reported = null;
        _dial.SignalRaised += signal => { if (signal.Kind == SignalKind.Press) throw new InvalidOperationException("pad gone"); };
        _dial.DwellPressFailed += ex => reported = ex;

        North();
        Advance(500);

        Assert.Equal("pad gone", reported?.Message);
    }

    [Fact]
    public void A_timer_that_fires_after_it_was_cancelled_presses_nothing()
    {
        // Real timers can fire just after Dispose (the callback was already waiting for the lock). A fake clock never
        // does, so this one ignores Dispose: the old slice's timer still fires.
        var clock = new FakeTimeProvider();
        var dial = new DialInput(new TimersIgnoreDispose(clock)) { DwellTime = TimeSpan.FromMilliseconds(500) };
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;

        dial.PointerMoved(0, -100);                       // North: its timer is due at 500 ms
        clock.Advance(TimeSpan.FromMilliseconds(400));
        dial.PointerMoved(100, 0);                        // East: North's timer is cancelled, East's is due at 900 ms
        clock.Advance(TimeSpan.FromMilliseconds(100));    // North's stale timer fires anyway
        Assert.Empty(signals);

        clock.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(new[] { EastPress }, signals);
    }

    /// <summary>Hands out timers whose Dispose does nothing, like a real timer that already fired.</summary>
    private sealed class TimersIgnoreDispose(TimeProvider inner) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();
        public override long GetTimestamp() => inner.GetTimestamp();
        public override long TimestampFrequency => inner.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new Timer(inner.CreateTimer(callback, state, dueTime, period));

        private sealed class Timer(ITimer inner) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(dueTime, period);
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Fact]
    public void A_dwell_time_too_long_for_a_timer_is_refused_and_changes_nothing()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _dial.DwellTime = TimeSpan.FromDays(100));
        Assert.Equal(TimeSpan.FromMilliseconds(500), _dial.DwellTime);
    }
}
