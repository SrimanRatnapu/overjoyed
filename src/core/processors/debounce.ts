import type { Clock, Processor, Signal } from "../signal";

/**
 * Tremor filter: drops a press that comes too soon after the last accepted press of the same trigger, and the
 * release that goes with it.
 *
 * TODO (Person B, task B1): implement this. The spec and the tests to write are in docs/PERSON_B_TASKS.md.
 * Until it's done, the hub doesn't use it.
 */
export class DebounceProcessor implements Processor {
  constructor(
    private readonly clock: Clock,
    private readonly options: { minimumGapMs?: number; triggerPrefix?: string } = {},
  ) {
    void this.clock;
    void this.options;
    throw new Error("DebounceProcessor isn't done yet (task B1).");
  }

  process(signal: Signal): Signal | null {
    return signal;
  }
}
