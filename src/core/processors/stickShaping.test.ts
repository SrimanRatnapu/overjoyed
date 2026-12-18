import { describe, it } from "vitest";

// Task B2 (docs/PERSON_B_TASKS.md): port StickShapingTests.cs from PR #1, then stickShaping.ts.
describe("StickShapingProcessor", () => {
  it.todo("passes press and release signals through unchanged");
  it.todo("turns (0.1, 0) into (0, 0) with deadZone 0.15");
  it.todo("keeps full tilt (1, 0), and clamps (2, 0) to (1, 0)");
  it.todo("makes half tilt smaller with exponent 2 than with exponent 1");
  it.todo("keeps the direction of a diagonal");
  it.todo("smooths 0 → 1 to 0.5, then 0.75, with smoothing 0.5");
  it.todo("keeps smoothing separate per trigger");
  it.todo("gives (0, 0) for (0, 0) and NaN, and throws for bad options");
  it.todo("reaches exactly (0, 0) after letting go, with smoothing 0.5");
});
