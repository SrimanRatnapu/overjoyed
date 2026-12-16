using Overjoyed.Core;
using Overjoyed.Core.Processors;
using Xunit;

namespace Overjoyed.Core.Tests;

public class StickShapingTests
{
    private static Signal Move(float x, float y, string id = "gamepad.LeftStick")
        => new Signal(id, SignalKind.Move, x, y);

    [Fact]
    public void Press_and_Release_pass_through_unchanged()
    {
        var p = new StickShapingProcessor();
        var press = new Signal("gamepad.A", SignalKind.Press);
        var release = new Signal("gamepad.A", SignalKind.Release);

        Assert.Equal(press, p.Process(press));
        Assert.Equal(release, p.Process(release));
    }
    [Fact]
    public void Inside_dead_zone_gives_zero()
    {
        var p = new StickShapingProcessor { DeadZone = 0.15f };

        var result = p.Process(Move(0.1f, 0f));

        Assert.Equal(0f, result!.X);
        Assert.Equal(0f, result.Y);
    }

    [Fact]
    public void Full_tilt_stays_full_tilt()
    {
        var p = new StickShapingProcessor();

        var result = p.Process(Move(1f, 0f));

        Assert.Equal(1f, result!.X, 3);
        Assert.Equal(0f, result.Y, 3);
    }

    [Fact]
    public void Over_tilt_is_clamped_to_one()
    {
        var p = new StickShapingProcessor();

        var result = p.Process(Move(2f, 0f));

        Assert.Equal(1f, result!.X, 3);
        Assert.Equal(0f, result.Y, 3);
    }
 [Fact]
    public void Higher_exponent_gives_smaller_output_at_half_tilt()
    {
        var linear = new StickShapingProcessor { Exponent = 1f };
        var curved = new StickShapingProcessor { Exponent = 2f };

        var linearResult = linear.Process(Move(0.5f, 0f));
        var curvedResult = curved.Process(Move(0.5f, 0f));

        Assert.True(curvedResult!.X < linearResult!.X);
    }

    [Fact]
    public void Diagonal_keeps_its_direction()
    {
        var p = new StickShapingProcessor();

        var result = p.Process(Move(0.7f, 0.7f));

        Assert.True(result!.X > 0f);
        Assert.Equal(result.X, result.Y, 5);
    }
    [Fact]
    public void Smoothing_blends_with_the_previous_output()
    {
        var p = new StickShapingProcessor { Smoothing = 0.5f };

        var first = p.Process(Move(1f, 0f));
        var second = p.Process(Move(1f, 0f));

        Assert.Equal(0.5f, first!.X, 3);
        Assert.Equal(0.75f, second!.X, 3);
    }

    [Fact]
    public void Smoothing_state_is_kept_per_trigger()
    {
        var p = new StickShapingProcessor { Smoothing = 0.5f };

        p.Process(Move(1f, 0f, "gamepad.LeftStick"));
        p.Process(Move(1f, 0f, "gamepad.LeftStick"));
        var right = p.Process(Move(1f, 0f, "gamepad.RightStick"));

        // The right stick has no history, so it starts from (0, 0): 0.5, not 0.875.
        Assert.Equal(0.5f, right!.X, 3);
    }

    [Fact]
    public void Letting_go_glides_back_to_exactly_zero()
    {
        var p = new StickShapingProcessor { Smoothing = 0.5f };
        p.Process(Move(1f, 0f));

        Signal? result = null;
        for (int i = 0; i < 20; i++)
            result = p.Process(Move(0f, 0f));

        Assert.Equal(0f, result!.X);
        Assert.Equal(0f, result.Y);
    }
    [Fact]
    public void Zero_input_gives_zero_with_no_NaN()
    {
        var p = new StickShapingProcessor();

        var result = p.Process(Move(0f, 0f));

        Assert.Equal(0f, result!.X);
        Assert.Equal(0f, result.Y);
        Assert.False(float.IsNaN(result.X));
        Assert.False(float.IsNaN(result.Y));
    }

    [Fact]
    public void Zero_input_with_no_dead_zone_does_not_divide_by_zero()
    {
        var p = new StickShapingProcessor { DeadZone = 0f };

        var result = p.Process(Move(0f, 0f));

        Assert.Equal(0f, result!.X);
        Assert.Equal(0f, result.Y);
    }

    [Fact]
    public void NaN_and_infinity_count_as_zero()
    {
        var p = new StickShapingProcessor();

        var nan = p.Process(Move(float.NaN, float.NaN));
        var inf = p.Process(Move(float.PositiveInfinity, float.NegativeInfinity));

        Assert.Equal(0f, nan!.X);
        Assert.Equal(0f, nan.Y);
        Assert.Equal(0f, inf!.X);
        Assert.Equal(0f, inf.Y);
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1f)]
    [InlineData(float.NaN)]
    public void Bad_DeadZone_throws(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StickShapingProcessor { DeadZone = value });
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void Bad_Exponent_throws(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StickShapingProcessor { Exponent = value });
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1f)]
    [InlineData(float.NaN)]
    public void Bad_Smoothing_throws(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StickShapingProcessor { Smoothing = value });
    }

    [Fact]
    public void Edge_values_of_settings_are_allowed()
    {
        var p = new StickShapingProcessor { DeadZone = 0f, Exponent = 1f, Smoothing = 0f };

        Assert.Equal(0f, p.DeadZone);
    }
}