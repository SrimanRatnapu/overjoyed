using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using Overjoyed.Core;

namespace Overjoyed.Modules.Windows;

/// <summary>
/// Output: a virtual Xbox 360 controller (needs the ViGEmBus driver). Games think a real pad is plugged in.
///   Buttons: A B X Y LB RB LS RS Start Back Guide Up Down Left Right
///   Triggers: LT RT (press = fully pulled)
///   Sticks with Move: LeftStick, RightStick (x, y in -1..1, +Y is down)
///   Sticks with Press/Release: LeftStick.Up, LeftStick.Down, LeftStick.Left, LeftStick.Right (same for RightStick)
/// </summary>
public sealed class XboxOutput : IOutputModule, IHasMoveControls
{
    // Button name -> ViGEm button. The names must match XboxControls.Buttons (a Windows-only test checks this).
    internal static readonly Dictionary<string, Xbox360Button> ButtonMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = Xbox360Button.A, ["B"] = Xbox360Button.B, ["X"] = Xbox360Button.X, ["Y"] = Xbox360Button.Y,
        ["LB"] = Xbox360Button.LeftShoulder, ["RB"] = Xbox360Button.RightShoulder,
        ["LS"] = Xbox360Button.LeftThumb, ["RS"] = Xbox360Button.RightThumb,
        ["Start"] = Xbox360Button.Start, ["Back"] = Xbox360Button.Back, ["Guide"] = Xbox360Button.Guide,
        ["Up"] = Xbox360Button.Up, ["Down"] = Xbox360Button.Down,
        ["Left"] = Xbox360Button.Left, ["Right"] = Xbox360Button.Right,
    };

    private ViGEmClient? _client;
    private IXbox360Controller? _pad;

    public string Id => "xbox";
    public string DisplayName => "Virtual Xbox controller";

    public IReadOnlyList<string> Controls => XboxControls.All;

    public IReadOnlyList<string> MoveControls => XboxControls.Sticks;

    public void Start()
    {
        _client = new ViGEmClient(); // throws if ViGEmBus is not installed
        try
        {
            _pad = _client.CreateXbox360Controller();
            _pad.Connect();
        }
        catch
        {
            Stop(); // don't leak the client: whoever called Start won't call Stop after it failed
            throw;
        }
    }

    public void Stop()
    {
        _pad?.Disconnect();
        _client?.Dispose();
        _pad = null;
        _client = null;
    }

    public void Press(string control) => SetPressed(control, true);

    public void Release(string control) => SetPressed(control, false);

    public void Move(string control, float x, float y)
    {
        if (_pad is null) return;
        if (control.Equals("LeftStick", StringComparison.OrdinalIgnoreCase))
        {
            _pad.SetAxisValue(Xbox360Axis.LeftThumbX, ToAxis(x));
            _pad.SetAxisValue(Xbox360Axis.LeftThumbY, ToAxis(-y)); // Xbox: +Y is up
        }
        else if (control.Equals("RightStick", StringComparison.OrdinalIgnoreCase))
        {
            _pad.SetAxisValue(Xbox360Axis.RightThumbX, ToAxis(x));
            _pad.SetAxisValue(Xbox360Axis.RightThumbY, ToAxis(-y));
        }
    }

    private void SetPressed(string control, bool pressed)
    {
        if (_pad is null) return;

        if (ButtonMap.TryGetValue(control, out var button))
        {
            _pad.SetButtonState(button, pressed);
            return;
        }

        switch (control.ToUpperInvariant())
        {
            case "LT": _pad.SetSliderValue(Xbox360Slider.LeftTrigger, pressed ? byte.MaxValue : (byte)0); return;
            case "RT": _pad.SetSliderValue(Xbox360Slider.RightTrigger, pressed ? byte.MaxValue : (byte)0); return;
        }

        // "LeftStick.Up" style: push the stick fully in one direction while pressed.
        var parts = control.Split('.');
        if (parts.Length != 2) return;
        Xbox360Axis xAxis, yAxis;
        if (parts[0].Equals("LeftStick", StringComparison.OrdinalIgnoreCase))
        {
            xAxis = Xbox360Axis.LeftThumbX;
            yAxis = Xbox360Axis.LeftThumbY;
        }
        else if (parts[0].Equals("RightStick", StringComparison.OrdinalIgnoreCase))
        {
            xAxis = Xbox360Axis.RightThumbX;
            yAxis = Xbox360Axis.RightThumbY;
        }
        else return;

        short full = pressed ? short.MaxValue : (short)0;
        switch (parts[1].ToLowerInvariant())
        {
            case "up": _pad.SetAxisValue(yAxis, full); break;
            case "down": _pad.SetAxisValue(yAxis, (short)-full); break;
            case "right": _pad.SetAxisValue(xAxis, full); break;
            case "left": _pad.SetAxisValue(xAxis, (short)-full); break;
        }
    }

    private static short ToAxis(float value) => (short)Math.Clamp(value * short.MaxValue, short.MinValue, short.MaxValue);
}

/// <summary>
/// The control names the virtual Xbox pad understands, as plain strings. Kept apart from XboxOutput so layouts,
/// the editor and tests can use them without loading the ViGEm library, which only loads on Windows.
/// </summary>
public static class XboxControls
{
    public static IReadOnlyList<string> Buttons { get; } = Array.AsReadOnly(new[]
    {
        "A", "B", "X", "Y", "LB", "RB", "LS", "RS", "Start", "Back", "Guide", "Up", "Down", "Left", "Right",
    });

    /// <summary>The two sticks. They only react to Move; to press a stick in one direction use e.g. "LeftStick.Up".</summary>
    public static IReadOnlyList<string> Sticks { get; } = Array.AsReadOnly(new[] { "LeftStick", "RightStick" });

    /// <summary>Buttons, then LT/RT, the two sticks (for Move), and the eight "Stick.Direction" presses.</summary>
    public static IReadOnlyList<string> All { get; } = Buttons
        .Concat(new[] { "LT", "RT" })
        .Concat(Sticks)
        .Concat(new[] { "Left", "Right" }.SelectMany(s => new[] { "Up", "Down", "Left", "Right" }.Select(d => $"{s}Stick.{d}")))
        .ToList()
        .AsReadOnly();
}
