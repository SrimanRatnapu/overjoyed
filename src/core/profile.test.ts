import { describe, expect, it } from "vitest";
import { DEFAULT_SETTINGS, newProfile, profileFromJson, sanitizeSettings } from "./profile";

describe("settings", () => {
  it("falls back to the default for each bad or missing value", () => {
    expect(sanitizeSettings(null)).toEqual(DEFAULT_SETTINGS);
    expect(sanitizeSettings({ theme: "pink", textSize: 500, dwellMs: 300, autoSwitch: "yes", dialSize: 300 })).toEqual({
      ...DEFAULT_SETTINGS,
      dwellMs: 300,
      dialSize: 300,
    });
  });
});

describe("profileFromJson", () => {
  it("round-trips a profile", () => {
    const p = newProfile("p1", "Sam");
    p.layouts["mine"] = { name: "Mine", games: [], bindings: [{ trigger: "dial.north", output: "xbox", control: "A" }] };
    p.modules["gamepad"] = { enabled: false, settings: { pad: "1" } };
    expect(profileFromJson(JSON.parse(JSON.stringify(p)))).toEqual({ ok: true, profile: p });
  });

  it("refuses something that isn't a profile, or has a broken layout", () => {
    expect(profileFromJson([]).ok).toBe(false);
    expect(profileFromJson({ version: 2, name: "x" }).ok).toBe(false);
    expect(profileFromJson({ version: 1, name: " " }).ok).toBe(false);
    const r = profileFromJson({ version: 1, name: "x", layouts: { a: { name: "A", bindings: [{ trigger: 1 }] } } });
    expect(!r.ok && r.error).toMatch(/^Layout 'a': Binding 1/);
  });
});
