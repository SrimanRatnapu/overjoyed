import type { Processor, Signal } from "../signal";

/**
 * "Accessible aim" v1: dead zone, response curve and smoothing for move signals (sticks, gaze).
 *
 * TODO (Person B, task B2): port your C# StickShapingProcessor and its tests (PR #1). The spec is in
 * docs/PERSON_B_TASKS.md. Until it's done, the hub doesn't use it.
 */
export class StickShapingProcessor implements Processor {
  constructor(private readonly options: { deadZone?: number; exponent?: number; smoothing?: number } = {}) {
    void this.options;
    throw new Error("StickShapingProcessor isn't done yet (task B2).");
  }

  process(signal: Signal): Signal | null {
    return signal;
  }
}
