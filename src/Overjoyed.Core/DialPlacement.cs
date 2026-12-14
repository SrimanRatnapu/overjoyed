namespace Overjoyed.Core;

/// <summary>A rectangle on screen, in WPF device-independent pixels.</summary>
public readonly record struct ScreenRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

/// <summary>Where the dial's top-left corner goes, in device-independent pixels.</summary>
public readonly record struct DialPosition(double Left, double Top);

/// <summary>
/// Where the dial goes on screen. The dial is a square of the given size.
/// "visible" is the area the dial must stay inside; the app passes the bounding box of all monitors
/// (SystemParameters.VirtualScreen*). That box can include gaps between monitors of different sizes, so a dial
/// can end up partly in a gap; arrow keys and dragging can still bring it back.
/// </summary>
public static class DialPlacement
{
    /// <summary>Space between the dial and the corner of the screen when it's in its default place.</summary>
    public const double Margin = 24;

    /// <summary>The default place: bottom-right corner of the work area (the primary screen minus the taskbar).</summary>
    public static DialPosition Default(double size, ScreenRect workArea) =>
        Clamp(new DialPosition(workArea.Right - size - Margin, workArea.Bottom - size - Margin), size, workArea);

    /// <summary>
    /// Where the dial goes at startup: the saved position pulled back so the whole dial is visible (its monitor may
    /// have been unplugged, or the resolution changed), or the default corner if there's no saved position.
    /// </summary>
    public static DialPosition Place(double? left, double? top, double size, ScreenRect workArea, ScreenRect visible) =>
        left is double l && top is double t && double.IsFinite(l) && double.IsFinite(t)
            ? Clamp(new DialPosition(l, t), size, visible)
            : Default(size, workArea);

    /// <summary>Move the dial by (dx, dy), staying inside visible.</summary>
    public static DialPosition Nudge(DialPosition position, double dx, double dy, double size, ScreenRect visible) =>
        Clamp(new DialPosition(position.Left + dx, position.Top + dy), size, visible);

    /// <summary>The dial changes size around its centre, staying inside visible.</summary>
    public static DialPosition Resize(DialPosition position, double oldSize, double newSize, ScreenRect visible)
    {
        double shift = (oldSize - newSize) / 2;
        return Clamp(new DialPosition(position.Left + shift, position.Top + shift), newSize, visible);
    }

    /// <summary>Pull the dial back so all of it is inside bounds. If it can't fit, its top-left corner is.</summary>
    public static DialPosition Clamp(DialPosition position, double size, ScreenRect bounds) =>
        new(ClampAxis(position.Left, size, bounds.Left, bounds.Right),
            ClampAxis(position.Top, size, bounds.Top, bounds.Bottom));

    /// <summary>True if the dial touches an edge of bounds (used to tell the user they've reached the edge).</summary>
    public static bool AtEdge(DialPosition position, double size, ScreenRect bounds) =>
        position.Left <= bounds.Left || position.Top <= bounds.Top ||
        position.Left + size >= bounds.Right || position.Top + size >= bounds.Bottom;

    private static double ClampAxis(double start, double size, double min, double max) =>
        Math.Max(min, Math.Min(start, max - size));
}
