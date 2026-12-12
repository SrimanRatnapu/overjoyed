namespace Overjoyed.Core.Processors;

/// <summary>
/// Tremor filter: drops a press (and its release) that comes too soon after the last accepted press of the same trigger.
/// TODO (Person B, task B4): implement as described in docs/PERSON_B_TASKS.md, test first.
/// </summary>
public sealed class DebounceProcessor : IProcessor
{
    private readonly TimeProvider _time;

    public DebounceProcessor(TimeProvider time) => _time = time;

    public TimeSpan MinimumGap { get; init; } = TimeSpan.FromMilliseconds(150);

    public Signal? Process(Signal signal) => throw new NotImplementedException("Task B4");
}
