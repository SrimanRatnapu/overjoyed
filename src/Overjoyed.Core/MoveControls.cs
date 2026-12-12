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
