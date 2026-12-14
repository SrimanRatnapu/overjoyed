namespace Overjoyed.Core;

/// <summary>
/// The heart of the app. Listens to every input module, runs each signal through the
/// processors, looks up the active layout's bindings and drives the output modules.
/// </summary>
public sealed class Engine
{
    private readonly IReadOnlyList<IInputModule> _inputs;
    private readonly Dictionary<string, IOutputModule> _outputs;
    private readonly List<IOutputModule> _startedOutputs = new();
    private readonly List<IProcessor> _processors;

    // Outputs currently held down, so we can always release them (no stuck keys!).
    private readonly HashSet<(string Output, string Control)> _held = new();
    // Sticks (and the like) currently pushed away from the centre, so a layout switch or Stop can centre them.
    private readonly HashSet<(string Output, string Control)> _moved = new();
    // Tap presses waiting for their release (see TapTime).
    private readonly Dictionary<(string Output, string Control), ITimer> _taps = new();
    private readonly object _lock = new();
    private readonly TimeProvider _time;

    private Layout _layout = Layout.Empty;
    private bool _running;

    /// <param name="time">The clock for Tap releases. Tests pass a FakeTimeProvider; null = the system clock.</param>
    public Engine(IEnumerable<IInputModule> inputs, IEnumerable<IOutputModule> outputs, IEnumerable<IProcessor>? processors = null,
        TimeProvider? time = null)
    {
        _inputs = inputs.ToList();
        _outputs = outputs.ToDictionary(o => o.Id, StringComparer.OrdinalIgnoreCase);
        _processors = processors?.ToList() ?? new List<IProcessor>();
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// How long a Tap holds its output down. Games (and XInput) read the state once a frame, so a press that's
    /// released at once is usually never seen: 50 ms covers 3 frames at 60 fps.
    /// </summary>
    public TimeSpan TapTime { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Human-readable messages (problems, status). Show these in the UI.</summary>
    public event Action<string>? Log;

    public Layout ActiveLayout
    {
        get { lock (_lock) return _layout; }
    }

    /// <summary>Switch to another layout. Anything held by the old layout is released first.</summary>
    public void UseLayout(Layout layout)
    {
        lock (_lock)
        {
            ReleaseAll();
            _layout = layout;
        }
        Log?.Invoke($"Layout: {layout.Name}");
    }

    public void Start()
    {
        if (_running) return;

        // A missing driver (e.g. ViGEmBus) should disable one output, not the whole app.
        foreach (var output in _outputs.Values)
        {
            try
            {
                output.Start();
                _startedOutputs.Add(output);
            }
            catch (Exception ex)
            {
                Log?.Invoke($"{output.DisplayName} is unavailable: {ex.Message}");
            }
        }

        foreach (var input in _inputs)
        {
            input.SignalRaised += Handle;
            input.Start();
        }

        _running = true;
    }

    public void Stop()
    {
        if (!_running) return;
        try
        {
            foreach (var input in _inputs)
            {
                input.SignalRaised -= Handle;
                Safely(input.Stop, $"Stopping {input.DisplayName}");
            }

            lock (_lock) ReleaseAll();

            // One output failing to stop (e.g. the virtual pad's driver went away) mustn't keep the others running.
            foreach (var output in _startedOutputs) Safely(output.Stop, $"Stopping {output.DisplayName}");
        }
        finally
        {
            _startedOutputs.Clear();
            _running = false;
        }
    }

    /// <summary>Process one signal. Public so tests (and future modules) can call it directly.</summary>
    public void Handle(Signal signal)
    {
        lock (_lock)
        {
            Signal? current = signal;
            foreach (var processor in _processors)
            {
                current = processor.Process(current);
                if (current is null) return; // a processor dropped it
            }

            foreach (var binding in _layout.Bindings)
            {
                // One output failing (e.g. the virtual pad's driver went away) mustn't skip the other bindings, or
                // throw into the input's thread (the UI, or a dwell timer).
                if (string.Equals(binding.Trigger, current.TriggerId, StringComparison.OrdinalIgnoreCase))
                    Safely(() => Apply(binding, current), $"{binding.Output} {binding.Control}");
            }
        }
    }

    private void Apply(Binding binding, Signal signal)
    {
        if (!_outputs.TryGetValue(binding.Output, out var output))
        {
            Log?.Invoke($"Layout uses unknown output '{binding.Output}'.");
            return;
        }

        var key = (binding.Output, binding.Control);
        switch (signal.Kind)
        {
            case SignalKind.Move:
                float x = signal.X * binding.Scale, y = signal.Y * binding.Scale;
                if (x == 0 && y == 0) _moved.Remove(key);
                else _moved.Add(key);
                output.Move(binding.Control, x, y);
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Hold:
                if (_held.Add(key)) output.Press(binding.Control);
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Tap:
                // A tap still waiting for its release is let go first, so a quick second tap is a second press.
                if (_taps.Remove(key, out var waiting))
                {
                    waiting.Dispose();
                    output.Release(binding.Control);
                }
                output.Press(binding.Control);
                ITimer? timer = null;
                timer = _time.CreateTimer(_ => EndTap(key, timer!), null, TapTime, Timeout.InfiniteTimeSpan);
                _taps[key] = timer;
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Toggle:
                if (_held.Remove(key)) output.Release(binding.Control);
                else { _held.Add(key); output.Press(binding.Control); }
                break;

            case SignalKind.Release when binding.Behavior == Behavior.Hold:
                if (_held.Remove(key)) output.Release(binding.Control);
                break;

            // Release for Tap/Toggle: nothing to do.
        }
    }

    // A tap's time is up (on a timer thread). Only if it's still the current tap for that control: a newer tap, a
    // layout switch or Stop may have released it already.
    private void EndTap((string Output, string Control) key, ITimer timer)
    {
        lock (_lock)
        {
            if (!_taps.TryGetValue(key, out var current) || !ReferenceEquals(current, timer)) return;
            _taps.Remove(key);
            timer.Dispose();
            if (_outputs.TryGetValue(key.Output, out var output))
                Safely(() => output.Release(key.Control), $"{key.Output} {key.Control}");
        }
    }

    // Let go of everything: held and toggled controls, taps still down, and sticks away from the centre. Called with
    // the lock held. The lists are emptied first and each control is released on its own, so one output that throws
    // can't leave the others stuck, or make every later Stop and layout switch throw again.
    private void ReleaseAll()
    {
        var held = _held.ToList();
        var taps = _taps.ToList();
        var moved = _moved.ToList();
        _held.Clear();
        _taps.Clear();
        _moved.Clear();

        foreach (var (key, timer) in taps)
        {
            timer.Dispose();
            if (!held.Contains(key)) held.Add(key);
        }
        foreach (var (outputId, control) in held)
        {
            if (_outputs.TryGetValue(outputId, out var output))
                Safely(() => output.Release(control), $"{outputId} {control}");
        }
        foreach (var (outputId, control) in moved)
        {
            if (_outputs.TryGetValue(outputId, out var output))
                Safely(() => output.Move(control, 0, 0), $"{outputId} {control}");
        }
    }

    // Run a call to a module; if it throws, say so in the Log instead of passing the exception on.
    private void Safely(Action call, string what)
    {
        try
        {
            call();
        }
        catch (Exception ex)
        {
            try { Log?.Invoke($"{what} failed: {ex.Message}"); }
            catch (Exception) { /* a Log handler that throws can't be helped */ }
        }
    }
}
