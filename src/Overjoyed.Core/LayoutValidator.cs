namespace Overjoyed.Core;

/// <summary>
/// Checks a layout against the modules that are actually available, before the engine starts.
/// TODO (Person B, task B5): implement as described in docs/PERSON_B_TASKS.md, test first.
/// </summary>
public static class LayoutValidator
{
    /// <summary>Human-readable problems, e.g. "Unknown trigger 'dial.nrth' (binding 1)". Empty = valid.</summary>
    public static IReadOnlyList<string> Validate(Layout layout, IEnumerable<IInputModule> inputs, IEnumerable<IOutputModule> outputs) =>
        throw new NotImplementedException("Task B5");
}
