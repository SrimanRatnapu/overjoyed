import { GAMEPAD_BUTTONS } from "./builtins";
import type { Signal } from "./signal";

/** One reading of a pad in the browser's "standard" mapping: button values 0..1 and axes -1..1 (+y down). */
export interface PadSnapshot {
  buttons: number[];
  axes: number[];
}

const ANALOG = new Set(["LT", "RT"]);
const PRESS_AT = 0.5;
const RELEASE_BELOW = 0.4;

/**
 * Turns pad readings into signals: a press or release when a button changes, and a move for each stick on every
 * reading (processors like smoothing, and the cursor, need the steady stream). LT and RT press above 50% and release
 * below 40%, so a trigger resting near the line doesn't flicker. A pad that goes away releases everything and
 * centres its sticks, so nothing stays held in the game.
 */
export class GamepadTracker {
  private readonly down = new Set<string>();
  private sticksMoved = false;

  constructor(private readonly prefix = "gamepad") {}

  update(pad: PadSnapshot | null): Signal[] {
    const signals: Signal[] = [];
    if (!pad) {
      for (const name of this.down) signals.push({ trigger: `${this.prefix}.${name}`, kind: "release" });
      this.down.clear();
      if (this.sticksMoved) {
        signals.push({ trigger: `${this.prefix}.LeftStick`, kind: "move", x: 0, y: 0 });
        signals.push({ trigger: `${this.prefix}.RightStick`, kind: "move", x: 0, y: 0 });
        this.sticksMoved = false;
      }
      return signals;
    }
    GAMEPAD_BUTTONS.forEach((name, i) => {
      const value = pad.buttons[i] ?? 0;
      const wasDown = this.down.has(name);
      const isDown = ANALOG.has(name) ? (wasDown ? value >= RELEASE_BELOW : value > PRESS_AT) : value > PRESS_AT;
      if (isDown && !wasDown) {
        this.down.add(name);
        signals.push({ trigger: `${this.prefix}.${name}`, kind: "press" });
      } else if (!isDown && wasDown) {
        this.down.delete(name);
        signals.push({ trigger: `${this.prefix}.${name}`, kind: "release" });
      }
    });
    signals.push({ trigger: `${this.prefix}.LeftStick`, kind: "move", x: axis(pad, 0), y: axis(pad, 1) });
    signals.push({ trigger: `${this.prefix}.RightStick`, kind: "move", x: axis(pad, 2), y: axis(pad, 3) });
    this.sticksMoved = true;
    return signals;
  }
}

function axis(pad: PadSnapshot, i: number): number {
  const v = pad.axes[i] ?? 0;
  return Number.isFinite(v) ? Math.max(-1, Math.min(1, v)) : 0;
}
