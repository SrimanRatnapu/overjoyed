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
    private readonly object _lock = new();

    private Layout _layout = Layout.Empty;
    private bool _running;

    public Engine(IEnumerable<IInputModule> inputs, IEnumerable<IOutputModule> outputs, IEnumerable<IProcessor>? processors = null)
    {
        _inputs = inputs.ToList();
        _outputs = outputs.ToDictionary(o => o.Id, StringComparer.OrdinalIgnoreCase);
        _processors = processors?.ToList() ?? new List<IProcessor>();
    }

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

        foreach (var input in _inputs)
        {
            input.SignalRaised -= Handle;
            input.Stop();
        }

        lock (_lock) ReleaseAll();

        foreach (var output in _startedOutputs) output.Stop();
        _startedOutputs.Clear();
        _running = false;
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
                if (string.Equals(binding.Trigger, current.TriggerId, StringComparison.OrdinalIgnoreCase))
                    Apply(binding, current);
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
                output.Move(binding.Control, signal.X * binding.Scale, signal.Y * binding.Scale);
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Hold:
                if (_held.Add(key)) output.Press(binding.Control);
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Tap:
                output.Press(binding.Control);
                output.Release(binding.Control);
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

    private void ReleaseAll()
    {
        foreach (var (outputId, control) in _held)
        {
            if (_outputs.TryGetValue(outputId, out var output))
                output.Release(control);
        }
        _held.Clear();
    }
}
