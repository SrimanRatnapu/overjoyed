import { describe, it } from "vitest";

// Task B3 (docs/PERSON_B_TASKS.md): replace each it.todo with a real test, then implement layoutValidator.ts.
describe("validateLayout", () => {
  it.todo("returns no problems for a valid layout");
  it.todo("reports an empty layout name");
  it.todo("reports an empty trigger, output or control, and skips that binding's other checks");
  it.todo("reports an unknown trigger");
  it.todo("reports an unknown output");
  it.todo("reports a control that output doesn't have");
  it.todo("reports a move trigger bound to a button, and a press bound to a stick or cursor");
  it.todo("reports a bad scale on a move binding only");
  it.todo("reports an unknown behavior");
  it.todo("reports a duplicate trigger + output + control");
  it.todo("lists every problem of a layout with several");
  it.todo("passes both sample layouts in layouts/");
});
