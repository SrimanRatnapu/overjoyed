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
        East();

        var dwell = Assert.IsType<DialDwell>(_dial.PendingDwell);
        Assert.Equal(1, dwell.Slice);
        Assert.Equal(TimeSpan.FromMilliseconds(500), dwell.Length);
        Assert.Equal(0.0, dwell.Progress(_clock));

        Advance(250);
        Assert.Equal(0.5, dwell.Progress(_clock), precision: 6);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1.0, dwell.Progress(_clock));
        Assert.Equal(1.0, (dwell with { Length = TimeSpan.Zero }).Progress(_clock));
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

    // ---- Hysteresis and grace (found by the gameplay hunt: twitches at an edge dropped held directions) ----

    private static (double X, double Y) At(double degrees, double radius = 100)
    {
        var rad = degrees * Math.PI / 180;
        return (radius * Math.Sin(rad), -radius * Math.Cos(rad));
    }

    [Fact]
    public void Jitter_on_a_slice_boundary_doesnt_flip_between_slices()
    {
        var dial = new DialInput(_clock);
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;
        var random = new Random(1);

        var (x0, y0) = At(30); // well inside north
        dial.PointerMoved(x0, y0);
        for (int i = 0; i < 200; i++)
        {
            var (x, y) = At(45 + (random.NextDouble() * 6 - 3)); // ±3° around the north/east boundary
            dial.PointerMoved(x, y);
        }

        Assert.Equal(new[] { NorthPress }, signals);
    }

    [Fact]
    public void Going_clearly_past_the_edge_still_switches_slices()
    {
        var dial = new DialInput(_clock);
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;

        dial.PointerMoved(At(0).X, At(0).Y);
        dial.PointerMoved(At(60).X, At(60).Y); // 15° past the 45° edge, beyond the 8° hysteresis

        Assert.Equal(new[] { NorthPress, NorthRelease, EastPress }, signals);
    }

    [Fact]
    public void Jitter_at_the_dead_zone_edge_doesnt_release_and_press_again()
    {
        var dial = new DialInput(_clock);
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;

        dial.PointerMoved(0, -60);
        for (int i = 0; i < 50; i++) dial.PointerMoved(0, i % 2 == 0 ? -38 : -42); // around the 40 px dead zone

        Assert.Equal(new[] { NorthPress }, signals);

        dial.PointerMoved(0, -10); // well inside the dead zone: released
        Assert.Equal(new[] { NorthPress, NorthRelease }, signals);
    }

    [Fact]
    public void With_grace_a_short_twitch_out_of_a_pressed_slice_is_forgiven()
    {
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        Advance(500);
        Assert.Equal(new[] { NorthPress }, _signals);

        East();              // an 8 ms twitch
        Advance(8);
        North();
        Advance(1000);
        _dial.PointerLeft(); // off the dial for a moment...
        Advance(50);
        North();             // ...and back

        Assert.Equal(new[] { NorthPress }, _signals);
        Assert.Equal(0, _dial.CurrentSlice);
    }

    [Fact]
    public void With_grace_staying_away_longer_does_move()
    {
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        Advance(500);

        East();
        Advance(149);
        Assert.Equal(new[] { NorthPress }, _signals);
        Advance(1);
        Assert.Equal(new[] { NorthPress, NorthRelease }, _signals); // east now starts its own dwell
        Advance(500);
        Assert.Equal(new[] { NorthPress, NorthRelease, EastPress }, _signals);
    }

    [Fact]
    public void With_grace_a_twitch_during_the_wait_keeps_the_waits_start()
    {
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        Advance(300);
        East();
        Advance(20);
        North();
        Advance(180); // 500 ms after the first entry

        Assert.Equal(new[] { NorthPress }, _signals);
    }

    [Fact]
    public void With_grace_a_wait_that_ends_while_away_presses_on_return_and_not_if_the_pointer_stays_away()
    {
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        Advance(450);
        East();
        Advance(100); // the dwell's time comes while away: nothing yet
        Assert.Empty(_signals);
        North();
        Assert.Equal(new[] { NorthPress }, _signals);

        var other = new DialInput(_clock) { DwellTime = TimeSpan.FromMilliseconds(500), GraceTime = TimeSpan.FromMilliseconds(150) };
        var otherSignals = new List<Signal>();
        other.SignalRaised += otherSignals.Add;
        other.PointerMoved(0, -100);
        Advance(450);
        other.PointerLeft();
        Advance(1000);
        Assert.Empty(otherSignals);
    }

    [Fact]
    public void LetGo_and_Stop_ignore_the_grace_time()
    {
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        Advance(500);

        _dial.LetGo();

        Assert.Equal(new[] { NorthPress, NorthRelease }, _signals);
    }

    [Fact]
    public void IsNear_widens_a_slice_by_the_given_angle()
    {
        Assert.True(DialMath.IsNear(At(52).X, At(52).Y, 0, 4, 30, 8));   // 7° past north's edge
        Assert.False(DialMath.IsNear(At(54).X, At(54).Y, 0, 4, 30, 8));  // 9° past
        Assert.True(DialMath.IsNear(At(-52).X, At(-52).Y, 0, 4, 30, 8)); // the other side, across 0°/360°
        Assert.False(DialMath.IsNear(0, -20, 0, 4, 30, 8));              // too close to the centre
        Assert.False(DialMath.IsNear(double.NaN, 1, 0, 4, 30, 8));
    }

    [Fact]
    public void After_a_grace_time_the_next_slices_dwell_counts_from_when_the_pointer_got_there()
    {
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        for (int i = 0; i < 50; i++) Advance(10); // north pressed at 500
        _signals.Clear();

        East(); // at 500: the grace time starts, and so does east's dwell
        for (int i = 0; i < 15; i++) Advance(10); // grace over at 650: north let go
        Assert.Equal(new[] { NorthRelease }, _signals);
        Assert.Equal(0.3, _dial.PendingDwell!.Progress(_clock), precision: 6); // 150 of 500 already done

        for (int i = 0; i < 34; i++) Advance(10);
        Assert.Equal(new[] { NorthRelease }, _signals); // at 990: not yet
        Advance(10);
        Assert.Equal(new[] { NorthRelease, EastPress }, _signals); // at 1000: 500 after the pointer got to east
    }

    [Fact]
    public void A_dwell_shorter_than_the_grace_time_presses_the_next_slice_as_soon_as_the_grace_ends()
    {
        _dial.DwellTime = TimeSpan.FromMilliseconds(100);
        _dial.GraceTime = TimeSpan.FromMilliseconds(150);
        North();
        for (int i = 0; i < 10; i++) Advance(10);
        _signals.Clear();

        East();
        for (int i = 0; i < 15; i++) Advance(10);

        Assert.Equal(new[] { NorthRelease, EastPress }, _signals);
    }
}
