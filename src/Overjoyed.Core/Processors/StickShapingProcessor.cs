namespace Overjoyed.Core.Processors;

/// <summary>
/// "Accessible aim" v1: dead zone, response curve and smoothing for Move signals (sticks, gaze).
/// TODO (Person B, task B3): implement as described in docs/PERSON_B_TASKS.md, test first.
/// </summary>
public sealed class StickShapingProcessor : IProcessor
{
    /// <summary>Movements shorter than this (0..1) become zero. Ignores small tremors.</summary>
    public float DeadZone { get; init; } = 0.15f;

    /// <summary>1 = linear. Above 1 = finer control near the centre.</summary>
    public float Exponent { get; init; } = 1.5f;

    /// <summary>0 = off. Closer to 1 = smoother but laggier.</summary>
    public float Smoothing { get; init; } = 0f;

    public Signal? Process(Signal signal) => throw new NotImplementedException("Task B3");
}
