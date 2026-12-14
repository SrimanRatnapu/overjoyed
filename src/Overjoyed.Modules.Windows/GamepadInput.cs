using Overjoyed.Core;

namespace Overjoyed.Modules.Windows;

/// <summary>
/// Input: a physical gamepad, including a Quadstick set to "Xbox 360" mode (it shows up as a normal pad).
///
/// TODO (Person B, see docs/WORK_SPLIT.md task B2):
///   1. In Start(), launch a background loop (~125 times a second) that calls XInputGetState
///      from "xinput1_4.dll" for controller slots 0..3. (P/Invoke, no NuGet package needed.)
///   2. Compare each button with last time. Raise Press/Release signals named
///      "gamepad.A", "gamepad.B", "gamepad.X", "gamepad.Y", "gamepad.LB", "gamepad.Up", ... (same names as XboxOutput).
///   3. For sticks, raise Move signals "gamepad.LeftStick"/"gamepad.RightStick" with x, y in -1..1
///      (+Y is DOWN, so flip XInput's Y). Apply a small dead zone so a resting stick sends 0, 0.
///   4. Stop() ends the loop.
///   5. IMPORTANT: our own XboxOutput creates a virtual pad that XInput will ALSO see.
///      Let the user pick which slot to read (or skip the slot that appeared after XboxOutput started),
///      otherwise the app reads its own output and loops.
///   6. Put the pure math (dead zone, stick scaling) in Overjoyed.Core so it can be unit-tested.
/// </summary>
public sealed class GamepadInput : IInputModule, IHasMoveTriggers
{
    public string Id => "gamepad";
    public string DisplayName => "Gamepad / Quadstick";

    public IReadOnlyList<string> Triggers { get; } = new[]
    {
        "A", "B", "X", "Y", "LB", "RB", "LS", "RS", "Start", "Back", "Up", "Down", "Left", "Right",
        "LT", "RT", "LeftStick", "RightStick",
    }.Select(name => $"gamepad.{name}").ToList();

    /// <summary>The sticks send Move signals; everything else (LT and RT too) presses and releases.</summary>
    public IReadOnlyList<string> MoveTriggers { get; } = new[] { "gamepad.LeftStick", "gamepad.RightStick" };

#pragma warning disable CS0067 // not raised yet: TODO above
    public event Action<Signal>? SignalRaised;
#pragma warning restore CS0067

    public void Start() { /* TODO (Person B) */ }

    public void Stop() { /* TODO (Person B) */ }
}
