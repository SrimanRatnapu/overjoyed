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
    private Away? _away;   // the pointer briefly left the hovered slice and may come back (see GraceTime)
    private TimeSpan _graceTime;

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

    /// <summary>
    /// How far (in degrees) the pointer may go past the edge of the slice it's in before it counts as the next slice.
    /// Stops a pointer resting on a boundary from flipping between two slices (pressing both, again and again).
    /// </summary>
    public double HysteresisDegrees { get; init; } = 8;

    /// <summary>
    /// Once in a slice, the pointer only counts as back in the dead zone below this share of DeadZone: the same idea
    /// as HysteresisDegrees, for the inner edge.
    /// </summary>
    public double ReleaseRadiusFactor { get; init; } = 0.75;

    /// <summary>
    /// A twitch out of a pressed or waiting slice (to another slice, the dead zone, or off the dial) shorter than this
    /// is forgiven: nothing is released, and a waiting dwell keeps its time. Zero (the default) = no grace. The app
    /// turns it on with dwell, for players with a tremor. Stop and LetGo always let go at once.
    /// </summary>
    public TimeSpan GraceTime
    {
        get { lock (_lock) return _graceTime; }
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, TimeSpan.FromSeconds(1));
            lock (_lock) _graceTime = value;
        }
    }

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
                    if (_away is not null && value == TimeSpan.Zero)
                    {
                        // The pointer is briefly away: don't press the slice it left now. Press when it comes back
                        // (or not at all, if it doesn't).
                        pending.Timer?.Dispose();
                        pending.DueWhileAway = true;
                        return;
                    }
                    var signals = new List<Signal>();
                    CancelPending();
                    Enter(pending.Dwell.Slice, signals, Time.GetTimestamp()); // the new dwell starts now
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

    public void Stop() => LetGo();

    /// <summary>Pointer position relative to the dial centre, in pixels (+Y is down).</summary>
    public void PointerMoved(double dx, double dy)
    {
        lock (_lock) Go(SliceWithHysteresis(dx, dy));
    }

    /// <summary>The pointer left the dial: release the pressed slice and cancel any dwell (after GraceTime, if set).</summary>
    public void PointerLeft()
    {
        lock (_lock) Go(null);
    }

    /// <summary>Release the pressed slice and cancel any dwell now, without a grace time (Stop, move mode, closing).</summary>
    public void LetGo()
    {
        lock (_lock)
        {
            CancelAway();
            MoveTo(null);
        }
    }

    // The slice the pointer counts as in: the raw one, except that the hovered slice holds on until the pointer is
    // clearly past its edge (see HysteresisDegrees and ReleaseRadiusFactor). Called with the lock held.
    private int? SliceWithHysteresis(double dx, double dy)
    {
        var raw = DialMath.SliceAt(dx, dy, DeadZone, SliceCount);
        if (_hover is int current && raw != current
            && DialMath.IsNear(dx, dy, current, SliceCount, DeadZone * ReleaseRadiusFactor, HysteresisDegrees))
            return current;
        return raw;
    }

    // The pointer is now in this slice (or none). Called with the lock held.
    private void Go(int? target)
    {
        if (target == _hover)
        {
            ComeBack();
            return;
        }

        if (_graceTime > TimeSpan.Zero && _hover is not null && (_pressed is not null || _pending is not null))
        {
            // Leaving a pressed or waiting slice: wait a moment before believing it.
            if (_away is null)
            {
                var away = new Away(target, Time.GetTimestamp());
                _away = away;
                away.Timer = Time.CreateTimer(OnGraceTimer, away, _graceTime, Timeout.InfiniteTimeSpan);
            }
            else if (_away.Target != target)
            {
                _away.Target = target;
                _away.EnteredAt = Time.GetTimestamp();
            }
            return;
        }

        CancelAway();
        MoveTo(target);
    }

    // The pointer came back to the hovered slice within the grace time: nothing changes, except that a dwell that
    // ended while it was away presses now.
    private void ComeBack()
    {
        if (_away is null) return;
        CancelAway();
        if (_pending is { DueWhileAway: true } pending)
        {
            CancelPending();
            _pressed = pending.Dwell.Slice;
            Raise(new List<Signal> { new(TriggerFor(pending.Dwell.Slice), SignalKind.Press) });
        }
    }

    // The pointer stayed away for the whole grace time: now it really moved. On a timer thread.
    private void OnGraceTimer(object? state)
    {
        lock (_lock)
        {
            if (_away is not { } away || !ReferenceEquals(away, state)) return;
            CancelAway();
            RaiseSafely(() => MoveTo(away.Target, away.EnteredAt));
        }
    }

    private void CancelAway()
    {
        _away?.Timer?.Dispose();
        _away = null;
    }

    public string TriggerFor(int slice) =>
        SliceCount == 4 ? $"dial.{FourNames[slice]}" : $"dial.slice{slice}";

    // The pointer went into another slice (or the dead zone, or off the dial). Called with the lock held.
    // enteredAt: when it got there (a GetTimestamp value), if earlier than now: after a grace time, the dwell counts
    // from when the pointer arrived, so changing direction doesn't cost the grace time on top of the dwell.
    private void MoveTo(int? slice, long? enteredAt = null)
    {
        CancelAway();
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
            Enter(now, signals, enteredAt ?? Time.GetTimestamp());
            changed = true;
        }

        if (changed) Raise(signals);
    }

    // Press the slice now, or start its dwell timer. Called with the lock held, nothing pressed or pending.
    private void Enter(int slice, List<Signal> signals, long enteredAt)
    {
        var left = _dwellTime - Time.GetElapsedTime(enteredAt);
        if (left <= TimeSpan.Zero)
        {
            _pressed = slice;
            signals.Add(new Signal(TriggerFor(slice), SignalKind.Press));
            return;
        }

        // A steady timestamp, like the dwell's own timer: a clock change mid-dwell mustn't jump the progress fill.
        var pending = new PendingPress(new DialDwell(slice, enteredAt, _dwellTime));
        _pending = pending;
        // The timer waits for the lock, so it can't fire before Timer is set.
        pending.Timer = Time.CreateTimer(OnDwellTimer, pending, left, Timeout.InfiniteTimeSpan);
    }

    // On a timer thread (or, with a fake clock, inside its Advance).
    private void OnDwellTimer(object? state)
    {
        lock (_lock)
        {
            // Cancelled meanwhile: a timer can still fire just after it's disposed.
            if (_pending is not { } pending || !ReferenceEquals(pending, state)) return;

            // The pointer is briefly away (see GraceTime): press when it comes back, or not at all if it doesn't.
            if (_away is not null)
            {
                pending.DueWhileAway = true;
                return;
            }

            CancelPending();
            _pressed = pending.Dwell.Slice;
            RaiseSafely(() => Raise(new List<Signal> { new(TriggerFor(pending.Dwell.Slice), SignalKind.Press) }));
        }
    }

    // For timer threads: nobody up the stack could handle an exception, and the app would just crash mid-game. The
    // state is already final (a pressed slice stays pressed, so leaving it still sends the Release). Tell the app.
    private void RaiseSafely(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            try { DwellPressFailed?.Invoke(ex); }
            catch (Exception) { /* a handler that throws here can't be helped either */ }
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
        public bool DueWhileAway { get; set; } // its time came while the pointer was briefly away
    }

    private sealed class Away(int? target, long enteredAt)
    {
        public int? Target { get; set; } = target; // where the pointer is now (another slice, or null)
        public long EnteredAt { get; set; } = enteredAt; // when it got to Target (GetTimestamp)
        public ITimer? Timer { get; set; }
    }
}

/// <summary>
/// A slice waiting to be pressed: it presses Length after StartTimestamp (a TimeProvider.GetTimestamp value) if the
/// pointer is still in it.
/// </summary>
public sealed record DialDwell(int Slice, long StartTimestamp, TimeSpan Length)
{
    /// <summary>How far the wait has got by now on this clock (the dial's Time), from 0 to 1.</summary>
    public double Progress(TimeProvider time)
    {
        if (Length <= TimeSpan.Zero) return 1;
        return Math.Clamp(time.GetElapsedTime(StartTimestamp) / Length, 0, 1);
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

        if (double.IsNaN(dx) || double.IsNaN(dy) || !(Math.Sqrt(dx * dx + dy * dy) >= deadZoneRadius))
            return null;

        double degrees = Math.Atan2(dx, -dy) * 180 / Math.PI; // 0 = up, 90 = right
        if (degrees < 0) degrees += 360;

        double width = 360.0 / sliceCount;
        return (int)((degrees + width / 2) / width) % sliceCount;
    }

    /// <summary>
    /// True if (dx, dy) is at least minRadius from the centre and within the slice's angle widened by extraDegrees on
    /// each side. Used to keep a slice until the pointer is clearly past its edge.
    /// </summary>
    public static bool IsNear(double dx, double dy, int slice, int sliceCount, double minRadius, double extraDegrees)
    {
        if (!double.IsFinite(dx) || !double.IsFinite(dy) || Math.Sqrt(dx * dx + dy * dy) < minRadius) return false;
        double degrees = Math.Atan2(dx, -dy) * 180 / Math.PI;
        double centre = slice * 360.0 / sliceCount;
        double off = Math.Abs(((degrees - centre) % 360 + 540) % 360 - 180); // 0..180 from the slice's middle
        return off <= 180.0 / sliceCount + extraDegrees;
    }
}
