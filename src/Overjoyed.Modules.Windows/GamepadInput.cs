using Overjoyed.Core;

namespace Overjoyed.Modules.Windows;

/// <summary>
/// Input: a physical gamepad, including a Quadstick set to "Xbox 360" mode (it shows up as a normal pad).
///
/// TODO (Person B, task B2: the full spec is in docs/PERSON_B_TASKS.md, which wins if this differs):
///   1. In Start(), launch a background loop (~125 times a second) that calls XInputGetState from "xinput1_4.dll"
///      for ONE slot (P/Invoke, no NuGet package needed). Start must not throw for "no pad": report it instead.
///   2. Compare each button with last time (a small, unit-tested ButtonDiff class in Core). Raise Press/Release
///      signals named "gamepad.A", "gamepad.B", ... "gamepad.Up", ... (same names as XboxOutput).
///   3. For sticks, raise a Move signal "gamepad.LeftStick"/"gamepad.RightStick" on EVERY poll, with raw x, y in
///      -1..1 (+Y is DOWN, so flip XInput's Y). No dead zone here: B3 does that as a processor.
///   4. Stop() ends the loop and waits for it.
///   5. IMPORTANT: our own XboxOutput creates a virtual pad that XInput also sees. Never read its slot
///      (XboxOutput.XInputSlot), or the app reads its own output and the stick locks on.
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
