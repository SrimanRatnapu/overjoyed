using Microsoft.Extensions.Time.Testing;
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
    private readonly FakeTimeProvider _clock = new();

    private (Engine engine, FakeOutput output) Setup(Behavior behavior, float scale = 1f)
    {
        var output = new FakeOutput();
        var engine = new Engine(Array.Empty<IInputModule>(), new[] { output }, time: _clock);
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
    public void Tap_holds_for_the_tap_time_so_games_see_it()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release));
        Assert.Equal(new[] { "press A" }, output.Calls); // the trigger's release doesn't matter for a tap

        _clock.Advance(TimeSpan.FromMilliseconds(49));
        Assert.Equal(new[] { "press A" }, output.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void A_second_tap_before_the_first_ends_is_a_second_press()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(20));
        engine.Handle(new Signal("dial.north", SignalKind.Press));
        _clock.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal(new[] { "press A", "release A", "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Switching_layout_lets_go_of_a_tap_and_its_timer_does_nothing_later()
    {
        var (engine, output) = Setup(Behavior.Tap);

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.UseLayout(Layout.Empty);
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(new[] { "press A", "release A" }, output.Calls);
    }

    [Fact]
    public void Switching_layout_centres_a_stick_that_was_pushed()
    {
        var (engine, output) = Setup(Behavior.Hold);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.stick", Output = "fake", Control = "LeftStick" } } });

        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.UseLayout(Layout.Empty);

        Assert.Equal(new[] { "move LeftStick 1 0", "move LeftStick 0 0" }, output.Calls);
    }

    [Fact]
    public void A_stick_already_back_in_the_centre_isnt_centred_again()
    {
        var (engine, output) = Setup(Behavior.Hold);
        engine.UseLayout(new Layout { Bindings = { new Binding { Trigger = "pad.stick", Output = "fake", Control = "LeftStick" } } });

        engine.Handle(new Signal("pad.stick", SignalKind.Move, 1, 0));
        engine.Handle(new Signal("pad.stick", SignalKind.Move, 0, 0));
        engine.UseLayout(Layout.Empty);

        Assert.Equal(new[] { "move LeftStick 1 0", "move LeftStick 0 0" }, output.Calls);
    }

    [Fact]
    public void An_output_that_fails_to_release_doesnt_leave_other_keys_stuck_or_block_Stop()
    {
        var pad = new FailingOutput("pad") { FailRelease = true };
        var keyboard = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { pad, keyboard }, time: _clock);
        var logs = new List<string>();
        engine.Log += logs.Add;
        engine.UseLayout(new Layout
        {
            Bindings =
            {
                new Binding { Trigger = "dial.north", Output = "pad", Control = "A" },
                new Binding { Trigger = "dial.north", Output = "keyboard", Control = "W" },
            },
        });
        engine.Start();
        engine.Handle(new Signal("dial.north", SignalKind.Press));

        engine.Stop();
        engine.Stop(); // a second Stop (or layout switch) doesn't throw again

        Assert.Contains("release W", keyboard.Calls);
        Assert.Contains("stop", keyboard.Calls);
        Assert.Contains(logs, l => l.Contains("pad A failed"));
    }

    [Fact]
    public void One_failing_output_doesnt_skip_the_other_bindings_of_a_signal()
    {
        var pad = new FailingOutput("pad") { FailRelease = true };
        var keyboard = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { pad, keyboard }, time: _clock);
        engine.UseLayout(new Layout
        {
            Bindings =
            {
                new Binding { Trigger = "dial.north", Output = "pad", Control = "A" },
                new Binding { Trigger = "dial.north", Output = "keyboard", Control = "W" },
            },
        });

        engine.Handle(new Signal("dial.north", SignalKind.Press));
        engine.Handle(new Signal("dial.north", SignalKind.Release)); // the pad's release throws: must not escape

        Assert.Equal(new[] { "press W", "release W" }, keyboard.Calls);
    }

    [Fact]
    public void An_output_that_fails_to_stop_doesnt_keep_the_others_running()
    {
        var pad = new FailingOutput("pad") { FailStop = true };
        var keyboard = new FakeOutput("keyboard");
        var engine = new Engine(Array.Empty<IInputModule>(), new IOutputModule[] { pad, keyboard }, time: _clock);
        engine.Start();

        engine.Stop();

        Assert.Contains("stop", keyboard.Calls);
    }

    private sealed class FailingOutput(string id) : IOutputModule
    {
        public bool FailRelease { get; init; }
        public bool FailStop { get; init; }
        public string Id => id;
        public string DisplayName => id;
        public IReadOnlyList<string> Controls => Array.Empty<string>();
        public void Start() { }
        public void Stop() { if (FailStop) throw new InvalidOperationException("driver gone"); }
        public void Press(string control) { }
        public void Release(string control) { if (FailRelease) throw new InvalidOperationException("pad gone"); }
        public void Move(string control, float x, float y) { }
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
