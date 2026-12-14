namespace Overjoyed.Core;

/// <summary>
/// The classic Overjoyed idea as an input module: a circle split into slices.
/// Moving the pointer into a slice presses it; leaving it (or entering the centre dead zone) releases it.
/// The window that draws the dial lives in the App project; it just feeds pointer positions in here,
/// which keeps this logic testable on any OS.
///
/// Dwell (optional, see DwellTime): a slice only presses once the pointer has stayed in it for the dwell time.
/// Leaving the slice before then cancels it: nothing is pressed or released.
///
/// Threading: all methods are thread-safe. With dwell on, the press comes from a timer, so SignalRaised and
/// StateChanged can be raised on any thread (a thread-pool thread for TimeProvider.System). They're raised one at
/// a time, in order, while this dial's lock is held: handlers must be quick, must not wait for another thread
/// (use Dispatcher.InvokeAsync, not Invoke) and must not call back into the dial.
/// </summary>
public sealed class DialInput : IInputModule
{
    private static readonly string[] FourNames = { "north", "east", "south", "west" };

    private readonly object _lock = new();
    private TimeSpan _dwellTime;
    private int? _hover;   // the slice the pointer is in
    private int? _pressed; // the slice that's pressed (with dwell on, only after the pointer has stayed long enough)
    private PendingPress? _pending;

    public DialInput() : this(TimeProvider.System) { }

    /// <param name="time">The clock for dwell. Tests pass a FakeTimeProvider.</param>
    public DialInput(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        Time = time;
    }

    public string Id => "dial";
    public string DisplayName => "On-screen dial";

    public TimeProvider Time { get; }

    /// <summary>The longest DwellTime allowed.</summary>
    public static readonly TimeSpan MaxDwellTime = TimeSpan.FromMinutes(1);

    public int SliceCount { get; init; } = 4;

    /// <summary>Radius of the centre area where nothing is pressed, in pixels.</summary>
    public double DeadZone { get; init; } = 40;

    /// <summary>
    /// How long the pointer must stay in a slice before it presses. Zero (the default) = press at once.
    /// Changing it while a slice is waiting restarts that wait with the new time (zero presses it now).
    /// </summary>
    public TimeSpan DwellTime
    {
        get { lock (_lock) return _dwellTime; }
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            // Far beyond any real dwell (the app offers up to 1.2 s), and well inside what a timer can hold: a huge
            // value used to throw halfway through a pointer move and lose the old slice's Release.
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxDwellTime);
            lock (_lock)
            {
                _dwellTime = value;
                if (_pending is { } pending)
                {
                    var signals = new List<Signal>();
                    CancelPending();
                    Enter(pending.Dwell.Slice, signals);
                    Raise(signals);
                }
            }
        }
    }

    /// <summary>The slice currently pressed, or null.</summary>
    public int? CurrentSlice
    {
        get { lock (_lock) return _pressed; }
    }

    /// <summary>The slice waiting for its dwell time to pass, or null. Use it to draw the dwell progress.</summary>
    public DialDwell? PendingDwell
    {
        get { lock (_lock) return _pending?.Dwell; }
    }

    public IReadOnlyList<string> Triggers =>
        Enumerable.Range(0, SliceCount).Select(TriggerFor).ToList();

    public event Action<Signal>? SignalRaised;

    /// <summary>CurrentSlice or PendingDwell changed. May be raised on any thread (see the class comment).</summary>
    public event Action? StateChanged;

    /// <summary>
    /// A press that dwell sent (on a timer thread) failed further on, e.g. in an output. The exception would otherwise
    /// be lost: show it to the user. Raised on the timer thread.
    /// </summary>
    public event Action<Exception>? DwellPressFailed;

    public void Start() { }

    public void Stop() => PointerLeft();

    /// <summary>Pointer position relative to the dial centre, in pixels (+Y is down).</summary>
    public void PointerMoved(double dx, double dy)
    {
        var slice = DialMath.SliceAt(dx, dy, DeadZone, SliceCount);
        lock (_lock)
        {
            if (slice == _hover) return;
            MoveTo(slice);
        }
    }

    /// <summary>The pointer left the dial: release the pressed slice and cancel any dwell.</summary>
    public void PointerLeft()
    {
        lock (_lock) MoveTo(null);
    }

    public string TriggerFor(int slice) =>
        SliceCount == 4 ? $"dial.{FourNames[slice]}" : $"dial.slice{slice}";

    // The pointer went into another slice (or the dead zone, or off the dial). Called with the lock held.
    private void MoveTo(int? slice)
    {
        bool changed = _pressed is not null || _pending is not null;
        var signals = new List<Signal>();

        _hover = slice;
        CancelPending();
        if (_pressed is int old)
        {
            _pressed = null;
            signals.Add(new Signal(TriggerFor(old), SignalKind.Release));
        }
        if (slice is int now)
        {
            Enter(now, signals);
            changed = true;
        }

        if (changed) Raise(signals);
    }

    // Press the slice now, or start its dwell timer. Called with the lock held, nothing pressed or pending.
    private void Enter(int slice, List<Signal> signals)
    {
        if (_dwellTime <= TimeSpan.Zero)
        {
            _pressed = slice;
            signals.Add(new Signal(TriggerFor(slice), SignalKind.Press));
            return;
        }

        var start = Time.GetUtcNow();
        var pending = new PendingPress(new DialDwell(slice, start, start + _dwellTime));
        _pending = pending;
        // The timer waits for the lock, so it can't fire before Timer is set.
        pending.Timer = Time.CreateTimer(OnDwellTimer, pending, _dwellTime, Timeout.InfiniteTimeSpan);
    }

    // On a timer thread (or, with a fake clock, inside its Advance).
    private void OnDwellTimer(object? state)
    {
        lock (_lock)
        {
            // Cancelled meanwhile: a timer can still fire just after it's disposed.
            if (_pending is not { } pending || !ReferenceEquals(pending, state)) return;

            CancelPending();
            _pressed = pending.Dwell.Slice;
            try
            {
                Raise(new List<Signal> { new(TriggerFor(pending.Dwell.Slice), SignalKind.Press) });
            }
            catch (Exception ex)
            {
                // Nobody up the stack of a timer thread could handle it: the app would just crash mid-game.
                // The slice stays pressed, so leaving it still sends the Release. Tell the app (e.g. the pad is gone).
                try { DwellPressFailed?.Invoke(ex); }
                catch (Exception) { /* a handler that throws here can't be helped either */ }
            }
        }
    }

    private void CancelPending()
    {
        _pending?.Timer?.Dispose();
        _pending = null;
    }

    // Raise the signals, then StateChanged. Called with the lock held, after the state is final, so the order of
    // signals is the order things happened in. A handler that throws goes up to the caller, as before dwell
    // existed (except on the timer thread, see OnDwellTimer).
    private void Raise(List<Signal> signals)
    {
        foreach (var signal in signals) SignalRaised?.Invoke(signal);
        StateChanged?.Invoke();
    }

    private sealed class PendingPress(DialDwell dwell)
    {
        public DialDwell Dwell { get; } = dwell;
        public ITimer? Timer { get; set; }
    }
}

/// <summary>A slice waiting to be pressed: it presses at EndsAt if the pointer is still in it.</summary>
public sealed record DialDwell(int Slice, DateTimeOffset StartedAt, DateTimeOffset EndsAt)
{
    /// <summary>How far the wait has got at the given time, from 0 to 1.</summary>
    public double ProgressAt(DateTimeOffset now)
    {
        var total = (EndsAt - StartedAt).TotalMilliseconds;
        if (total <= 0) return 1;
        return Math.Clamp((now - StartedAt).TotalMilliseconds / total, 0, 1);
    }
}

public static class DialMath
{
    /// <summary>
    /// Which slice the point (dx, dy) is in, relative to the dial centre. Slice 0 is straight up,
    /// numbered clockwise. Returns null inside the dead zone. Screen coordinates: +Y is down.
    /// </summary>
    public static int? SliceAt(double dx, double dy, double deadZoneRadius, int sliceCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sliceCount, 1);

        if (Math.Sqrt(dx * dx + dy * dy) < deadZoneRadius)
            return null;

        double degrees = Math.Atan2(dx, -dy) * 180 / Math.PI; // 0 = up, 90 = right
        if (degrees < 0) degrees += 360;

        double width = 360.0 / sliceCount;
        return (int)((degrees + width / 2) / width) % sliceCount;
    }
}
