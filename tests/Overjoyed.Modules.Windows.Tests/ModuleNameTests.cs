using Overjoyed.Modules.Windows;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>The names layouts use for keys, buttons and sticks. Layout files depend on these, so they shouldn't drift.</summary>
public class ModuleNameTests
{
    [Theory]
    [InlineData("A", 0x41)]
    [InlineData("w", 0x57)]
    [InlineData("0", 0x30)]
    [InlineData("9", 0x39)]
    [InlineData("F1", 0x70)]
    [InlineData("F12", 0x7B)]
    [InlineData("Space", 0x20)]
    [InlineData("enter", 0x0D)]
    [InlineData("Up", 0x26)]
    [InlineData("Left", 0x25)]
    public void Key_names_map_to_the_right_virtual_key(string name, int expected)
    {
        Assert.True(KeyNames.TryGet(name, out var vk));
        Assert.Equal(expected, vk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("F13")]
    [InlineData("Spacebar")]
    public void Unknown_key_names_are_rejected(string name) => Assert.False(KeyNames.TryGet(name, out _));

    [Fact]
    public void Every_listed_key_name_resolves() =>
        Assert.All(KeyNames.All, name => Assert.True(KeyNames.TryGet(name, out _), name));

    [Fact]
    public void Xbox_output_has_every_documented_control_once()
    {
        var expected = new[]
        {
            "A", "B", "X", "Y", "LB", "RB", "LS", "RS", "Start", "Back", "Guide", "Up", "Down", "Left", "Right",
            "LT", "RT", "LeftStick", "RightStick",
            "LeftStick.Up", "LeftStick.Down", "LeftStick.Left", "LeftStick.Right",
            "RightStick.Up", "RightStick.Down", "RightStick.Left", "RightStick.Right",
        };

        Assert.Equal(expected.Order(StringComparer.Ordinal), XboxControls.All.Order(StringComparer.Ordinal));
    }

    [WindowsFact]
    public void Xbox_output_uses_the_xbox_control_names()
    {
        var xbox = new XboxOutput();
        Assert.Equal("xbox", xbox.Id);
        Assert.Same(XboxControls.All, xbox.Controls);
        Assert.Same(XboxControls.Sticks, xbox.MoveControls);
    }

    [Fact]
    public void Only_the_two_xbox_sticks_are_move_controls()
    {
        Assert.Equal(new[] { "LeftStick", "RightStick" }, XboxControls.Sticks);
        Assert.All(XboxControls.Sticks, s => Assert.Contains(s, XboxControls.All));
    }

    [Fact]
    public void Only_the_mouse_cursor_is_a_move_control()
    {
        var mouse = new MouseOutput();
        Assert.Equal(new[] { "Cursor" }, mouse.MoveControls);
        Assert.True(Overjoyed.Core.OutputTester.IsMoveControl(mouse, "cursor"));
        Assert.False(Overjoyed.Core.OutputTester.IsMoveControl(mouse, "Left"));
    }

    [Fact]
    public void The_keyboard_has_no_move_controls() =>
        Assert.False(Overjoyed.Core.OutputTester.IsMoveControl(new KeyboardOutput(), "Up"));

    [WindowsFact]
    public void Every_xbox_button_name_has_a_ViGEm_button()
    {
        Assert.Equal(XboxControls.Buttons.Order(StringComparer.Ordinal), XboxOutput.ButtonMap.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_gamepad_trigger_has_an_xbox_control_of_the_same_name()
    {
        // GamepadInput's docs promise "same names as XboxOutput", so a pass-through layout is just gamepad.X -> xbox X.
        var xbox = XboxControls.All.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = new GamepadInput().Triggers
            .Select(t => t["gamepad.".Length..])
            .Where(name => !xbox.Contains(name))
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Gamepad_triggers_all_start_with_the_module_id()
    {
        var pad = new GamepadInput();
        Assert.All(pad.Triggers, t => Assert.StartsWith(pad.Id + ".", t));
    }

    [Fact]
    public void Mouse_output_has_its_buttons_and_cursor() =>
        Assert.Equal(new[] { "Left", "Right", "Middle", "Cursor" }, new MouseOutput().Controls);
}
