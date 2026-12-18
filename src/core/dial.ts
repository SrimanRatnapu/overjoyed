import { dialSliceNames } from "./builtins";
import type { Signal, Timers } from "./signal";

export interface DialOptions {
  /** Number of slices, from 1. Slice 0 is centred straight up (north), then clockwise. Default 4. */
  sliceCount?: number;
  /** Radius of the centre area where nothing is pressed, in pixels. Default 40. */
  deadZone?: number;
  /** A slice only presses after the pointer has stayed in it this long (ms). 0 = at once. Default 0. */
  dwellMs?: number;
  /**
   * A twitch out of a pressed or waiting slice shorter than this (ms) is forgiven: nothing is released, and a waiting
   * dwell keeps its time. 0 = no grace. The hub turns it on with dwell, for players with a tremor.
   */
  graceMs?: number;
  /** How far (degrees) the pointer may go past the edge of its slice before it counts as the next one. Default 8. */
  hysteresisDegrees?: number;
  /** Once in a slice, the pointer only counts as back in the dead zone below this share of deadZone. Default 0.75. */
  releaseRadiusFactor?: number;
}

export const MAX_DWELL_MS = 60_000;
export const MAX_GRACE_MS = 1_000;

/** A slice waiting for its dwell time: it presses at startedAt + lengthMs if the pointer is still in it. */
export interface PendingDwell {
  slice: number;
  startedAt: number;
  lengthMs: number;
}

/**
 * The classic Overjoyed dial as logic: a circle split into slices. Moving the pointer into a slice presses it;
 * leaving it (or entering the centre dead zone) releases it. The view (src/modules/dial) feeds pointer positions in;
 * this class has no DOM, so it's tested in Node with fake timers.
 */
export class DialLogic {
  readonly sliceCount: number;
  readonly deadZone: number;
  readonly hysteresisDegrees: number;
  readonly releaseRadiusFactor: number;
  private dwellMs: number;
  private graceMs: number;

  private hover: number | null = null;
  private pressed: number | null = null;
  private pending: (PendingDwell & { cancel: () => void; dueWhileAway: boolean }) | null = null;
  private away: { target: number | null; enteredAt: number; cancel: () => void } | null = null;
  private readonly names: string[];

  /** Called after every press, release or dwell change, e.g. to redraw. */
  onChange: () => void = () => {};

  constructor(
    private readonly timers: Timers,
    private readonly emit: (signal: Signal) => void,
    options: DialOptions = {},
  ) {
    this.sliceCount = options.sliceCount ?? 4;
    if (!Number.isInteger(this.sliceCount) || this.sliceCount < 1) throw new RangeError("sliceCount must be 1 or more.");
    this.deadZone = options.deadZone ?? 40;
    this.hysteresisDegrees = options.hysteresisDegrees ?? 8;
    this.releaseRadiusFactor = options.releaseRadiusFactor ?? 0.75;
    this.dwellMs = checkRange(options.dwellMs ?? 0, MAX_DWELL_MS, "dwellMs");
    this.graceMs = checkRange(options.graceMs ?? 0, MAX_GRACE_MS, "graceMs");
    this.names = dialSliceNames(this.sliceCount);
  }

  get currentSlice(): number | null {
    return this.pressed;
  }

  get pendingDwell(): PendingDwell | null {
    return this.pending ? { slice: this.pending.slice, startedAt: this.pending.startedAt, lengthMs: this.pending.lengthMs } : null;
  }

  /** How far the waiting dwell has got, 0..1, or null if none. */
  dwellProgress(): number | null {
    if (!this.pending) return null;
    if (this.pending.lengthMs <= 0) return 1;
    return Math.min(1, Math.max(0, (this.timers.now() - this.pending.startedAt) / this.pending.lengthMs));
  }

  triggerFor(slice: number): string {
    return `dial.${this.names[slice]}`;
  }

  get dwell(): number {
    return this.dwellMs;
  }

  set dwell(ms: number) {
    this.dwellMs = checkRange(ms, MAX_DWELL_MS, "dwellMs");
  }

  get grace(): number {
    return this.graceMs;
  }

  set grace(ms: number) {
    this.graceMs = checkRange(ms, MAX_GRACE_MS, "graceMs");
  }

  /** The pointer is at (dx, dy) pixels from the dial's centre (+y down). */
  pointer(dx: number, dy: number): void {
    this.go(this.sliceWithHysteresis(dx, dy));
  }

  /** The pointer left the dial: release (after the grace time, if set). */
  leave(): void {
    this.go(null);
  }

  /** Choose a slice directly (keyboard), or null for none. Same as hovering it, without hysteresis. */
  select(slice: number | null): void {
    this.go(slice);
  }

  /** Release now, without grace: Stop, move mode, closing. */
  letGo(): void {
    this.cancelAway();
    this.moveTo(null);
  }

  /** The slice the raw position is in, or null in the dead zone. */
  sliceAt(dx: number, dy: number): number | null {
    if (Math.hypot(dx, dy) < this.deadZone) return null;
    const span = 360 / this.sliceCount;
    return Math.floor((angleOf(dx, dy) + span / 2) / span) % this.sliceCount;
  }

  private sliceWithHysteresis(dx: number, dy: number): number | null {
    const raw = this.sliceAt(dx, dy);
    const current = this.hover;
    if (current !== null && raw !== current && this.isNear(dx, dy, current)) return current;
    return raw;
  }

  private isNear(dx: number, dy: number, slice: number): boolean {
    if (Math.hypot(dx, dy) < this.deadZone * this.releaseRadiusFactor) return false;
    if (this.sliceCount === 1) return true;
    const span = 360 / this.sliceCount;
    const centre = slice * span;
    let diff = Math.abs(angleOf(dx, dy) - centre) % 360;
    if (diff > 180) diff = 360 - diff;
    return diff <= span / 2 + this.hysteresisDegrees;
  }

  private go(target: number | null): void {
    if (target === this.hover) {
      this.comeBack();
      return;
    }
    if (this.graceMs > 0 && this.hover !== null && (this.pressed !== null || this.pending !== null)) {
      // Leaving a pressed or waiting slice: wait a moment before believing it.
      if (!this.away) {
        const away = { target, enteredAt: this.timers.now(), cancel: () => {} };
        away.cancel = this.timers.setTimeout(() => {
          if (this.away !== away) return;
          this.away = null;
          this.moveTo(away.target, away.enteredAt);
        }, this.graceMs);
        this.away = away;
      } else if (this.away.target !== target) {
        this.away.target = target;
        this.away.enteredAt = this.timers.now();
      }
      return;
    }
    this.cancelAway();
    this.moveTo(target);
  }

  // Back in the hovered slice within the grace time: nothing changes, except that a dwell that ended meanwhile presses.
  private comeBack(): void {
    if (!this.away) return;
    this.cancelAway();
    const pending = this.pending;
    if (pending?.dueWhileAway) {
      this.pending = null;
      this.pressed = pending.slice;
      this.emit({ trigger: this.triggerFor(pending.slice), kind: "press" });
      this.onChange();
    }
  }

  private moveTo(slice: number | null, enteredAt?: number): void {
    this.cancelAway();
    let changed = this.pressed !== null || this.pending !== null;
    this.hover = slice;
    this.cancelPending();
    const signals: Signal[] = [];
    if (this.pressed !== null) {
      signals.push({ trigger: this.triggerFor(this.pressed), kind: "release" });
      this.pressed = null;
    }
    if (slice !== null) {
      this.enter(slice, signals, enteredAt ?? this.timers.now());
      changed = true;
    }
    for (const s of signals) this.emit(s);
    if (changed) this.onChange();
  }

  private enter(slice: number, signals: Signal[], enteredAt: number): void {
    const left = this.dwellMs - (this.timers.now() - enteredAt);
    if (left <= 0) {
      this.pressed = slice;
      signals.push({ trigger: this.triggerFor(slice), kind: "press" });
      return;
    }
    const pending = { slice, startedAt: enteredAt, lengthMs: this.dwellMs, cancel: () => {}, dueWhileAway: false };
    pending.cancel = this.timers.setTimeout(() => {
      if (this.pending !== pending) return;
      if (this.away) {
        pending.dueWhileAway = true;
        return;
      }
      this.pending = null;
      this.pressed = slice;
      this.emit({ trigger: this.triggerFor(slice), kind: "press" });
      this.onChange();
    }, left);
    this.pending = pending;
  }

  private cancelPending(): void {
    this.pending?.cancel();
    this.pending = null;
  }

  private cancelAway(): void {
    this.away?.cancel();
    this.away = null;
  }
}

/** Degrees clockwise from straight up, 0..360, for a screen-style offset (+y down). */
function angleOf(dx: number, dy: number): number {
  const a = (Math.atan2(dx, -dy) * 180) / Math.PI;
  return a < 0 ? a + 360 : a;
}

function checkRange(ms: number, max: number, name: string): number {
  if (!Number.isFinite(ms) || ms < 0 || ms > max) throw new RangeError(`${name} must be between 0 and ${max} ms.`);
  return ms;
}
