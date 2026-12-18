import type { KnownOutput, KnownTrigger, Layout } from "./layout";

/**
 * Every problem in a layout, as messages a player understands ("Binding 2: unknown trigger 'dial.nrth'.").
 * An empty list means the layout is fine.
 *
 * TODO (Person B, task B3, by Jan 2): implement this. The spec and tests are in docs/PERSON_B_TASKS.md.
 * The controller designer calls it; until it's done, the designer says the check isn't available.
 */
export function validateLayout(layout: Layout, triggers: KnownTrigger[], outputs: KnownOutput[]): string[] {
  void layout;
  void triggers;
  void outputs;
  throw new Error("validateLayout isn't done yet (task B3).");
}
