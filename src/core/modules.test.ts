import { describe, expect, it } from "vitest";
import { ModuleRegistry, settingsWithDefaults, type ModuleContext, type OverjoyedModule } from "./modules";
import type { Signal } from "./signal";

function fakeModule(id: string, opts: { failStart?: boolean; enabledByDefault?: boolean } = {}) {
  const m = {
    id,
    name: id.toUpperCase(),
    description: "",
    enabledByDefault: opts.enabledByDefault ?? true,
    settingsSchema: [{ key: "speed", label: "Speed", type: "number" as const, default: 5, min: 1, max: 10 }],
    context: null as ModuleContext | null,
    starts: 0,
    stops: 0,
    triggers: () => [{ id: `${id}.go`, kind: "press" as const }],
    start(c: ModuleContext) {
      this.starts++;
      if (opts.failStart) throw new Error("no device");
      this.context = c;
    },
    stop() {
      this.stops++;
    },
  };
  return m satisfies OverjoyedModule;
}

function setup() {
  const log: string[] = [];
  const registry = new ModuleRegistry({
    signal: (s: Signal) => log.push(`signal ${s.trigger}`),
    released: (id) => log.push(`released ${id}`),
    report: (m) => log.push(`report ${m}`),
    changed: () => {},
  });
  return { registry, log };
}

describe("ModuleRegistry", () => {
  it("starts enabled modules and passes their signals on until stopped", () => {
    const { registry, log } = setup();
    const a = fakeModule("a");
    const b = fakeModule("b", { enabledByDefault: false });
    registry.register(a);
    registry.register(b);
    registry.startAll();
    expect([a.starts, b.starts]).toEqual([1, 0]);
    const ctx = a.context!;
    ctx.emit({ trigger: "a.go", kind: "press" });
    registry.stopAll();
    ctx.emit({ trigger: "a.go", kind: "release" });
    expect(log).toEqual(["signal a.go", "released a"]);
  });

  it("contains a module that fails to start: reports it, releases it, keeps the others", () => {
    const { registry, log } = setup();
    registry.register(fakeModule("bad", { failStart: true }));
    const good = fakeModule("good");
    registry.register(good);
    registry.startAll();
    expect(log).toEqual(["released bad", "report BAD stopped: no device"]);
    expect(registry.list().map((e) => e.status)).toEqual(["failed", "running"]);
    good.context!.emit({ trigger: "good.go", kind: "press" });
    expect(log).toContain("signal good.go");
  });

  it("turns modules on and off while running", () => {
    const { registry } = setup();
    const a = fakeModule("a");
    registry.register(a);
    registry.startAll();
    registry.setEnabled("A", false);
    expect(a.stops).toBe(1);
    registry.setEnabled("a", true);
    expect(a.starts).toBe(2);
  });

  it("restarts a module whose settings change, and saves and loads its state", () => {
    const { registry } = setup();
    const a = fakeModule("a");
    registry.register(a);
    registry.startAll();
    registry.setSetting("a", "speed", 8);
    expect(a.starts).toBe(2);
    expect(a.context!.settings).toEqual({ speed: 8 });
    const saved = registry.save();
    registry.setSetting("a", "speed", 99); // out of range: back to the default
    expect(registry.save().a!.settings).toEqual({ speed: 5 });
    registry.load(saved);
    expect(registry.save()).toEqual(saved);
  });

  it("lists the triggers of enabled modules", () => {
    const { registry } = setup();
    registry.register(fakeModule("a"));
    registry.register(fakeModule("b", { enabledByDefault: false }));
    expect(registry.triggers().map((t) => t.id)).toEqual(["a.go"]);
    expect(registry.triggers(false).map((t) => t.id)).toEqual(["a.go", "b.go"]);
  });

  it("fills settings with defaults", () => {
    expect(settingsWithDefaults([{ key: "on", label: "On", type: "boolean", default: true }], { on: "yes" })).toEqual({ on: true });
  });
});
