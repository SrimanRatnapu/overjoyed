namespace Overjoyed.Core;

/// <summary>
/// Asks "which program is in front?" every Interval and raises Changed when the answer changes.
/// The Windows ForegroundWatcher supplies the question (a function that reads the foreground process name);
/// this class does the timing and the rules, so they can be tested with a fake clock.
///
/// Rules:
/// - Names are compared ignoring case: "Notepad" after "notepad" is not a change.
/// - An empty answer (null or blank: nothing in front, or the name couldn't be read) is skipped. No event, and the
///   last name is kept, so the same program coming back isn't reported again.
/// - An exception from the reader is skipped the same way. Polling goes on.
/// - The first name read after Start is always raised, even if it's the one from before the last Stop.
/// - After Stop (or Dispose) returns, Changed is not raised again.
///
/// How it works: a one-shot timer, re-armed after each poll (a slow read delays the next one instead of
/// overlapping it). No async code, so it
/// behaves the same with a fake clock (like OutputTester).
/// </summary>
public sealed class ForegroundPoller : IDisposable
{
    private readonly Func<string?> _read;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private readonly TimeSpan _interval = TimeSpan.FromMilliseconds(500);
    private Run? _run;
    private bool _disposed;

    public ForegroundPoller(Func<string?> readProcessName, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(readProcessName);
        ArgumentNullException.ThrowIfNull(time);
        _read = readProcessName;
        _time = time;
    }

    /// <summary>How long between two looks. The first look is one Interval after Start. Must be above zero.</summary>
    public TimeSpan Interval
    {
        get => _interval;
        init => _interval = value > TimeSpan.Zero
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Interval), value, "Interval must be above zero.");
    }

    /// <summary>
    /// The program in front changed; the argument is its process name. Raised on a timer thread, so a UI should hand
    /// it on to its own thread (asynchronously, e.g. Dispatcher.InvokeAsync: a handler that waits for the thread
    /// calling Stop would deadlock). A handler may call Stop. Exceptions from handlers are ignored.
    /// </summary>
    public event Action<string>? Changed;

    /// <summary>True between Start and Stop.</summary>
    public bool IsRunning
    {
        get { lock (_lock) return _run is not null; }
    }

    /// <summary>Start looking. Does nothing if already started.</summary>
    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_run is not null) return;

            var run = new Run();
            _run = run;
            // Created under the lock, so the first tick (which takes the lock) always sees run.Timer set.
            run.Timer = _time.CreateTimer(_ => OnTick(run), null, _interval, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// Stop looking. Once this returns, Changed isn't raised again (a look that's in progress is thrown away).
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            if (_run is not { } run) return;
            _run = null;
            run.Timer?.Dispose();
            run.Timer = null;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            Stop();
            _disposed = true;
        }
    }

    private void OnTick(Run run)
    {
        // Read outside the lock: a slow read mustn't hold up Stop.
        string? name;
        try
        {
            name = _read();
        }
        catch (Exception)
        {
            name = null; // couldn't read it: skip this look
        }

        lock (_lock)
        {
            if (_run != run) return; // stopped (or stopped and started again) meanwhile

            if (!string.IsNullOrWhiteSpace(name) && !string.Equals(name, run.Last, StringComparison.OrdinalIgnoreCase))
            {
                run.Last = name;
                Raise(name, run);
            }

            // A handler may have called Stop.
            if (_run == run) run.Timer?.Change(_interval, Timeout.InfiniteTimeSpan);
        }
    }

    // Raised under the lock, so Stop (which takes it) can promise that nothing comes after it.
    private void Raise(string name, Run run)
    {
        if (Changed is not { } handler) return;
        foreach (var single in handler.GetInvocationList().Cast<Action<string>>())
        {
            if (_run != run) break; // an earlier handler stopped it: nothing more after Stop
            try { single(name); }
            catch (Exception) { /* a handler that throws mustn't stop polling, or crash a timer thread */ }
        }
    }

    // One Start..Stop. A tick from an older run (still in flight when Stop was called) is recognised and dropped.
    private sealed class Run
    {
        public ITimer? Timer { get; set; }
        public string? Last { get; set; }
    }
}
