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
    private static (Engine engine, FakeOutput output) Setup(Behavior behavior, float scale = 1f)
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output });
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
    public void Tap_presses_and_releases_immediately()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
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
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "dial.north", Output = "fake", Control = "A" } } });

        engine.Handle(new Signal("dial.north", SignalKind.Press));

        Assert.Empty(output.Calls);
    }

    [Fact]
    public void Unknown_output_is_logged_not_thrown()
    {
        var engine = new Engine(Array.Empty<IInputModule>(), Array.Empty<IOutputModule>());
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
