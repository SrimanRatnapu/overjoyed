using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public class DialPlacementTests
{
    // A 1920x1080 primary screen with a 40 px taskbar at the bottom, and a second screen on the left.
    private static readonly ScreenRect WorkArea = new(0, 0, 1920, 1040);
    private static readonly ScreenRect Visible = new(-1920, 0, 3840, 1080);

    [Fact]
    public void The_default_is_the_bottom_right_corner_of_the_work_area_with_a_margin()
    {
        var position = DialPlacement.Place(null, null, 260, WorkArea, Visible);

        Assert.Equal(new DialPosition(1920 - 260 - 24, 1040 - 260 - 24), position);
    }

    [Fact]
    public void The_default_follows_a_work_area_that_does_not_start_at_zero()
    {
        // Taskbar on the left: the work area starts at x = 60.
        var position = DialPlacement.Default(200, new ScreenRect(60, 0, 1860, 1080));

        Assert.Equal(new DialPosition(1920 - 200 - 24, 1080 - 200 - 24), position);
    }

    [Fact]
    public void A_saved_position_that_is_on_screen_is_kept()
    {
        var position = DialPlacement.Place(-1500, 300, 260, WorkArea, Visible);

        Assert.Equal(new DialPosition(-1500, 300), position);
    }

    [Fact]
    public void A_dial_on_an_unplugged_monitor_comes_back()
    {
        // Saved on a screen to the right that's gone now.
        var position = DialPlacement.Place(2500, 400, 260, WorkArea, WorkArea);

        Assert.Equal(new DialPosition(1920 - 260, 400), position);
    }

    [Fact]
    public void A_dial_above_and_left_of_the_screens_comes_back()
    {
        var position = DialPlacement.Place(-5000, -300, 260, WorkArea, Visible);

        Assert.Equal(new DialPosition(-1920, 0), position);
    }

    [Fact]
    public void A_dial_half_off_the_bottom_after_a_resolution_change_is_pulled_up()
    {
        var smaller = new ScreenRect(0, 0, 1280, 720);

        var position = DialPlacement.Place(1000, 600, 260, smaller, smaller);

        Assert.Equal(new DialPosition(1000, 720 - 260), position);
    }

    [Fact]
    public void Half_a_saved_position_means_the_default()
    {
        Assert.Equal(DialPlacement.Default(260, WorkArea), DialPlacement.Place(100, null, 260, WorkArea, Visible));
        Assert.Equal(DialPlacement.Default(260, WorkArea), DialPlacement.Place(double.NaN, 5, 260, WorkArea, Visible));
    }

    [Fact]
    public void A_dial_bigger_than_the_screen_keeps_its_top_left_corner_on_screen()
    {
        var tiny = new ScreenRect(0, 0, 200, 150);

        Assert.Equal(new DialPosition(0, 0), DialPlacement.Place(50, 50, 260, tiny, tiny));
        Assert.Equal(new DialPosition(0, 0), DialPlacement.Default(260, tiny));
    }

    [Theory]
    [InlineData(10, 0, 510, 500)]
    [InlineData(-1, 0, 499, 500)]
    [InlineData(0, 10, 500, 510)]
    [InlineData(0, -10, 500, 490)]
    public void Nudge_moves_the_dial(double dx, double dy, double left, double top) =>
        Assert.Equal(new DialPosition(left, top), DialPlacement.Nudge(new DialPosition(500, 500), dx, dy, 260, Visible));

    [Fact]
    public void Nudge_stops_at_the_edge()
    {
        var atRight = new DialPosition(1920 - 260 - 5, 0);

        var position = DialPlacement.Nudge(atRight, 10, -10, 260, Visible);

        Assert.Equal(new DialPosition(1920 - 260, 0), position);
        Assert.True(DialPlacement.AtEdge(position, 260, Visible));
        Assert.False(DialPlacement.AtEdge(new DialPosition(500, 500), 260, Visible));
    }

    [Fact]
    public void Resize_keeps_the_centre()
    {
        var position = DialPlacement.Resize(new DialPosition(500, 500), 260, 300, Visible);

        Assert.Equal(new DialPosition(480, 480), position);
    }

    [Fact]
    public void Resize_stays_on_screen()
    {
        var inCorner = new DialPosition(1920 - 260, 1080 - 260);

        var position = DialPlacement.Resize(inCorner, 260, 480, Visible);

        Assert.Equal(new DialPosition(1920 - 480, 1080 - 480), position);
    }
}
