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

    // What each stick is being asked to do: a Move position plus any "Stick.Direction" presses. Both are combined,
    // so a dial direction and a gamepad stick on the same stick don't overwrite each other.
    private readonly StickState _left = new(), _right = new();

    public string Id => "xbox";
    public string DisplayName => "Virtual Xbox controller";

    /// <summary>What a list shows and Narrator reads for this output.</summary>
    public override string ToString() => DisplayName;

    public IReadOnlyList<string> Controls => XboxControls.All;

    public IReadOnlyList<string> MoveControls => XboxControls.Sticks;

    /// <summary>
    /// The XInput slot (0-3) Windows gave our virtual pad, or null if it isn't connected or Windows didn't say.
    /// GamepadInput (B2) must skip this slot, or it reads our own output back and the stick locks on.
    /// </summary>
    public int? XInputSlot
    {
        get
        {
            try { return _pad?.UserIndex; }
            catch (Exception) { return null; } // e.g. Xbox360UserIndexNotReportedException
        }
    }

    public void Start()
    {
        _client = new ViGEmClient(); // throws if ViGEmBus is not installed
        try
        {
            _pad = _client.CreateXbox360Controller();
            _pad.AutoSubmitReport = false; // send each change as one report: a stick's X and Y together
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
        // Even if disconnecting fails (e.g. the driver went away), free the pad and the client and forget them.
        try
        {
            _pad?.Disconnect();
        }
        finally
        {
            (_pad as IDisposable)?.Dispose();
            _client?.Dispose();
            _pad = null;
            _client = null;
            _left.Reset();
            _right.Reset();
        }
    }

    public void Press(string control) => SetPressed(control, true);

    public void Release(string control) => SetPressed(control, false);

    public void Move(string control, float x, float y)
    {
        if (_pad is null || Stick(control) is not { } stick) return;
        stick.State.Move(x, y);
        WriteStick(stick);
    }

    private (StickState State, Xbox360Axis X, Xbox360Axis Y)? Stick(string name) =>
        name.Equals("LeftStick", StringComparison.OrdinalIgnoreCase) ? (_left, Xbox360Axis.LeftThumbX, Xbox360Axis.LeftThumbY)
        : name.Equals("RightStick", StringComparison.OrdinalIgnoreCase) ? (_right, Xbox360Axis.RightThumbX, Xbox360Axis.RightThumbY)
        : null;

    private void WriteStick((StickState State, Xbox360Axis X, Xbox360Axis Y) stick)
    {
        var (x, y) = stick.State.Position;
        _pad!.SetAxisValue(stick.X, ToAxis(x));
        _pad.SetAxisValue(stick.Y, ToAxis(-y)); // Xbox: +Y is up
        _pad.SubmitReport();
    }

    private void SetPressed(string control, bool pressed)
    {
        if (_pad is null) return;

        if (ButtonMap.TryGetValue(control, out var button))
        {
            _pad.SetButtonState(button, pressed);
            _pad.SubmitReport();
            return;
        }

        switch (control.ToUpperInvariant())
        {
            case "LT": _pad.SetSliderValue(Xbox360Slider.LeftTrigger, pressed ? byte.MaxValue : (byte)0); _pad.SubmitReport(); return;
            case "RT": _pad.SetSliderValue(Xbox360Slider.RightTrigger, pressed ? byte.MaxValue : (byte)0); _pad.SubmitReport(); return;
        }

        // "LeftStick.Up" style: push the stick fully in one direction while pressed (added to any Move).
        var parts = control.Split('.');
        if (parts.Length != 2 || Stick(parts[0]) is not { } stick) return;
        if (!stick.State.SetDirection(parts[1], pressed)) return;
        WriteStick(stick);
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

/// <summary>
/// One stick's wanted position: the last Move plus the "Stick.Direction" presses held now, added and clamped to
/// -1..1 (+Y is down). Plain maths, no ViGEm, so it's tested on any OS.
/// </summary>
public sealed class StickState
{
    private float _moveX, _moveY;
    private bool _up, _down, _left, _right;

    public void Move(float x, float y)
    {
        _moveX = float.IsFinite(x) ? x : 0;
        _moveY = float.IsFinite(y) ? y : 0;
    }

    /// <summary>Hold or let go of one direction ("Up", "Down", "Left", "Right", any case). False if it isn't one.</summary>
    public bool SetDirection(string direction, bool held)
    {
        switch (direction.ToLowerInvariant())
        {
            case "up": _up = held; return true;
            case "down": _down = held; return true;
            case "left": _left = held; return true;
            case "right": _right = held; return true;
            default: return false;
        }
    }

    public (float X, float Y) Position => (
        Math.Clamp(_moveX + (_right ? 1 : 0) - (_left ? 1 : 0), -1f, 1f),
        Math.Clamp(_moveY + (_down ? 1 : 0) - (_up ? 1 : 0), -1f, 1f));

    public void Reset()
    {
        _moveX = _moveY = 0;
        _up = _down = _left = _right = false;
    }
}
