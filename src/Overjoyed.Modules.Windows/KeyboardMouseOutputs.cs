using Overjoyed.Core;

namespace Overjoyed.Modules.Windows;

/// <summary>Output: keyboard keys. Controls are key names like "W", "Space", "Up" (see KeyNames).</summary>
public sealed class KeyboardOutput : IOutputModule
{
    public string Id => "keyboard";
    public string DisplayName => "Keyboard";

    /// <summary>What a list shows and Narrator reads for this output.</summary>
    public override string ToString() => DisplayName;
    public IReadOnlyList<string> Controls => KeyNames.All;

    public void Start() { }
    public void Stop() { }

    public void Press(string control)
    {
        if (KeyNames.TryGet(control, out var vk)) NativeInput.Key(vk, down: true);
    }

    public void Release(string control)
    {
        if (KeyNames.TryGet(control, out var vk)) NativeInput.Key(vk, down: false);
    }

    public void Move(string control, float x, float y) { } // keys have no position
}

/// <summary>
/// Output: mouse. Buttons "Left", "Right", "Middle".
/// "Cursor" + Move nudges the cursor by about (x, y) pixels (Windows' pointer speed setting still applies): give the
/// binding a Scale for speed. Fractions add up over several moves, so a slow stick still moves the cursor.
/// "Left" and "Right" mean the primary and secondary button, so they follow Windows' "swap buttons" setting.
/// TODO: continuous aiming (hold a direction = keep moving) belongs in a processor or a timer here.
/// </summary>
public sealed class MouseOutput : IOutputModule, IHasMoveControls
{
    public string Id => "mouse";
    public string DisplayName => "Mouse";

    /// <summary>What a list shows and Narrator reads for this output.</summary>
    public override string ToString() => DisplayName;
    public IReadOnlyList<string> Controls { get; } = Array.AsReadOnly(new[] { "Left", "Right", "Middle", "Cursor" });

    public IReadOnlyList<string> MoveControls { get; } = Array.AsReadOnly(new[] { "Cursor" });

    private readonly CursorSteps _steps = new();

    public void Start() => _steps.Reset();
    public void Stop() => _steps.Reset();

    public void Press(string control)
    {
        switch (MouseButtons.Physical(control, NativeInput.ButtonsSwapped()))
        {
            case "left": NativeInput.MouseButton(NativeInput.MouseLeftDown); break;
            case "right": NativeInput.MouseButton(NativeInput.MouseRightDown); break;
            case "middle": NativeInput.MouseButton(NativeInput.MouseMiddleDown); break;
        }
    }

    public void Release(string control)
    {
        switch (MouseButtons.Physical(control, NativeInput.ButtonsSwapped()))
        {
            case "left": NativeInput.MouseButton(NativeInput.MouseLeftUp); break;
            case "right": NativeInput.MouseButton(NativeInput.MouseRightUp); break;
            case "middle": NativeInput.MouseButton(NativeInput.MouseMiddleUp); break;
        }
    }

    public void Move(string control, float x, float y)
    {
        if (!control.Equals("Cursor", StringComparison.OrdinalIgnoreCase)) return;
        var (dx, dy) = _steps.Take(x, y);
        if (dx != 0 || dy != 0) NativeInput.MoveBy(dx, dy);
    }
}

/// <summary>
/// SendInput's "left" and "right" are the physical buttons. With Windows' "swap primary and secondary buttons" on
/// (common for left-handed users), the primary button is the right one, so "Left" (primary) must send right.
/// </summary>
public static class MouseButtons
{
    /// <summary>"left", "right" or "middle": the physical button for a control name, or null if it isn't a button.</summary>
    public static string? Physical(string control, bool swapped) => control.ToLowerInvariant() switch
    {
        "left" => swapped ? "right" : "left",
        "right" => swapped ? "left" : "right",
        "middle" => "middle",
        _ => null,
    };
}

/// <summary>
/// Turns cursor moves with fractions into whole pixels without losing the fractions: 0.4 three times moves 1 pixel
/// (and keeps 0.2), instead of 0 each time. Plain maths, tested on any OS.
/// </summary>
public sealed class CursorSteps
{
    private double _x, _y;

    /// <summary>The most a single move goes, in pixels: more than any screen, so a huge scale can't run away.</summary>
    public const int MaxStep = 10_000;

    public (int Dx, int Dy) Take(float x, float y)
    {
        if (float.IsFinite(x)) _x = Math.Clamp(_x + x, -MaxStep, MaxStep);
        if (float.IsFinite(y)) _y = Math.Clamp(_y + y, -MaxStep, MaxStep);
        int dx = (int)Math.Truncate(_x), dy = (int)Math.Truncate(_y);
        _x -= dx; // what's left is always under one pixel
        _y -= dy;
        return (dx, dy);
    }

    public void Reset() => _x = _y = 0;
}
