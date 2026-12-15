using Overjoyed.Modules.Windows;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>Tests found by mutation testing for the outputs' plain maths (see MutationGuardTests in Core.Tests).</summary>
public class OutputMutationGuardTests
{
    [Theory] // XboxOutput.cs:173-176, 182-183: directions untested except Up
    [InlineData("Left", -1f, 0f)]
    [InlineData("Right", 1f, 0f)]
    [InlineData("Down", 0f, 1f)]
    [InlineData("Up", 0f, -1f)]
    public void each_stick_direction_pushes_its_own_way(string direction, float x, float y)
    {
        var stick = new StickState();
        Assert.True(stick.SetDirection(direction, true));
        Assert.Equal((x, y), stick.Position);
        Assert.True(stick.SetDirection(direction, false));
        Assert.Equal((0f, 0f), stick.Position);
    }

    [Fact] // XboxOutput.cs:188 Reset sets the directions to true
    public void after_Reset_one_direction_pushes_fully()
    {
        var stick = new StickState();
        stick.Reset();
        stick.SetDirection("Down", true);
        Assert.Equal((0f, 1f), stick.Position);
    }

    [Fact] // XboxOutput.cs:164
    public void a_nan_x_is_centred()
    {
        var stick = new StickState();
        stick.Move(float.NaN, 0.5f);
        Assert.Equal((0f, 0.5f), stick.Position);
    }

    [Fact] // NativeInput.cs:150 c <= 'Z', F-key offset
    public void every_letter_digit_and_F_key_is_named()
    {
        for (char c = 'A'; c <= 'Z'; c++) { Assert.True(KeyNames.TryGet(c.ToString(), out var vk)); Assert.Equal(c, (char)vk); }
        for (char c = '0'; c <= '9'; c++) { Assert.True(KeyNames.TryGet(c.ToString(), out var vk)); Assert.Equal(c, (char)vk); }
        Assert.True(KeyNames.TryGet("F1", out var f1)); Assert.Equal(0x70, f1);
        Assert.True(KeyNames.TryGet("F12", out var f12)); Assert.Equal(0x7B, f12);
    }
}
