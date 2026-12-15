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
    // Ids ignore letter case everywhere (outputs, triggers, the editor), so "Space" and "space" are one key here too.
    private readonly HashSet<(string Output, string Control)> _held = new(ControlKey.Comparer);
    // Sticks (and the like) currently pushed away from the centre, so a layout switch or Stop can centre them.
    private readonly HashSet<(string Output, string Control)> _moved = new(ControlKey.Comparer);
    // Taps in progress: down and waiting for their release, or up and waiting out TapGap, with any taps that came in
    // meanwhile queued to follow. See TapTime and TapGap.
    private readonly Dictionary<(string Output, string Control), TapState> _taps = new(ControlKey.Comparer);
    // What the inputs are doing right now (after processors), whatever the layout: triggers pressed and not yet
    // released, and the last position of each stick that's away from the centre. A layout switch re-applies these
    // to the new layout, so a slice still held, or a stick still pushed, keeps working.
    private readonly HashSet<string> _activeTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (float X, float Y)> _lastMoves = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private readonly TimeProvider _time;

    private Layout _layout = Layout.Empty;
    private List<Binding> _bindings = new(); // _layout's bindings without exact repeats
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
    public TimeSpan TapTime
    {
        get => _tapTime;
        init => _tapTime = value >= TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(TapTime));
    }
    private readonly TimeSpan _tapTime = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// How long a control stays up after a tap before the next tap on it presses again (a tap that comes sooner waits):
    /// a game that reads the state once a frame would otherwise see one long press, and miss the second tap. 40 ms
    /// covers 2 frames at 60 fps.
    /// </summary>
    public TimeSpan TapGap
    {
        get => _tapGap;
        init => _tapGap = value >= TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(TapGap));
    }
    private readonly TimeSpan _tapGap = TimeSpan.FromMilliseconds(40);

    /// <summary>Human-readable messages (problems, status). Show these in the UI.</summary>
    /// <remarks>
    /// Raised on any thread, sometimes while the engine holds its lock in the middle of a signal: a handler must only
    /// hand the message on (e.g. Dispatcher.InvokeAsync), not call back into the engine or wait for another thread.
    /// </remarks>
    public event Action<string>? Log;

    public Layout ActiveLayout
    {
        get { lock (_lock) return _layout; }
    }

    /// <summary>
    /// Switch to another layout. Anything held by the old layout is released, and whatever the inputs are still doing
    /// (a slice still pressed, a stick still pushed) is applied to the new layout's Hold bindings and sticks, so it
    /// keeps working without having to let go and press again. (Taps and toggles aren't repeated.) A key both layouts
    /// hold stays down without a break: a game would read a release and press as a second press.
    /// </summary>
    public void UseLayout(Layout layout)
    {
        lock (_lock)
        {
            var bindings = Distinct(layout).ToList();
            var stillHeld = new HashSet<(string, string)>(ControlKey.Comparer);
            var stillMoved = new HashSet<(string, string)>(ControlKey.Comparer);
            foreach (var binding in bindings)
            {
                if (binding.Behavior == Behavior.Hold && _activeTriggers.Contains(binding.Trigger))
                    stillHeld.Add((binding.Output, binding.Control));
                if (_lastMoves.ContainsKey(binding.Trigger))
                    stillMoved.Add((binding.Output, binding.Control));
            }
            ReleaseAll(stillHeld, stillMoved);
            _layout = layout;
            _bindings = bindings;
            foreach (var binding in _bindings)
            {
                if (binding.Behavior == Behavior.Hold && _activeTriggers.Contains(binding.Trigger))
                    Safely(() => Apply(binding, new Signal(binding.Trigger, SignalKind.Press)), $"{binding.Output} {binding.Control}");
                if (_lastMoves.TryGetValue(binding.Trigger, out var at))
                    Safely(() => Apply(binding, new Signal(binding.Trigger, SignalKind.Move, at.X, at.Y)), $"{binding.Output} {binding.Control}");
            }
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

        lock (_lock)
        {
            _activeTriggers.Clear();
            _lastMoves.Clear();
            _running = true; // before the inputs start, so their first signals count
        }

        // An input that fails to start (e.g. no gamepad driver) is reported and left out; the others still work.
        foreach (var input in _inputs)
        {
            input.SignalRaised += Handle;
            try
            {
                input.Start();
            }
            catch (Exception ex)
            {
                input.SignalRaised -= Handle;
                Log?.Invoke($"{input.DisplayName} is unavailable: {ex.Message}");
            }
        }
    }

    public void Stop()
    {
        // From here on, signals are ignored: a late one from an input's own thread (e.g. a gamepad poll that was
        // already under way) would otherwise press something after everything was released, with nothing left to
        // release it.
        lock (_lock)
        {
            if (!_running) return;
            _running = false;
        }
        try
        {
            foreach (var input in _inputs)
            {
                input.SignalRaised -= Handle;
                Safely(input.Stop, $"Stopping {input.DisplayName}");
            }

            lock (_lock)
            {
                ReleaseAll();
                _activeTriggers.Clear();
                _lastMoves.Clear();
            }

            // One output failing to stop (e.g. the virtual pad's driver went away) mustn't keep the others running.
            foreach (var output in _startedOutputs) Safely(output.Stop, $"Stopping {output.DisplayName}");
        }
        finally
        {
            _startedOutputs.Clear();
        }
    }

    /// <summary>
    /// Process one signal. Public so tests (and future modules) can call it directly. Ignored unless the engine is
    /// running: outputs aren't started before Start, and after Stop nothing must be pressed again.
    /// </summary>
    public void Handle(Signal signal)
    {
        lock (_lock)
        {
            if (!_running) return;
            Signal? current = signal;
            foreach (var processor in _processors)
            {
                try
                {
                    current = processor.Process(current);
                }
                catch (Exception ex)
                {
                    // A broken processor mustn't throw into the input's thread: drop this signal and say so.
                    try { Log?.Invoke($"A processor failed: {ex.Message}"); } catch (Exception) { }
                    return;
                }
                if (current is null) return; // a processor dropped it
            }

            switch (current.Kind)
            {
                case SignalKind.Press: _activeTriggers.Add(current.TriggerId); break;
                case SignalKind.Release: _activeTriggers.Remove(current.TriggerId); break;
                case SignalKind.Move when current.X == 0 && current.Y == 0: _lastMoves.Remove(current.TriggerId); break;
                case SignalKind.Move: _lastMoves[current.TriggerId] = (current.X, current.Y); break;
            }

            var layout = _layout;
            foreach (var binding in _bindings)
            {
                // One output failing (e.g. the virtual pad's driver went away) mustn't skip the other bindings, or
                // throw into the input's thread (the UI, or a dwell timer).
                if (string.Equals(binding.Trigger, current.TriggerId, StringComparison.OrdinalIgnoreCase))
                    ApplySafely(binding, current);
                // A Log handler that (against the rules) stopped the engine or switched layout: the rest is stale.
                if (!_running || !ReferenceEquals(_layout, layout)) break;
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
                // Remember a push before sending it, and forget it only once centring worked: if a centring Move
                // throws, the stick may still be pushed, and Stop or a layout switch must centre it again.
                if (x == 0 && y == 0)
                {
                    output.Move(binding.Control, x, y);
                    _moved.Remove(key);
                }
                else
                {
                    _moved.Add(key);
                    output.Move(binding.Control, x, y);
                }
                break;

            // When a call to the output throws (e.g. SendInput on the lock screen), the bookkeeping is put back the
            // way it was, so the control isn't left dead, and a key that didn't let go is let go again later.
            case SignalKind.Press when binding.Behavior == Behavior.Hold:
                if (_held.Add(key)) Undoing(() => output.Press(binding.Control), () => _held.Remove(key));
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Tap:
                if (_taps.TryGetValue(key, out var earlier))
                {
                    // A tap still down, or in the gap after one: this one comes after it, pressed for the full
                    // TapTime after a full TapGap, so a game reading once a frame sees each press and each gap. Capped,
                    // so a burst of taps (or a layout with many copies of one binding) can't queue a long storm.
                    earlier.Queued = Math.Min(earlier.Queued + 1, MaxQueuedTaps);
                    // A tap whose release failed has no timer: try letting go again, then carry on.
                    if (earlier.Timer is null) ScheduleTapStep(key, earlier, TapGap);
                    break;
                }

                var tap = new TapState();
                _taps[key] = tap; // before its timer exists: a timer that fires at once must find it
                Undoing(() => output.Press(binding.Control), () => _taps.Remove(key)); // or later taps queue forever
                tap.Down = true;
                ScheduleTapStep(key, tap, TapTime);
                break;

            case SignalKind.Press when binding.Behavior == Behavior.Toggle:
                if (_held.Remove(key)) Undoing(() => output.Release(binding.Control), () => _held.Add(key));
                else { _held.Add(key); Undoing(() => output.Press(binding.Control), () => _held.Remove(key)); }
                break;

            case SignalKind.Release when binding.Behavior == Behavior.Hold:
                if (_held.Remove(key)) Undoing(() => output.Release(binding.Control), () => _held.Add(key));
                break;

            // Release for Tap/Toggle: nothing to do.
        }
    }

    // Make a call to an output; if it throws, undo the bookkeeping done for it, then let the exception go on (to
    // ApplySafely, which logs it).
    private static void Undoing(Action call, Action undo)
    {
        try
        {
            call();
        }
        catch
        {
            undo();
            throw;
        }
    }

    // A tap's next step (on a timer thread): a tap that's down is released, then waits out TapGap; after the gap, the
    // next queued tap is pressed and held for TapTime, or with none queued the tap is done. Only if it's still the current tap for that control: a newer tap, a layout
    // switch or Stop may have dealt with it already.
    // Each step gets a number, so a timer that fires late (after it was replaced, which real timers can do) is ignored.
    private void ScheduleTapStep((string Output, string Control) key, TapState tap, TimeSpan after)
    {
        tap.Timer?.Dispose();
        var step = ++tap.Step;
        var timer = _time.CreateTimer(_ => NextTapStep(key, tap, step), null, after, Timeout.InfiniteTimeSpan);
        // A clock can fire a zero-length timer inside CreateTimer, and that step may already have moved on (set a newer
        // timer, or none after a failed release): only keep this one if it's still the current step.
        if (tap.Step == step) tap.Timer = timer;
        else timer.Dispose();
    }

    private void NextTapStep((string Output, string Control) key, TapState tap, int step)
    {
        lock (_lock)
        {
            if (!_taps.TryGetValue(key, out var current) || !ReferenceEquals(current, tap) || tap.Step != step) return;
            if (!_outputs.TryGetValue(key.Output, out var output))
            {
                tap.Timer?.Dispose();
                _taps.Remove(key);
                return;
            }

            if (tap.Down)
            {
                if (!TrySafely(() => output.Release(key.Control), $"{key.Output} {key.Control}"))
                {
                    // Still down: kept, with no timer, so Stop, a layout switch or the next tap lets go again.
                    tap.Timer?.Dispose();
                    tap.Timer = null;
                    tap.Step++; // no step is current now (see ScheduleTapStep)
                    tap.Queued = 0;
                    return;
                }
                tap.Down = false;
                ScheduleTapStep(key, tap, TapGap); // kept through the gap: a tap in it waits for the gap to end
            }
            else if (tap.Queued > 0)
            {
                tap.Queued--;
                if (TrySafely(() => output.Press(key.Control), $"{key.Output} {key.Control}"))
                {
                    tap.Down = true;
                    ScheduleTapStep(key, tap, TapTime);
                }
                else
                {
                    tap.Timer?.Dispose(); // nothing is down: done, and the next tap starts afresh
                    _taps.Remove(key);
                }
            }
            else
            {
                tap.Timer?.Dispose();
                _taps.Remove(key);
            }
        }
    }

    private const int MaxQueuedTaps = 2;

    // A layout's bindings, without exact repeats (same trigger, output and control): a file with many copies of one
    // binding would otherwise press that control many times per press.
    private static IEnumerable<Binding> Distinct(Layout layout) =>
        layout.Bindings.DistinctBy(b => (b.Trigger.ToUpperInvariant(), b.Output.ToUpperInvariant(), b.Control.ToUpperInvariant()));

    private sealed class TapState
    {
        public ITimer? Timer { get; set; }
        public bool Down { get; set; }  // pressed now (false while waiting out TapGap)
        public int Queued { get; set; } // taps still to come, each after its own gap
        public int Step { get; set; }   // which timer is the current one
    }

    // Let go of everything: held and toggled controls, taps still down, and sticks away from the centre. Called with
    // the lock held. The lists are emptied first and each control is released on its own, so one output that throws
    // can't leave the others stuck, or make every later Stop and layout switch throw again.
    // keepHeld: controls the next layout holds down straight away, left down (and in _held) instead of released and
    // pressed again. keepMoved: sticks the next layout moves straight away, not centred first.
    private void ReleaseAll(ISet<(string, string)>? keepHeld = null, ISet<(string, string)>? keepMoved = null)
    {
        var held = _held.ToList();
        var taps = _taps.ToList();
        var moved = _moved.ToList();
        _held.Clear();
        _taps.Clear();
        _moved.Clear();

        foreach (var (key, tap) in taps)
        {
            tap.Timer?.Dispose();
            if (tap.Down && !held.Contains(key, ControlKey.Comparer)) held.Add(key);
        }
        foreach (var key in held)
        {
            var (outputId, control) = key;
            if (keepHeld?.Contains(key) == true) _held.Add(key);
            else if (_outputs.TryGetValue(outputId, out var output))
                Safely(() => output.Release(control), $"{outputId} {control}");
        }
        foreach (var (outputId, control) in moved)
        {
            if (keepMoved?.Contains((outputId, control)) == true) continue;
            if (_outputs.TryGetValue(outputId, out var output))
                Safely(() => output.Move(control, 0, 0), $"{outputId} {control}");
        }
    }

    // Safely(() => Apply(binding, signal)) without the closure and message string it would make for every binding on
    // every signal (a stick sends ~125 a second).
    private void ApplySafely(Binding binding, Signal signal)
    {
        try
        {
            Apply(binding, signal);
        }
        catch (Exception ex)
        {
            try { Log?.Invoke($"{binding.Output} {binding.Control} failed: {ex.Message}"); }
            catch (Exception) { /* a Log handler that throws can't be helped */ }
        }
    }

    // Run a call to a module; if it throws, say so in the Log instead of passing the exception on.
    private void Safely(Action call, string what) => TrySafely(call, what);

    // Safely, and say whether the call worked.
    private bool TrySafely(Action call, string what)
    {
        try
        {
            call();
            return true;
        }
        catch (Exception ex)
        {
            try { Log?.Invoke($"{what} failed: {ex.Message}"); }
            catch (Exception) { /* a Log handler that throws can't be helped */ }
            return false;
        }
    }
}

/// <summary>An (output, control) pair compared the way ids are everywhere else: ignoring letter case.</summary>
internal sealed class ControlKey : IEqualityComparer<(string Output, string Control)>
{
    public static readonly ControlKey Comparer = new();

    public bool Equals((string Output, string Control) a, (string Output, string Control) b) =>
        StringComparer.OrdinalIgnoreCase.Equals(a.Output, b.Output) && StringComparer.OrdinalIgnoreCase.Equals(a.Control, b.Control);

    public int GetHashCode((string Output, string Control) key) =>
        HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key.Output), StringComparer.OrdinalIgnoreCase.GetHashCode(key.Control));
}
