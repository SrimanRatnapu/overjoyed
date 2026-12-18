import { describe, expect, it } from "vitest";
import { BUILTIN_OUTPUTS } from "./builtins";
import { Engine, type OutputSink } from "./engine";
import type { Binding, Layout } from "./layout";
import type { Signal } from "./signal";

class Recorder implements OutputSink {
  calls: string[] = [];
  failOn?: string;
  press(o: string, c: string) { this.add(`press ${o} ${c}`); }
  release(o: string, c: string) { this.add(`release ${o} ${c}`); }
  tap(o: string, c: string) { this.add(`tap ${o} ${c}`); }
  move(o: string, c: string, x: number, y: number) { this.add(`move ${o} ${c} ${round(x)} ${round(y)}`); }
  releaseAll() { this.add("releaseAll"); }
  take(): string[] { const c = this.calls; this.calls = []; return c; }
  private add(call: string) {
    if (this.failOn && call.startsWith(this.failOn)) throw new Error("device gone");
    this.calls.push(call);
  }
}

const round = (n: number) => Math.round(n * 100) / 100;
const press = (trigger: string): Signal => ({ trigger, kind: "press" });
const release = (trigger: string): Signal => ({ trigger, kind: "release" });
const move = (trigger: string, x: number, y: number): Signal => ({ trigger, kind: "move", x, y });
const layout = (...bindings: Binding[]): Layout => ({ name: "Test", bindings });

function setup(l: Layout) {
  const sink = new Recorder();
  const messages: string[] = [];
  const engine = new Engine({ sink, outputs: BUILTIN_OUTPUTS, report: (m) => messages.push(m) });
  engine.start(l);
  return { sink, engine, messages };
}

describe("Engine", () => {
  it("holds a control while the trigger is pressed", () => {
    const { sink, engine } = setup(layout({ trigger: "dial.north", output: "keyboard", control: "W" }));
    engine.handle(press("dial.north"));
    engine.handle(release("dial.north"));
    expect(sink.take()).toEqual(["press keyboard W", "release keyboard W"]);
  });

  it("sends one tap per press, and nothing on release", () => {
    const { sink, engine } = setup(layout({ trigger: "dial.north", output: "keyboard", control: "W", behavior: "tap" }));
    engine.handle(press("dial.north"));
    engine.handle(release("dial.north"));
    engine.handle(press("dial.north"));
    expect(sink.take()).toEqual(["tap keyboard W", "tap keyboard W"]);
  });

  it("toggles: first press holds, the next releases", () => {
    const { sink, engine } = setup(layout({ trigger: "gamepad.A", output: "xbox", control: "RT", behavior: "toggle" }));
    engine.handle(press("gamepad.A"));
    engine.handle(release("gamepad.A"));
    expect(sink.take()).toEqual(["press xbox RT"]);
    engine.handle(press("gamepad.A"));
    engine.handle(release("gamepad.A"));
    expect(sink.take()).toEqual(["release xbox RT"]);
  });

  it("keeps a shared control down until both triggers let go", () => {
    const { sink, engine } = setup(layout(
      { trigger: "dial.north", output: "xbox", control: "A" },
      { trigger: "gamepad.A", output: "xbox", control: "A" },
    ));
    engine.handle(press("dial.north"));
    engine.handle(press("gamepad.A"));
    engine.handle(release("dial.north"));
    expect(sink.take()).toEqual(["press xbox A"]);
    engine.handle(release("gamepad.A"));
    expect(sink.take()).toEqual(["release xbox A"]);
  });

  it("ignores a repeated press (key auto-repeat) and a release without a press", () => {
    const { sink, engine } = setup(layout({ trigger: "keys.Space", output: "keyboard", control: "Space", behavior: "tap" }));
    engine.handle(press("keys.Space"));
    engine.handle(press("keys.Space"));
    engine.handle(release("keys.Space"));
    engine.handle(release("keys.Space"));
    expect(sink.take()).toEqual(["tap keyboard Space"]);
  });

  it("compares trigger, output and control ignoring letter case", () => {
    const { sink, engine } = setup(layout({ trigger: "Dial.North", output: "XBOX", control: "leftstick" }));
    engine.handle(press("dial.north"));
    engine.handle(move("DIAL.NORTH", 0.5, 0));
    expect(sink.take()).toEqual(["move XBOX leftstick 0.5 0"]);
  });

  it("scales stick moves, and sends a stick only when its value changes", () => {
    const { sink, engine } = setup(layout({ trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick", scale: 0.5 }));
    engine.handle(move("gamepad.LeftStick", 1, -0.5));
    engine.handle(move("gamepad.LeftStick", 1, -0.5));
    engine.handle(move("gamepad.LeftStick", 0, 0));
    expect(sink.take()).toEqual(["move xbox LeftStick 0.5 -0.25", "move xbox LeftStick 0 0"]);
  });

  it("adds two sources on one stick, clamped to the edge", () => {
    const { sink, engine } = setup(layout(
      { trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" },
      { trigger: "gamepad.RightStick", output: "xbox", control: "LeftStick" },
    ));
    engine.handle(move("gamepad.LeftStick", 0.8, 0));
    engine.handle(move("gamepad.RightStick", 0.8, 0.3));
    engine.handle(move("gamepad.LeftStick", 0, 0));
    expect(sink.take()).toEqual(["move xbox LeftStick 0.8 0", "move xbox LeftStick 1 0.3", "move xbox LeftStick 0.8 0.3"]);
  });

  it("sends every cursor step, scaled, but not a centred stick", () => {
    const { sink, engine } = setup(layout({ trigger: "gamepad.LeftStick", output: "mouse", control: "Cursor", scale: 10 }));
    engine.handle(move("gamepad.LeftStick", 0.5, 0));
    engine.handle(move("gamepad.LeftStick", 0.5, 0));
    engine.handle(move("gamepad.LeftStick", 0, 0));
    expect(sink.take()).toEqual(["move mouse Cursor 5 0", "move mouse Cursor 5 0"]);
  });

  it("treats a NaN move as centred", () => {
    const { sink, engine } = setup(layout({ trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" }));
    engine.handle(move("gamepad.LeftStick", NaN, 0.5));
    expect(sink.take()).toEqual(["move xbox LeftStick 0 0.5"]);
  });

  it("ignores a press bound to a stick and a move bound to a button", () => {
    const { sink, engine } = setup(layout(
      { trigger: "dial.north", output: "xbox", control: "LeftStick" },
      { trigger: "gamepad.LeftStick", output: "xbox", control: "A" },
    ));
    engine.handle(press("dial.north"));
    engine.handle(move("gamepad.LeftStick", 1, 0));
    expect(sink.take()).toEqual([]);
  });

  it("releases everything on stop, and ignores signals while stopped", () => {
    const { sink, engine } = setup(layout(
      { trigger: "dial.north", output: "keyboard", control: "W" },
      { trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" },
    ));
    engine.handle(press("dial.north"));
    engine.handle(move("gamepad.LeftStick", 1, 0));
    sink.take();
    engine.stop();
    expect(sink.take()).toEqual(["release keyboard W", "move xbox LeftStick 0 0", "releaseAll"]);
    engine.handle(press("dial.north"));
    engine.stop();
    expect(sink.take()).toEqual([]);
  });

  it("starts fresh: nothing from before a stop carries into the next start", () => {
    const { sink, engine } = setup(layout({ trigger: "dial.north", output: "keyboard", control: "W" }));
    engine.handle(press("dial.north"));
    engine.stop();
    engine.start();
    sink.take();
    engine.handle(release("dial.north"));
    expect(sink.take()).toEqual([]);
  });

  describe("switching layouts", () => {
    it("keeps a control both layouts hold down without a break", () => {
      const { sink, engine } = setup(layout({ trigger: "dial.north", output: "xbox", control: "A" }));
      engine.handle(press("dial.north"));
      sink.take();
      engine.setLayout(layout({ trigger: "dial.north", output: "xbox", control: "A" }));
      expect(sink.take()).toEqual([]);
      engine.handle(release("dial.north"));
      expect(sink.take()).toEqual(["release xbox A"]);
    });

    it("moves a hold to the new layout's control", () => {
      const { sink, engine } = setup(layout({ trigger: "dial.north", output: "keyboard", control: "W" }));
      engine.handle(press("dial.north"));
      sink.take();
      engine.setLayout(layout({ trigger: "dial.north", output: "xbox", control: "LeftStick.Up" }));
      expect(sink.take()).toEqual(["release keyboard W", "press xbox LeftStick.Up"]);
    });

    it("doesn't repeat taps or keep toggles", () => {
      const { sink, engine } = setup(layout({ trigger: "gamepad.A", output: "xbox", control: "RT", behavior: "toggle" }));
      engine.handle(press("gamepad.A"));
      sink.take();
      engine.setLayout(layout({ trigger: "gamepad.A", output: "xbox", control: "A", behavior: "tap" }));
      expect(sink.take()).toEqual(["release xbox RT"]);
    });

    it("carries a pushed stick into the new layout, and centres one no longer bound", () => {
      const { sink, engine } = setup(layout({ trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" }));
      engine.handle(move("gamepad.LeftStick", 0.5, 0));
      sink.take();
      engine.setLayout(layout({ trigger: "gamepad.LeftStick", output: "xbox", control: "RightStick" }));
      expect(sink.take()).toEqual(["move xbox LeftStick 0 0", "move xbox RightStick 0.5 0"]);
    });

    it("doesn't resend a stick that stays the same", () => {
      const { sink, engine } = setup(layout({ trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" }));
      engine.handle(move("gamepad.LeftStick", 0.5, 0));
      sink.take();
      engine.setLayout(layout({ trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" }));
      expect(sink.take()).toEqual([]);
    });
  });

  it("releases a module's triggers when it stops", () => {
    const { sink, engine } = setup(layout(
      { trigger: "gamepad.A", output: "xbox", control: "A" },
      { trigger: "gamepad.LeftStick", output: "xbox", control: "LeftStick" },
      { trigger: "dial.north", output: "xbox", control: "B" },
    ));
    engine.handle(press("gamepad.A"));
    engine.handle(move("gamepad.LeftStick", 1, 0));
    engine.handle(press("dial.north"));
    sink.take();
    engine.releaseModule("gamepad");
    expect(sink.take()).toEqual(["release xbox A", "move xbox LeftStick 0 0"]);
  });

  it("runs processors in order, and a dropped signal does nothing", () => {
    const { sink, engine } = setup(layout({ trigger: "dial.north", output: "keyboard", control: "W" }));
    engine.setProcessors([
      { process: (s) => (s.trigger === "dial.east" ? { ...s, trigger: "dial.north" } : s) },
      { process: (s) => (s.kind === "release" ? null : s) },
    ]);
    engine.handle(press("dial.east"));
    engine.handle(release("dial.east"));
    expect(sink.take()).toEqual(["press keyboard W"]);
  });

  it("reports an output failure and keeps working", () => {
    const { sink, engine, messages } = setup(layout(
      { trigger: "dial.north", output: "xbox", control: "A" },
      { trigger: "dial.north", output: "keyboard", control: "W" },
    ));
    sink.failOn = "press xbox";
    engine.handle(press("dial.north"));
    expect(sink.take()).toEqual(["press keyboard W"]);
    expect(messages[0]).toContain("device gone");
  });
});
