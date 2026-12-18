// The basic types every module, processor and the engine share.
// Don't change these without telling the team: everything plugs into them.

export type SignalKind = "press" | "release" | "move";

/**
 * One thing the player did. trigger is "moduleId.name", e.g. "dial.north" or "gamepad.A".
 * For "move", x and y are -1..1, screen style: +y is down.
 */
export interface Signal {
  trigger: string;
  kind: SignalKind;
  x?: number;
  y?: number;
}

/** A step between inputs and the layout. Returns the (possibly changed) signal, or null to drop it. */
export interface Processor {
  process(signal: Signal): Signal | null;
}

/** The time in milliseconds, from a clock that never jumps back. performance.now() in the app; a fake in tests. */
export type Clock = () => number;

/** Timers, passed in so tests can use a fake. setTimeout returns a function that cancels it. */
export interface Timers {
  now: Clock;
  setTimeout(callback: () => void, ms: number): () => void;
}

export const realTimers: Timers = {
  now: () => performance.now(),
  setTimeout(callback, ms) {
    const handle = setTimeout(callback, ms);
    return () => clearTimeout(handle);
  },
};

/** Ids, control names and process names compare ignoring letter case, everywhere. */
export function sameId(a: string, b: string): boolean {
  return a.toLowerCase() === b.toLowerCase();
}

/** The key to use in a Map for an id compared ignoring case. */
export function idKey(id: string): string {
  return id.toLowerCase();
}
