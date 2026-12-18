import { beforeEach, describe, expect, it } from "vitest";
import { DialLogic, type DialOptions } from "./dial";
import type { Signal } from "./signal";
import { FakeTimers } from "./timers.test-helpers";

let timers: FakeTimers;
let signals: string[];

function dial(options: DialOptions = {}) {
  return new DialLogic(timers, (s: Signal) => signals.push(`${s.kind} ${s.trigger}`), options);
}

beforeEach(() => {
  timers = new FakeTimers();
  signals = [];
});

// Points 100 px from the centre in each direction (+y is down).
const N = [0, -100] as const;
const E = [100, 0] as const;
const S = [0, 100] as const;
const W = [-100, 0] as const;

describe("DialLogic", () => {
  it("names four slices by compass direction, clockwise from north", () => {
    const d = dial();
    expect([N, E, S, W].map(([x, y]) => d.sliceAt(x, y))).toEqual([0, 1, 2, 3]);
    expect([0, 1, 2, 3].map((i) => d.triggerFor(i))).toEqual(["dial.north", "dial.east", "dial.south", "dial.west"]);
    expect(dial({ sliceCount: 8 }).triggerFor(5)).toBe("dial.slice5");
  });

  it("presses on entering a slice and releases on leaving it", () => {
    const d = dial();
    d.pointer(...N);
    d.pointer(...E);
    d.leave();
    expect(signals).toEqual(["press dial.north", "release dial.north", "press dial.east", "release dial.east"]);
  });

  it("presses nothing in the centre dead zone", () => {
    const d = dial();
    d.pointer(10, -20);
    expect(signals).toEqual([]);
    d.pointer(...N);
    d.pointer(0, -10);
    expect(signals).toEqual(["press dial.north", "release dial.north"]);
  });

  it("forgives a pointer just past a slice's edge", () => {
    const d = dial();
    d.pointer(...N);
    // 50° clockwise from north: past the 45° edge, within the 8° forgiveness.
    d.pointer(100 * Math.sin((50 * Math.PI) / 180), -100 * Math.cos((50 * Math.PI) / 180));
    expect(signals).toEqual(["press dial.north"]);
    // 60°: clearly in the east slice.
    d.pointer(100 * Math.sin((60 * Math.PI) / 180), -100 * Math.cos((60 * Math.PI) / 180));
    expect(signals).toEqual(["press dial.north", "release dial.north", "press dial.east"]);
  });

  it("keeps the slice just inside the dead zone's edge, and lets go deeper in", () => {
    const d = dial();
    d.pointer(...N);
    d.pointer(0, -35); // inside 40, outside 40 × 0.75
    expect(signals).toEqual(["press dial.north"]);
    d.pointer(0, -20);
    expect(signals).toEqual(["press dial.north", "release dial.north"]);
  });

  describe("dwell", () => {
    it("presses only after the pointer stays for the dwell time", () => {
      const d = dial({ dwellMs: 500 });
      d.pointer(...N);
      timers.advance(499);
      expect(signals).toEqual([]);
      expect(d.dwellProgress()).toBeCloseTo(0.998);
      timers.advance(1);
      expect(signals).toEqual(["press dial.north"]);
      expect(d.dwellProgress()).toBeNull();
    });

    it("cancels the wait when the pointer leaves early: nothing pressed or released", () => {
      const d = dial({ dwellMs: 500 });
      d.pointer(...N);
      timers.advance(300);
      d.pointer(...E);
      timers.advance(300);
      expect(signals).toEqual([]);
      timers.advance(200);
      expect(signals).toEqual(["press dial.east"]);
    });

    it("can change while running; 0 presses at once", () => {
      const d = dial({ dwellMs: 500 });
      d.dwell = 0;
      d.pointer(...N);
      expect(signals).toEqual(["press dial.north"]);
      expect(() => (d.dwell = -1)).toThrow(RangeError);
      expect(() => (d.dwell = 60_001)).toThrow(RangeError);
    });
  });

  describe("grace time", () => {
    it("forgives a short twitch out of a pressed slice", () => {
      const d = dial({ graceMs: 150 });
      d.pointer(...N);
      d.pointer(...E);
      timers.advance(100);
      d.pointer(...N);
      timers.advance(500);
      expect(signals).toEqual(["press dial.north"]);
    });

    it("believes the move once the grace time is over", () => {
      const d = dial({ graceMs: 150 });
      d.pointer(...N);
      d.leave();
      timers.advance(149);
      expect(signals).toEqual(["press dial.north"]);
      timers.advance(1);
      expect(signals).toEqual(["press dial.north", "release dial.north"]);
    });

    it("counts the dwell from when the pointer arrived, not from the end of the grace time", () => {
      const d = dial({ graceMs: 150, dwellMs: 500 });
      d.pointer(...N);
      timers.advance(500);
      d.pointer(...E);
      timers.advance(150); // grace over: north released, east has waited 150
      expect(signals).toEqual(["press dial.north", "release dial.north"]);
      timers.advance(350);
      expect(signals).toEqual(["press dial.north", "release dial.north", "press dial.east"]);
    });

    it("presses on return a dwell that ended while the pointer was briefly away", () => {
      const d = dial({ graceMs: 150, dwellMs: 500 });
      d.pointer(...N);
      timers.advance(450);
      d.pointer(...E);
      timers.advance(100);
      expect(signals).toEqual([]);
      d.pointer(...N);
      expect(signals).toEqual(["press dial.north"]);
    });

    it("letGo releases at once, without grace", () => {
      const d = dial({ graceMs: 150 });
      d.pointer(...N);
      d.letGo();
      expect(signals).toEqual(["press dial.north", "release dial.north"]);
      expect(timers.pendingCount).toBe(0);
    });
  });

  it("select() chooses a slice directly, for the keyboard", () => {
    const d = dial();
    d.select(2);
    d.select(null);
    expect(signals).toEqual(["press dial.south", "release dial.south"]);
  });

  it("rejects bad options", () => {
    expect(() => dial({ sliceCount: 0 })).toThrow(RangeError);
    expect(() => dial({ graceMs: 2000 })).toThrow(RangeError);
  });
});
