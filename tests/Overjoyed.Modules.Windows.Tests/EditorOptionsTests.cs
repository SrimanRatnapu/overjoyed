using Overjoyed.Core;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>What the layout editor's dropdowns offer with the real modules (task A6).</summary>
public class EditorOptionsTests
{
    private static readonly LayoutEditorOptions Options = new(BundledLayoutTests.Inputs, BundledLayoutTests.Outputs);

    [Fact]
    public void Gamepad_sticks_are_its_move_triggers_and_real_triggers()
    {
        var gamepad = new GamepadInput();

        Assert.Equal(new[] { "gamepad.LeftStick", "gamepad.RightStick" }, gamepad.MoveTriggers);
        Assert.All(gamepad.MoveTriggers, t => Assert.Contains(t, gamepad.Triggers));
    }

    [Fact]
    public void Every_trigger_is_offered() =>
        Assert.Equal(BundledLayoutTests.Inputs.SelectMany(i => i.Triggers), Options.Triggers.Select(t => t.Id));

    [Fact]
    public void A_gamepad_stick_drives_only_xbox_sticks_or_the_cursor()
    {
        Assert.Equal(XboxControls.Sticks, Options.ControlsFor("xbox", "gamepad.LeftStick"));
        Assert.Equal(new[] { "Cursor" }, Options.ControlsFor("mouse", "gamepad.RightStick"));
        Assert.Empty(Options.ControlsFor("keyboard", "gamepad.LeftStick"));
    }

    [Fact]
    public void A_press_gets_every_other_control()
    {
        var xbox = Options.ControlsFor("xbox", "dial.north");

        Assert.Equal(XboxControls.All.Except(XboxControls.Sticks), xbox);
        Assert.Contains("LeftStick.Up", xbox);
        Assert.Equal(new[] { "Left", "Right", "Middle" }, Options.ControlsFor("mouse", "gamepad.A"));
        Assert.Equal(KeyNames.All, Options.ControlsFor("keyboard", "gamepad.LT"));
    }
}
