using Overjoyed.Core;

namespace Overjoyed.Modules.Windows;

/// <summary>Output: keyboard keys. Controls are key names like "W", "Space", "Up" (see KeyNames).</summary>
public sealed class KeyboardOutput : IOutputModule
{
    public string Id => "keyboard";
    public string DisplayName => "Keyboard";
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
/// "Cursor" + Move nudges the cursor by (x, y) pixels: give the binding a Scale for speed.
/// TODO: continuous aiming (hold a direction = keep moving) belongs in a processor or a timer here.
/// </summary>
public sealed class MouseOutput : IOutputModule, IHasMoveControls
{
    public string Id => "mouse";
    public string DisplayName => "Mouse";
    public IReadOnlyList<string> Controls { get; } = Array.AsReadOnly(new[] { "Left", "Right", "Middle", "Cursor" });

    public IReadOnlyList<string> MoveControls { get; } = Array.AsReadOnly(new[] { "Cursor" });

    public void Start() { }
    public void Stop() { }

    public void Press(string control)
    {
        switch (control.ToLowerInvariant())
        {
            case "left": NativeInput.MouseButton(NativeInput.MouseLeftDown); break;
            case "right": NativeInput.MouseButton(NativeInput.MouseRightDown); break;
            case "middle": NativeInput.MouseButton(NativeInput.MouseMiddleDown); break;
        }
    }

    public void Release(string control)
    {
        switch (control.ToLowerInvariant())
        {
            case "left": NativeInput.MouseButton(NativeInput.MouseLeftUp); break;
            case "right": NativeInput.MouseButton(NativeInput.MouseRightUp); break;
            case "middle": NativeInput.MouseButton(NativeInput.MouseMiddleUp); break;
        }
    }

    public void Move(string control, float x, float y)
    {
        if (control.Equals("Cursor", StringComparison.OrdinalIgnoreCase))
            NativeInput.MoveBy((int)MathF.Round(x), (int)MathF.Round(y));
    }
}
