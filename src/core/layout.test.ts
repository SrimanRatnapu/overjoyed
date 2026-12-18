import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { idFromFile, mergeLayouts, newLayoutId } from "./layoutStore";
import { parseLayout, serializeLayout } from "./layout";
import { layoutForProcess, normalizeProcess } from "./autoSwitch";

const layoutsDir = join(__dirname, "../../layouts");
const samples = Object.fromEntries(readdirSync(layoutsDir).map((f) => [f, readFileSync(join(layoutsDir, f), "utf8")]));

describe("parseLayout", () => {
  it("reads the sample layouts, comments and the C# version's behaviour names included", () => {
    for (const [file, text] of Object.entries(samples)) {
      const result = parseLayout(text);
      expect(result.ok, file).toBe(true);
    }
    const r = parseLayout(samples["keyboard-test.json"]!);
    expect(r.ok && r.layout.bindings[0]).toEqual({ trigger: "dial.north", output: "keyboard", control: "W", behavior: "tap" });
  });

  it("rejects a misspelled property, naming it", () => {
    const r = parseLayout('{ "name": "x", "bindings": [ { "trigger": "a.b", "output": "o", "contrl": "c" } ] }');
    expect(r).toEqual({ ok: false, error: "Binding 1: unknown property 'contrl'." });
  });

  it("names the line of a syntax error", () => {
    const r = parseLayout('{\n "name": "x",\n "bindings": [ }');
    expect(r.ok).toBe(false);
    expect(!r.ok && r.error).toMatch(/^Line 3/);
  });

  it("rejects a bad behaviour or scale", () => {
    expect(parseLayout('{ "name": "x", "bindings": [ { "trigger": "a", "output": "o", "control": "c", "behavior": "Hit" } ] }').ok).toBe(false);
    expect(parseLayout('{ "name": "x", "bindings": [ { "trigger": "a", "output": "o", "control": "c", "scale": 5000 } ] }').ok).toBe(false);
  });

  it("round-trips through serializeLayout, leaving defaults out", () => {
    const r = parseLayout(samples["shotgun-king.json"]!);
    if (!r.ok) throw new Error(r.error);
    const text = serializeLayout(r.layout);
    expect(text).not.toContain('"hold"');
    expect(parseLayout(text)).toEqual(r);
  });
});

describe("mergeLayouts", () => {
  const user = { "keyboard-test": { name: "My Notepad", games: ["notepad"], bindings: [] }, mine: { name: "Alpha", bindings: [] } };

  it("lists the player's own first, and their copy replaces the sample", () => {
    const { layouts, problems } = mergeLayouts(samples, user);
    expect(problems).toEqual([]);
    expect(layouts.map((l) => [l.id, l.isUser, l.hasSample])).toEqual([
      ["mine", true, false],
      ["keyboard-test", true, true],
      ["shotgun-king", false, true],
    ]);
  });

  it("reports a broken sample and still loads the rest", () => {
    const { layouts, problems } = mergeLayouts({ ...samples, "bad.json": "{" }, {});
    expect(layouts).toHaveLength(2);
    expect(problems[0]).toMatch(/^Sample layout bad.json/);
  });

  it("makes ids from file names and new names", () => {
    expect(idFromFile("../../layouts/Shotgun-King.json")).toBe("shotgun-king");
    expect(newLayoutId("My Game!", [])).toBe("my-game");
    expect(newLayoutId("My Game", ["my-game", "MY-GAME-2"])).toBe("my-game-3");
    expect(newLayoutId("???", [])).toBe("layout");
  });
});

describe("auto-switch", () => {
  const { layouts } = mergeLayouts(samples, {});

  it("finds the layout for a process, ignoring case and .exe", () => {
    expect(normalizeProcess(" Notepad.EXE ")).toBe("notepad");
    expect(layoutForProcess("NOTEPAD.exe", layouts)?.id).toBe("keyboard-test");
    expect(layoutForProcess("ShotgunKing", layouts)?.id).toBe("shotgun-king");
  });

  it("returns null for an unknown process, an empty name, or the hub itself", () => {
    expect(layoutForProcess("explorer", layouts)).toBeNull();
    expect(layoutForProcess("", layouts)).toBeNull();
    expect(layoutForProcess("notepad", layouts, ["Notepad.exe"])).toBeNull();
  });
});
