namespace Overjoyed.Core;

/// <summary>
/// The classic Overjoyed idea as an input module: a circle split into slices.
/// Moving the pointer into a slice presses it; leaving it (or entering the centre dead zone) releases it.
/// The window that draws the dial lives in the App project; it just feeds pointer positions in here,
/// which keeps this logic testable on any OS.
/// </summary>
public sealed class DialInput : IInputModule
{
    private static readonly string[] FourNames = { "north", "east", "south", "west" };

    public string Id => "dial";
    public string DisplayName => "On-screen dial";

    public int SliceCount { get; init; } = 4;

    /// <summary>Radius of the centre area where nothing is pressed, in pixels.</summary>
    public double DeadZone { get; init; } = 40;

    /// <summary>The slice currently pressed, or null.</summary>
    public int? CurrentSlice { get; private set; }

    public IReadOnlyList<string> Triggers =>
        Enumerable.Range(0, SliceCount).Select(TriggerFor).ToList();

    public event Action<Signal>? SignalRaised;

    public void Start() { }

    public void Stop() => PointerLeft();

    /// <summary>Pointer position relative to the dial centre, in pixels (+Y is down).</summary>
    public void PointerMoved(double dx, double dy)
    {
        var slice = DialMath.SliceAt(dx, dy, DeadZone, SliceCount);
        if (slice == CurrentSlice) return;

        if (CurrentSlice is int old) Raise(old, SignalKind.Release);
        CurrentSlice = slice;
        if (slice is int now) Raise(now, SignalKind.Press);
    }

    public void PointerLeft()
    {
        if (CurrentSlice is int old) Raise(old, SignalKind.Release);
        CurrentSlice = null;
    }

    public string TriggerFor(int slice) =>
        SliceCount == 4 ? $"dial.{FourNames[slice]}" : $"dial.slice{slice}";

    private void Raise(int slice, SignalKind kind) => SignalRaised?.Invoke(new Signal(TriggerFor(slice), kind));
}

public static class DialMath
{
    /// <summary>
    /// Which slice the point (dx, dy) is in, relative to the dial centre. Slice 0 is straight up,
    /// numbered clockwise. Returns null inside the dead zone. Screen coordinates: +Y is down.
    /// </summary>
    public static int? SliceAt(double dx, double dy, double deadZoneRadius, int sliceCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sliceCount, 1);

        if (Math.Sqrt(dx * dx + dy * dy) < deadZoneRadius)
            return null;

        double degrees = Math.Atan2(dx, -dy) * 180 / Math.PI; // 0 = up, 90 = right
        if (degrees < 0) degrees += 360;

        double width = 360.0 / sliceCount;
        return (int)((degrees + width / 2) / width) % sliceCount;
    }
}
