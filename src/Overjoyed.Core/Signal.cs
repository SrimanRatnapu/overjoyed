namespace Overjoyed.Core;

/// <summary>What happened to a trigger.</summary>
public enum SignalKind
{
    /// <summary>The trigger became active (hovered a dial slice, pressed a button, blinked...).</summary>
    Press,
    /// <summary>The trigger stopped being active.</summary>
    Release,
    /// <summary>A continuous value changed (stick position, gaze position). Uses X and Y.</summary>
    Move,
}

/// <summary>
/// One thing the user did, as reported by an input module.
/// TriggerId is "moduleId.triggerName", for example "dial.north" or "gamepad.A".
/// For Move signals, X and Y are usually in the range -1..1 (screen style: +Y is down).
/// </summary>
public sealed record Signal(string TriggerId, SignalKind Kind, float X = 0, float Y = 0);
