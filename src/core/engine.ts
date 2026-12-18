import { behaviorOf, scaleOf, type ControlKind, type KnownOutput, type Layout } from "./layout";
import { idKey, sameId, type Processor, type Signal } from "./signal";

/**
 * Where the engine's decisions go: the bridge to the C# app in the hub, a recorder in tests.
 * Calls are fire-and-forget; a sink reports its own failures (see Engine.report).
 */
export interface OutputSink {
  press(output: string, control: string): void;
  release(output: string, control: string): void;
  /** A short press, timed on the C# side (JS timers run late in background windows). */
  tap(output: string, control: string): void;
  move(output: string, control: string, x: number, y: number): void;
  /** Release everything and centre the sticks. */
  releaseAll(): void;
}

export interface EngineOptions {
  sink: OutputSink;
  /** Which controls move (sticks, the cursor). Anything not listed is a button. */
  outputs: KnownOutput[];
  processors?: Processor[];
  /** Status and problems, in words the player understands. */
  report?: (message: string) => void;
}

type HeldKey = string; // "output|control", lower case

/**
 * The heart of the hub: signals from the input modules go through the processors, then the active layout's
 * bindings decide what to send to the output sink.
 *
 * Rules (from the C# version, all tested):
 * - Hold keeps a control down while its trigger is active; Tap sends one short press; Toggle holds on the first
 *   press and lets go on the next.
 * - Two triggers holding the same control: it's released only when both have let go.
 * - Moves are scaled by the binding's scale. Several triggers on one stick add up, clamped to -1..1. The cursor gets
 *   each step as it comes.
 * - stop() and a module error release everything; a layout switch keeps what both layouts hold without a break.
 * - Signals while stopped are ignored.
 */
export class Engine {
  private readonly sink: OutputSink;
  private readonly report: (message: string) => void;
  private processors: Processor[];
  private outputs: KnownOutput[];
  private layout: Layout = { name: "Empty", bindings: [] };
  private running = false;

  /** Triggers currently pressed, lower case. */
  private readonly activeTriggers = new Set<string>();
  /** The last move of each move trigger that isn't centred, lower case. */
  private readonly lastMoves = new Map<string, { x: number; y: number }>();
  /** Held controls and who holds them: trigger ids, or "toggle:<trigger>" for a toggle. */
  private readonly holders = new Map<HeldKey, { output: string; control: string; by: Set<string> }>();
  /** Per stick: each trigger's contribution, and the value last sent. */
  private readonly sticks = new Map<HeldKey, { output: string; control: string; parts: Map<string, { x: number; y: number }>; sent: { x: number; y: number } }>();

  constructor(options: EngineOptions) {
    this.sink = options.sink;
    this.outputs = options.outputs;
    this.processors = options.processors ?? [];
    this.report = options.report ?? (() => {});
  }

  get isRunning(): boolean {
    return this.running;
  }

  get currentLayout(): Layout {
    return this.layout;
  }

  setOutputs(outputs: KnownOutput[]): void {
    this.outputs = outputs;
  }

  setProcessors(processors: Processor[]): void {
    this.processors = processors;
  }

  start(layout?: Layout): void {
    if (layout) this.layout = layout;
    this.clearState();
    this.running = true;
  }

  /** Release everything held and ignore signals until the next start(). */
  stop(): void {
    if (!this.running) return;
    this.running = false;
    this.releaseEverything();
  }

  /**
   * Switch to another layout. A control held in both stays down without a break (a game would read a release and a
   * press as a second press). Triggers still active carry into the new layout's Hold bindings and sticks; taps and
   * toggles aren't repeated.
   */
  setLayout(layout: Layout): void {
    this.layout = layout;
    if (!this.running) return;

    // What the new layout holds, given what the player is still doing.
    const wanted = new Map<HeldKey, { output: string; control: string; by: Set<string> }>();
    for (const trigger of this.activeTriggers) {
      for (const b of this.bindingsFor(trigger)) {
        if (behaviorOf(b) !== "hold" || this.kindOf(b.output, b.control) !== "button") continue;
        const key = heldKey(b.output, b.control);
        const entry = wanted.get(key) ?? { output: b.output, control: b.control, by: new Set<string>() };
        entry.by.add(trigger);
        wanted.set(key, entry);
      }
    }
    for (const [key, held] of this.holders) {
      if (!wanted.has(key)) this.safely(() => this.sink.release(held.output, held.control));
    }
    for (const [key, entry] of wanted) {
      if (!this.holders.has(key)) this.safely(() => this.sink.press(entry.output, entry.control));
    }
    this.holders.clear();
    for (const [key, entry] of wanted) this.holders.set(key, entry);

    // Sticks: rebuild from the last moves of triggers still pushed.
    const oldSticks = new Map(this.sticks);
    this.sticks.clear();
    for (const [trigger, move] of this.lastMoves) this.applyMove(trigger, move.x, move.y, true);
    for (const [key, stick] of oldSticks) {
      const now = this.sticks.get(key);
      if (now) {
        // Send the new value only if it differs from what the game already has.
        now.sent = stick.sent;
        this.sendStick(now);
      } else if (stick.sent.x !== 0 || stick.sent.y !== 0) {
        this.safely(() => this.sink.move(stick.output, stick.control, 0, 0));
      }
    }
    for (const stick of this.sticks.values()) if (!oldSticks.has(heldKey(stick.output, stick.control))) this.sendStick(stick);
  }

  /** Process one signal from an input module. */
  handle(signal: Signal): void {
    if (!this.running) return;
    let s: Signal | null = signal;
    for (const p of this.processors) {
      if (!s) break;
      try {
        s = p.process(s);
      } catch (e) {
        this.report(`A processor failed: ${message(e)}`);
        return;
      }
    }
    if (!s) return;
    const trigger = idKey(s.trigger);

    switch (s.kind) {
      case "press":
        if (this.activeTriggers.has(trigger)) return; // a repeated press (e.g. key auto-repeat) does nothing
        this.activeTriggers.add(trigger);
        for (const b of this.bindingsFor(trigger)) {
          if (this.kindOf(b.output, b.control) !== "button") continue;
          const behavior = behaviorOf(b);
          if (behavior === "tap") this.safely(() => this.sink.tap(b.output, b.control));
          else if (behavior === "toggle") {
            const toggleId = `toggle:${trigger}`;
            const held = this.holders.get(heldKey(b.output, b.control));
            if (held?.by.has(toggleId)) this.unhold(b.output, b.control, toggleId);
            else this.hold(b.output, b.control, toggleId);
          } else this.hold(b.output, b.control, trigger);
        }
        break;
      case "release":
        if (!this.activeTriggers.delete(trigger)) return;
        for (const b of this.bindingsFor(trigger)) {
          if (behaviorOf(b) === "hold") this.unhold(b.output, b.control, trigger);
        }
        break;
      case "move": {
        const x = finite(s.x);
        const y = finite(s.y);
        if (x === 0 && y === 0) this.lastMoves.delete(trigger);
        else this.lastMoves.set(trigger, { x, y });
        this.applyMove(trigger, x, y, false);
        break;
      }
    }
  }

  /**
   * Let go of everything a module's triggers are doing (the module stopped or failed). Its held controls are
   * released and its sticks centred, as if the player had let go.
   */
  releaseModule(moduleId: string): void {
    const prefix = idKey(moduleId) + ".";
    for (const trigger of [...this.activeTriggers]) {
      if (trigger.startsWith(prefix)) this.handle({ trigger, kind: "release" });
    }
    for (const trigger of [...this.lastMoves.keys()]) {
      if (trigger.startsWith(prefix)) this.handle({ trigger, kind: "move", x: 0, y: 0 });
    }
  }

  // ---- internals ----

  private bindingsFor(trigger: string) {
    return this.layout.bindings.filter((b) => sameId(b.trigger, trigger));
  }

  private kindOf(output: string, control: string): ControlKind {
    const o = this.outputs.find((x) => sameId(x.id, output));
    return o?.controls.find((c) => sameId(c.name, control))?.kind ?? "button";
  }

  private hold(output: string, control: string, by: string): void {
    const key = heldKey(output, control);
    let held = this.holders.get(key);
    if (!held) {
      held = { output, control, by: new Set() };
      this.holders.set(key, held);
      this.safely(() => this.sink.press(output, control));
    }
    held.by.add(by);
  }

  private unhold(output: string, control: string, by: string): void {
    const key = heldKey(output, control);
    const held = this.holders.get(key);
    if (!held || !held.by.delete(by)) return;
    if (held.by.size === 0) {
      this.holders.delete(key);
      this.safely(() => this.sink.release(held.output, held.control));
    }
  }

  private applyMove(trigger: string, x: number, y: number, quiet: boolean): void {
    for (const b of this.bindingsFor(trigger)) {
      const kind = this.kindOf(b.output, b.control);
      const scale = scaleOf(b);
      if (kind === "cursor") {
        if (!quiet && (x !== 0 || y !== 0)) this.safely(() => this.sink.move(b.output, b.control, x * scale, y * scale));
      } else if (kind === "stick") {
        const key = heldKey(b.output, b.control);
        let stick = this.sticks.get(key);
        if (!stick) {
          stick = { output: b.output, control: b.control, parts: new Map(), sent: { x: 0, y: 0 } };
          this.sticks.set(key, stick);
        }
        if (x === 0 && y === 0) stick.parts.delete(trigger);
        else stick.parts.set(trigger, { x: x * scale, y: y * scale });
        if (!quiet) this.sendStick(stick);
      }
    }
  }

  private sendStick(stick: { output: string; control: string; parts: Map<string, { x: number; y: number }>; sent: { x: number; y: number } }): void {
    let x = 0;
    let y = 0;
    for (const p of stick.parts.values()) {
      x += p.x;
      y += p.y;
    }
    x = clamp(x);
    y = clamp(y);
    if (x === stick.sent.x && y === stick.sent.y) return;
    stick.sent = { x, y };
    this.safely(() => this.sink.move(stick.output, stick.control, x, y));
  }

  private releaseEverything(): void {
    for (const held of this.holders.values()) this.safely(() => this.sink.release(held.output, held.control));
    for (const stick of this.sticks.values()) {
      if (stick.sent.x !== 0 || stick.sent.y !== 0) this.safely(() => this.sink.move(stick.output, stick.control, 0, 0));
    }
    this.safely(() => this.sink.releaseAll());
    this.clearState();
  }

  private clearState(): void {
    this.activeTriggers.clear();
    this.lastMoves.clear();
    this.holders.clear();
    this.sticks.clear();
  }

  private safely(action: () => void): void {
    try {
      action();
    } catch (e) {
      this.report(`Couldn't send to the output: ${message(e)}`);
    }
  }
}

function heldKey(output: string, control: string): HeldKey {
  return `${idKey(output)}|${idKey(control)}`;
}

function finite(n: number | undefined): number {
  return typeof n === "number" && Number.isFinite(n) ? n : 0;
}

function clamp(n: number): number {
  return Math.max(-1, Math.min(1, n));
}

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e);
}
