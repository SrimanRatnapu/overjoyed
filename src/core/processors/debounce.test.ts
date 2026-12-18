import { describe, it } from "vitest";

// Task B1 (docs/PERSON_B_TASKS.md): replace each it.todo with a real test, then implement debounce.ts.
// A fake clock: `let now = 0; const clock = () => now;` and move time with `now += 100`.
describe("DebounceProcessor", () => {
  it.todo("accepts the first press");
  it.todo("drops a second press 100 ms later, and its release");
  it.todo("accepts a press 200 ms later");
  it.todo("doesn't let different triggers block each other");
  it.todo("never drops move signals");
  it.todo("never drops a dial.north press with the default prefix");
  it.todo("lets the next accepted press's release through after a dropped press and release");
  it.todo("treats GAMEPAD.A and gamepad.a as the same trigger");
  it.todo("throws a RangeError for a negative or non-finite minimumGapMs");
});
