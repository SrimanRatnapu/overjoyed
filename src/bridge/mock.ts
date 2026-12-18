import { BUILTIN_OUTPUTS } from "../core/builtins";
import { BridgeError, type Bridge, type BridgeOutput, type EventType, type Events, type RequestType, type Requests } from "./messages";

export interface MockLogEntry {
  id: number;
  at: number;
  direction: "out" | "in" | "note";
  text: string;
}

export interface MockState {
  /** Held controls as "output.control", e.g. "xbox.A". */
  pressed: ReadonlySet<string>;
  /** Stick positions by "output.control", e.g. "xbox.LeftStick". */
  sticks: Readonly<Record<string, { x: number; y: number }>>;
  log: readonly MockLogEntry[];
  outputs: readonly BridgeOutput[];
}

/** Where the mock keeps "C# storage": localStorage in the browser, a Map in tests. */
export interface KeyValueStore {
  get(key: string): string | null;
  set(key: string, value: string): void;
  delete(key: string): void;
  keys(): string[];
}

export function memoryStore(): KeyValueStore {
  const m = new Map<string, string>();
  return { get: (k) => m.get(k) ?? null, set: (k, v) => void m.set(k, v), delete: (k) => void m.delete(k), keys: () => [...m.keys()] };
}

export function localStore(prefix = "overjoyed:"): KeyValueStore {
  return {
    get: (k) => localStorage.getItem(prefix + k),
    set: (k, v) => localStorage.setItem(prefix + k, v),
    delete: (k) => localStorage.removeItem(prefix + k),
    keys: () => Object.keys(localStorage).filter((k) => k.startsWith(prefix)).map((k) => k.slice(prefix.length)),
  };
}

const LOG_LIMIT = 200;
const WATCHDOG_MS = 2000;

/**
 * Stands in for Anthony's C# app in a normal browser: answers every request the way docs/BRIDGE_API.md says, keeps
 * what's held so the hub can show it, and logs every message. It also plays the C# side's safety rules: taps are
 * timed here, and everything is released if the heartbeat stops for 2 s.
 */
export class MockBridge implements Bridge {
  readonly kind = "mock" as const;
  private readonly handlers = new Map<string, Set<(data: never) => void>>();
  private readonly listeners = new Set<() => void>();
  private pressed = new Set<string>();
  private sticks: Record<string, { x: number; y: number }> = {};
  private log: MockLogEntry[] = [];
  private outputs: BridgeOutput[] = BUILTIN_OUTPUTS.map((o) => ({ id: o.id, name: o.name ?? o.id, available: true, controls: o.controls }));
  private nextLogId = 1;
  private lastHeartbeat = 0;
  private watchdog: ReturnType<typeof setInterval> | null = null;
  private state: MockState;
  /** Log heartbeats too (off: one every 500 ms would bury everything else). */
  logHeartbeats = false;

  constructor(private readonly store: KeyValueStore = memoryStore()) {
    this.state = this.snapshot();
  }

  // ---- Bridge ----

  request<K extends RequestType>(type: K, data: Requests[K][0]): Promise<Requests[K][1]> {
    if (type !== "heartbeat" || this.logHeartbeats) this.addLog("out", `${type} ${describe(data)}`);
    try {
      return Promise.resolve(this.answer(type, data) as Requests[K][1]);
    } catch (e) {
      return Promise.reject(e);
    }
  }

  on<K extends EventType>(type: K, handler: (data: Events[K]) => void): () => void {
    let set = this.handlers.get(type);
    if (!set) this.handlers.set(type, (set = new Set()));
    set.add(handler as (data: never) => void);
    return () => set.delete(handler as (data: never) => void);
  }

  // ---- for the mock panel and tests ----

  /** Pretend the C# side sent an event, e.g. a game coming to the front. */
  emit<K extends EventType>(type: K, data: Events[K]): void {
    this.addLog("in", `${type} ${describe(data)}`);
    for (const h of this.handlers.get(type) ?? []) h(data as never);
  }

  /** Pretend an output became available or not (e.g. ViGEmBus missing). */
  setOutputAvailable(id: string, available: boolean, reason?: string): void {
    this.outputs = this.outputs.map((o) => (o.id === id ? { ...o, available, reason: available ? undefined : reason } : o));
    this.emit("outputs.changed", { outputs: this.outputs });
  }

  getState(): MockState {
    return this.state;
  }

  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  clearLog(): void {
    this.log = [];
    this.changed();
  }

  dispose(): void {
    if (this.watchdog) clearInterval(this.watchdog);
    this.watchdog = null;
  }

  // ---- the pretend C# app ----

  private answer(type: RequestType, data: unknown): unknown {
    const d = data as Record<string, unknown>;
    switch (type) {
      case "hello":
        this.releaseAll("the page said hello");
        return { apiVersion: 0, appVersion: "mock", outputs: this.outputs, inputs: [] };
      case "outputs.list":
        return { outputs: this.outputs };
      case "output.press":
        this.held(d, true);
        return {};
      case "output.release":
        this.held(d, false);
        return {};
      case "output.tap": {
        const key = this.check(d);
        this.pressed.add(key);
        this.changed();
        setTimeout(() => {
          this.pressed.delete(key);
          this.changed();
        }, typeof d.holdMs === "number" ? d.holdMs : 50);
        return {};
      }
      case "output.move": {
        const key = this.check(d);
        const control = this.control(d);
        if (control?.kind === "stick") this.sticks = { ...this.sticks, [key]: { x: Number(d.x), y: Number(d.y) } };
        this.changed();
        return {};
      }
      case "output.releaseAll":
        this.releaseAll();
        return {};
      case "heartbeat":
        this.lastHeartbeat = Date.now();
        this.startWatchdog();
        return {};
      case "storage.get":
        return { value: this.store.get(String(d.key)) };
      case "storage.set":
        this.store.set(String(d.key), String(d.value));
        return {};
      case "storage.delete":
        this.store.delete(String(d.key));
        return {};
      case "storage.list":
        return { keys: this.store.keys().filter((k) => k.startsWith(String(d.prefix ?? ""))) };
      case "file.save":
        return { saved: downloadFile(String(d.suggestedName), String(d.content)) };
      case "file.open":
        throw new BridgeError("unsupported", "In a normal browser, use the file picker instead.");
      default:
        throw new BridgeError("unknown_type", `Unknown message type '${String(type)}'.`);
    }
  }

  private control(d: Record<string, unknown>) {
    const o = this.outputs.find((x) => x.id.toLowerCase() === String(d.output).toLowerCase());
    return o?.controls.find((c) => c.name.toLowerCase() === String(d.control).toLowerCase());
  }

  private check(d: Record<string, unknown>): string {
    const o = this.outputs.find((x) => x.id.toLowerCase() === String(d.output).toLowerCase());
    if (!o) throw new BridgeError("unknown_output", `There's no output '${String(d.output)}'.`);
    if (!o.available) throw new BridgeError("unavailable", `${o.name} isn't available${o.reason ? `: ${o.reason}` : "."}`);
    const c = this.control(d);
    if (!c) throw new BridgeError("unknown_control", `${o.name} has no control '${String(d.control)}'.`);
    return `${o.id}.${c.name}`;
  }

  private held(d: Record<string, unknown>, down: boolean): void {
    const key = this.check(d);
    if (down) this.pressed.add(key);
    else this.pressed.delete(key);
    this.changed();
  }

  private releaseAll(why?: string): void {
    const had = this.pressed.size > 0 || Object.values(this.sticks).some((s) => s.x !== 0 || s.y !== 0);
    this.pressed = new Set();
    this.sticks = {};
    if (why && had) this.addLog("note", `Released everything: ${why}.`);
    this.changed();
  }

  private startWatchdog(): void {
    if (this.watchdog) return;
    this.watchdog = setInterval(() => {
      if (Date.now() - this.lastHeartbeat > WATCHDOG_MS) {
        this.releaseAll("no heartbeat for 2 s");
        if (this.watchdog) clearInterval(this.watchdog);
        this.watchdog = null;
      }
    }, 500);
  }

  private addLog(direction: MockLogEntry["direction"], text: string): void {
    this.log = [...this.log.slice(-(LOG_LIMIT - 1)), { id: this.nextLogId++, at: Date.now(), direction, text }];
    this.changed();
  }

  private changed(): void {
    this.state = this.snapshot();
    for (const l of this.listeners) l();
  }

  private snapshot(): MockState {
    return { pressed: new Set(this.pressed), sticks: { ...this.sticks }, log: this.log, outputs: this.outputs };
  }
}

function describe(data: unknown): string {
  if (!data || typeof data !== "object") return "";
  const d = data as Record<string, unknown>;
  if ("output" in d && "control" in d) {
    const xy = "x" in d ? ` (${round(d.x)}, ${round(d.y)})` : "";
    return `${String(d.output)} ${String(d.control)}${xy}`;
  }
  if ("value" in d && typeof d.value === "string") return `${String(d.key)} (${d.value.length} characters)`;
  const text = JSON.stringify(d);
  return text === "{}" ? "" : text.length > 80 ? text.slice(0, 77) + "..." : text;
}

function round(n: unknown): string {
  return typeof n === "number" ? String(Math.round(n * 100) / 100) : String(n);
}

function downloadFile(name: string, content: string): boolean {
  if (typeof document === "undefined") return false;
  const url = URL.createObjectURL(new Blob([content], { type: "application/json" }));
  const a = document.createElement("a");
  a.href = url;
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
  return true;
}
