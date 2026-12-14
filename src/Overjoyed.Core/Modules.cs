namespace Overjoyed.Core;

// The three kinds of module. Everything the app can do is one of these.
//
//   INPUT  ──Signal──▶  PROCESSORS  ──Signal──▶  LAYOUT (bindings)  ──▶  OUTPUT
//   dial, gamepad,      aim assist,              "dial.north → xbox       keyboard, mouse,
//   Quadstick, blink    dead zone, dwell         LeftStick.Up (Hold)"     xbox, switch, serial
//
// Don't change these interfaces without telling the other person: every module depends on them.

/// <summary>Something the user controls: produces Signals.</summary>
public interface IInputModule
{
    /// <summary>Short id used as the prefix of trigger ids, e.g. "dial".</summary>
    string Id { get; }

    /// <summary>Name shown to the user, e.g. "On-screen dial".</summary>
    string DisplayName { get; }

    /// <summary>Full trigger ids this module can raise, e.g. "dial.north". Used by the layout editor.</summary>
    IReadOnlyList<string> Triggers { get; }

    /// <summary>Raised whenever the user does something. May be raised from any thread.</summary>
    event Action<Signal>? SignalRaised;

    void Start();

    /// <summary>
    /// Stop. No signal may be raised once this returns: a module with its own thread (e.g. polling a gamepad) waits
    /// for it here. (The engine also ignores late signals, but don't rely on that.)
    /// </summary>
    void Stop();
}

/// <summary>Something the app controls: a keyboard, a virtual Xbox pad, a serial device...</summary>
public interface IOutputModule
{
    /// <summary>Short id used in layouts, e.g. "xbox".</summary>
    string Id { get; }

    string DisplayName { get; }

    /// <summary>Control names this module understands, e.g. "A", "LeftStick". Used by the layout editor.</summary>
    IReadOnlyList<string> Controls { get; }

    /// <summary>Connect to the device. May throw if the device or driver is missing.</summary>
    void Start();
    void Stop();

    void Press(string control);
    void Release(string control);

    /// <summary>Set a continuous control, e.g. a stick, to (x, y). Usually -1..1, +Y is down.</summary>
    void Move(string control, float x, float y);
}

/// <summary>
/// Optional step between inputs and the layout: smooth, filter, or drop signals.
/// Examples for later: accessible aim assist, dwell-to-click, debounce for tremors.
/// </summary>
public interface IProcessor
{
    /// <summary>Return the (possibly changed) signal, or null to drop it.</summary>
    Signal? Process(Signal signal);
}
