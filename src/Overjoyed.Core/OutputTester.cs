using System.Globalization;

namespace Overjoyed.Core;

/// <summary>
/// Tries one control on an output so a person can check it by hand: a button or key is held for HoldTime,
/// a stick (or cursor) is pushed up, right, down and left for StepTime each, then centred.
/// Whatever it presses it always releases, even when stopped early or when another try starts.
/// Used by the "Test outputs" window, and later by the layout editor's "Try it" button.
///
/// How it works: a try is a list of steps (Steps below) that pauses between them; a timer runs the next step.
/// Stopping disposes the list, which runs its finally blocks: that's what releases the key or centres the stick,
/// straight away and on the thread that called Stop. No async code, so it behaves the same with a fake clock.
/// </summary>
public sealed class OutputTester
{
    private static readonly (string Name, float X, float Y)[] Directions =
    {
        ("up", 0, -1), ("right", 1, 0), ("down", 0, 1), ("left", -1, 0), // +Y is down
    };

    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private Run? _run;

    // True while this tester is running steps or raising events (always on the thread holding _lock). A Try or Stop
    // made then, from an event handler, is queued and runs once the current step is finished: otherwise it could
    // stop a try halfway through a step and leave something pressed.
    private bool _stepping;
    private readonly Queue<Action> _queued = new();

    public OutputTester(TimeProvider time) => _time = time;

    /// <summary>How long a button or key is held down.</summary>
    public TimeSpan HoldTime { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long a stick is pushed in each direction.</summary>
    public TimeSpan StepTime { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How often a Move is repeated during a step. Sticks just stay put; a cursor moves 1 pixel per tick,
    /// so it draws a small square (how big depends on how often Windows' timer really fires). Must be above zero.
    /// </summary>
    public TimeSpan TickTime { get; init; } = TimeSpan.FromMilliseconds(16);

    /// <summary>
    /// What's happening, in words for the status line. Raised in order, from the calling thread or a timer thread,
    /// so a UI should hand the message on to its own thread. A handler may call Try or Stop: the call runs once the
    /// current step is finished. Exceptions from handlers are ignored.
    /// </summary>
    public event Action<string>? Status;

    /// <summary>
    /// True while the output is being driven (after any wait), false once everything is released.
    /// The tester window ignores input meanwhile, so a key or click sent into it can't press its own buttons.
    /// Raised like Status, and always in pairs: true, then false.
    /// </summary>
    public event Action<bool>? SendingChanged;

    /// <summary>True while a try is waiting or running.</summary>
    public bool IsBusy
    {
        get { lock (_lock) return _run is not null; }
    }

    /// <summary>True if this control only reacts to Move (see IHasMoveControls).</summary>
    public static bool IsMoveControl(IOutputModule output, string control) =>
        output is IHasMoveControls m && m.MoveControls.Contains(control, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Stop any try in progress (releasing what it held), then wait and try the control.
    /// Never throws for output problems: they're reported through Status.
    /// </summary>
    public void Try(IOutputModule output, string control, TimeSpan wait = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(control);

        Locked(() =>
        {
            StopLocked();
            var run = new Run(control, Steps(output, control, wait).GetEnumerator());
            _run = run;
            Continue(run);
        });
    }

    /// <summary>
    /// Stop the try in progress, if any. Everything it pressed is released before this returns (unless it's called
    /// from an event handler: then right after the current step).
    /// </summary>
    public void Stop() => Locked(StopLocked);

    // Run an action under the lock, or queue it if we're already mid-step on this thread (see _stepping).
    private void Locked(Action action)
    {
        lock (_lock)
        {
            if (_stepping)
            {
                _queued.Enqueue(action);
                return;
            }

            _stepping = true;
            try
            {
                action();
                while (_queued.TryDequeue(out var next)) next();
            }
            finally
            {
                _stepping = false;
            }
        }
    }

    // One try, written as steps. Each "yield return" is a pause before the next step.
    private IEnumerable<TimeSpan> Steps(IOutputModule output, string control, TimeSpan wait)
    {
        if (TickTime <= TimeSpan.Zero) throw new InvalidOperationException("TickTime must be above zero.");

        if (wait > TimeSpan.Zero)
        {
            Raise(Status, $"Trying {control} in {Describe(wait)}. Switch to the program you want to test.");
            yield return wait;
        }

        Raise(SendingChanged, true);
        try
        {
            if (IsMoveControl(output, control))
            {
                try
                {
                    foreach (var (name, x, y) in Directions)
                    {
                        Raise(Status, $"Moving {control} {name}.");
                        var start = _time.GetTimestamp(); // steady: a wall-clock change can't stretch a step
                        do
                        {
                            output.Move(control, x, y);
                            yield return TickTime;
                        }
                        while (_time.GetElapsedTime(start) < StepTime);
                    }
                }
                finally
                {
                    output.Move(control, 0, 0); // centre the stick (a no-op for a cursor)
                }
            }
            else
            {
                output.Press(control);
                try
                {
                    Raise(Status, $"Holding {control} for {Describe(HoldTime)}.");
                    yield return HoldTime;
                }
                finally
                {
                    output.Release(control);
                }
            }
        }
        finally
        {
            Raise(SendingChanged, false);
        }

        Raise(Status, $"Done: {control}.");
    }

    // Run steps until the next pause, then set a timer for it. Called with the lock held.
    private void Continue(Run run)
    {
        try
        {
            while (run.Steps.MoveNext())
            {
                var pause = run.Steps.Current;
                if (pause <= TimeSpan.Zero) continue;
                run.Timer = _time.CreateTimer(_ => OnTimer(run), null, pause, Timeout.InfiniteTimeSpan);
                return;
            }
            End(run); // all steps done
        }
        catch (Exception ex)
        {
            End(run); // runs the finally blocks: releases whatever was pressed
            Raise(Status, $"{run.Control} failed: {ex.Message}");
        }
    }

    private void OnTimer(Run run) => Locked(() =>
    {
        if (_run != run) return; // stopped meanwhile
        run.Timer?.Dispose();
        run.Timer = null;
        Continue(run);
    });

    // A handler that throws mustn't stop the tester halfway (or, on a timer thread, crash the app).
    private static void Raise<T>(Action<T>? handler, T value)
    {
        if (handler is null) return;
        foreach (var single in handler.GetInvocationList().Cast<Action<T>>())
        {
            try { single(value); }
            catch (Exception) { /* ignored, see Status */ }
        }
    }

    private void StopLocked()
    {
        if (_run is not { } run) return;
        try
        {
            End(run);
            Raise(Status, $"Stopped {run.Control}.");
        }
        catch (Exception ex)
        {
            Raise(Status, $"{run.Control} failed: {ex.Message}");
        }
    }

    private void End(Run run)
    {
        if (_run == run) _run = null;
        run.Timer?.Dispose();
        run.Timer = null;
        run.Steps.Dispose(); // runs any pending finally blocks: release, centre, sending off
    }

    private static string Describe(TimeSpan time) =>
        time == TimeSpan.FromSeconds(1) ? "1 second"
        : time < TimeSpan.FromSeconds(1) ? string.Format(CultureInfo.InvariantCulture, "{0:0} milliseconds", time.TotalMilliseconds)
        : string.Format(CultureInfo.InvariantCulture, "{0:0.#} seconds", time.TotalSeconds);

    private sealed class Run(string control, IEnumerator<TimeSpan> steps)
    {
        public string Control { get; } = control;
        public IEnumerator<TimeSpan> Steps { get; } = steps;
        public ITimer? Timer { get; set; }
    }
}
