using Overjoyed.Modules.Windows;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>The plain maths inside the outputs: stick mixing, cursor fractions, swapped buttons, extended keys.</summary>
public class OutputMathTests
{
    [Fact]
    public void A_stick_direction_and_a_stick_move_add_up_instead_of_overwriting_each_other()
    {
        var stick = new StickState();

        stick.SetDirection("Up", held: true);   // the dial holds Up
        stick.Move(0.5f, 0);                     // a gamepad pushes right a bit

        Assert.Equal((0.5f, -1f), stick.Position);

        stick.Move(0, 0);                        // the gamepad stick rests: Up is still held
        Assert.Equal((0f, -1f), stick.Position);
    }

    [Fact]
    public void Letting_go_of_one_direction_keeps_the_others_and_the_move()
    {
        var stick = new StickState();
        stick.SetDirection("up", true);
        stick.SetDirection("down", true);
        stick.Move(0, 0.3f);

        stick.SetDirection("down", false);

        Assert.Equal((0f, -0.7f), stick.Position, new FloatPairComparer());
    }

    [Fact]
    public void The_position_stays_within_minus_one_to_one()
    {
        var stick = new StickState();
        stick.SetDirection("Right", true);
        stick.Move(1, float.NaN);

        Assert.Equal((1f, 0f), stick.Position);
    }

    [Fact]
    public void Unknown_directions_are_refused() => Assert.False(new StickState().SetDirection("Diagonal", true));

    [Fact]
    public void Reset_centres_everything()
    {
        var stick = new StickState();
        stick.SetDirection("Left", true);
        stick.Move(0.2f, 0.2f);

        stick.Reset();

        Assert.Equal((0f, 0f), stick.Position);
    }

    [Fact]
    public void Cursor_fractions_add_up()
    {
        var steps = new CursorSteps();

        Assert.Equal((0, 0), steps.Take(0.4f, -0.4f));
        Assert.Equal((0, 0), steps.Take(0.4f, -0.4f));
        Assert.Equal((1, -1), steps.Take(0.4f, -0.4f)); // 1.2 → 1, keeps 0.2
        Assert.Equal((2, 0), steps.Take(1.9f, 0.1f)); // 0.2 + 1.9 = 2.1 → 2
    }

    [Fact]
    public void Cursor_steps_ignore_nonsense_and_reset()
    {
        var steps = new CursorSteps();
        steps.Take(0.9f, 0.9f);

        Assert.Equal((0, 0), steps.Take(float.NaN, float.PositiveInfinity));
        steps.Reset();
        Assert.Equal((0, 0), steps.Take(0.5f, 0.5f));
    }

    [Theory]
    [InlineData("Left", false, "left")]
    [InlineData("Right", false, "right")]
    [InlineData("Left", true, "right")]
    [InlineData("right", true, "left")]
    [InlineData("Middle", true, "middle")]
    [InlineData("Cursor", false, null)]
    public void Mouse_buttons_follow_windows_swap_setting(string control, bool swapped, string? expected) =>
        Assert.Equal(expected, MouseButtons.Physical(control, swapped));

    [Theory]
    [InlineData(0x25, true)]  // Left arrow
    [InlineData(0x28, true)]  // Down arrow
    [InlineData(0x2E, true)]  // Delete
    [InlineData(0x21, true)]  // Page Up
    [InlineData(0xA5, true)]  // right Alt
    [InlineData(0x29, false)] // Select: in the old range, but not extended
    [InlineData(0x2C, false)] // Print Screen
    [InlineData(0x57, false)] // W
    [InlineData(0x10, false)] // Shift
    public void Only_real_extended_keys_get_the_extended_flag(int vk, bool extended) =>
        Assert.Equal(extended, NativeInput.IsExtended((ushort)vk));

    [Fact]
    public void Every_named_key_that_needs_it_is_extended()
    {
        foreach (var name in new[] { "Up", "Down", "Left", "Right" })
        {
            Assert.True(KeyNames.TryGet(name, out var vk));
            Assert.True(NativeInput.IsExtended(vk), name);
        }
    }

    private sealed class FloatPairComparer : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => Math.Abs(a.Item1 - b.Item1) < 1e-5 && Math.Abs(a.Item2 - b.Item2) < 1e-5;
        public int GetHashCode((float, float) p) => 0;
    }

    [Fact]
    public void A_huge_move_is_capped_and_doesnt_keep_pushing_afterwards()
    {
        var steps = new CursorSteps();

        Assert.Equal((CursorSteps.MaxStep, 0), steps.Take(1e30f, 0));
        Assert.Equal((0, 0), steps.Take(0, 0)); // the stick centred: nothing more
    }
}
