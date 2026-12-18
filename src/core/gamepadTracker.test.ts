import { describe, expect, it } from "vitest";
import { GamepadTracker, type PadSnapshot } from "./gamepadTracker";

const pad = (buttons: Record<number, number> = {}, axes: number[] = [0, 0, 0, 0]): PadSnapshot => ({
  buttons: Array.from({ length: 17 }, (_, i) => buttons[i] ?? 0),
  axes,
});
const presses = (signals: { kind: string; trigger: string }[]) => signals.filter((s) => s.kind !== "move").map((s) => `${s.kind} ${s.trigger}`);

describe("GamepadTracker", () => {
  it("sends a press and a release when a button changes, and stick moves every time", () => {
    const t = new GamepadTracker();
    const first = t.update(pad({ 0: 1 }, [0.5, -1, 0, 0]));
    expect(presses(first)).toEqual(["press gamepad.A"]);
    expect(first.filter((s) => s.kind === "move")).toEqual([
      { trigger: "gamepad.LeftStick", kind: "move", x: 0.5, y: -1 },
      { trigger: "gamepad.RightStick", kind: "move", x: 0, y: 0 },
    ]);
    expect(presses(t.update(pad({ 0: 1 })))).toEqual([]);
    expect(presses(t.update(pad()))).toEqual(["release gamepad.A"]);
  });

  it("presses LT above 50% and releases it only below 40%", () => {
    const t = new GamepadTracker();
    expect(presses(t.update(pad({ 6: 0.45 })))).toEqual([]);
    expect(presses(t.update(pad({ 6: 0.6 })))).toEqual(["press gamepad.LT"]);
    expect(presses(t.update(pad({ 6: 0.45 })))).toEqual([]);
    expect(presses(t.update(pad({ 6: 0.3 })))).toEqual(["release gamepad.LT"]);
  });

  it("releases everything and centres the sticks when the pad goes away", () => {
    const t = new GamepadTracker();
    t.update(pad({ 0: 1, 12: 1 }, [1, 0, 0, 0]));
    expect(t.update(null)).toEqual([
      { trigger: "gamepad.A", kind: "release" },
      { trigger: "gamepad.Up", kind: "release" },
      { trigger: "gamepad.LeftStick", kind: "move", x: 0, y: 0 },
      { trigger: "gamepad.RightStick", kind: "move", x: 0, y: 0 },
    ]);
    expect(t.update(null)).toEqual([]);
  });

  it("clamps axes and treats NaN as centred", () => {
    const t = new GamepadTracker();
    const moves = t.update(pad({}, [2, NaN, 0, 0])).filter((s) => s.kind === "move");
    expect(moves[0]).toEqual({ trigger: "gamepad.LeftStick", kind: "move", x: 1, y: 0 });
  });
});
