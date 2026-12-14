namespace Overjoyed.Core;

/// <summary>
/// Optional extra for an output module: which of its Controls only react to Move (a stick, a cursor), not to
/// Press/Release. Lets tools like the output tester and the layout editor treat them differently.
/// An addition next to IOutputModule, not a change to it: modules that don't implement it keep working.
/// </summary>
public interface IHasMoveControls
{
    IReadOnlyList<string> MoveControls { get; }
}

/// <summary>
/// Optional extra for an input module: which of its Triggers send Move signals (a stick, a gaze point) rather than
/// Press/Release. The layout editor uses it to offer a stick only the controls that react to Move (IHasMoveControls),
/// and a press only the others. Modules that don't implement it are treated as presses only.
/// </summary>
public interface IHasMoveTriggers
{
    /// <summary>Full trigger ids, e.g. "gamepad.LeftStick". Each one is also in Triggers.</summary>
    IReadOnlyList<string> MoveTriggers { get; }
}
