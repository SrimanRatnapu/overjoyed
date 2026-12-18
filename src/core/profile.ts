import { layoutFromJson, type Layout } from "./layout";
import { MAX_DWELL_MS, MAX_GRACE_MS } from "./dial";

export type Theme = "dark" | "light" | "high-contrast";
export const THEMES: { id: Theme; name: string }[] = [
  { id: "dark", name: "Dark" },
  { id: "light", name: "Light" },
  { id: "high-contrast", name: "High contrast" },
];
export const DWELL_CHOICES = [0, 300, 500, 800, 1200];
export const TEXT_SIZE = { min: 100, max: 200, step: 10 };
export const DIAL_SIZE = { min: 160, max: 480, step: 20 };

/** The player's preferences. Every field always has a valid value (see sanitizeSettings). */
export interface Settings {
  theme: Theme;
  /** Percent of the normal text size. */
  textSize: number;
  dwellMs: number;
  /** Grace time for twitches; the hub uses 150 ms whenever dwell is on, unless set. */
  graceMs: number;
  dialSize: number;
  autoSwitch: boolean;
  /** The layout picked last. */
  layoutId: string | null;
}

export const DEFAULT_SETTINGS: Settings = {
  theme: "dark",
  textSize: 100,
  dwellMs: 0,
  graceMs: 150,
  dialSize: 280,
  autoSwitch: true,
  layoutId: null,
};

export interface ModuleState {
  enabled: boolean;
  settings: Record<string, unknown>;
}

/** One player's setup: preferences, which modules are on, and their own layouts. */
export interface Profile {
  version: 1;
  id: string;
  name: string;
  settings: Settings;
  modules: Record<string, ModuleState>;
  /** The player's own layouts by id (samples aren't copied in until changed). */
  layouts: Record<string, Layout>;
}

export function newProfile(id: string, name: string): Profile {
  return { version: 1, id, name, settings: { ...DEFAULT_SETTINGS }, modules: {}, layouts: {} };
}

/**
 * Settings from anything (an old file, a hand edit, an import): bad or missing values fall back to the default, so a
 * broken settings file never stops the hub from opening.
 */
export function sanitizeSettings(data: unknown): Settings {
  const d = isObject(data) ? data : {};
  const s = { ...DEFAULT_SETTINGS };
  if (THEMES.some((t) => t.id === d.theme)) s.theme = d.theme as Theme;
  s.textSize = numberIn(d.textSize, TEXT_SIZE.min, TEXT_SIZE.max, s.textSize);
  s.dwellMs = numberIn(d.dwellMs, 0, MAX_DWELL_MS, s.dwellMs);
  s.graceMs = numberIn(d.graceMs, 0, MAX_GRACE_MS, s.graceMs);
  s.dialSize = numberIn(d.dialSize, DIAL_SIZE.min, DIAL_SIZE.max, s.dialSize);
  if (typeof d.autoSwitch === "boolean") s.autoSwitch = d.autoSwitch;
  if (typeof d.layoutId === "string" || d.layoutId === null) s.layoutId = d.layoutId as string | null;
  return s;
}

export type ProfileResult = { ok: true; profile: Profile } | { ok: false; error: string };

/**
 * Read a profile (from storage or an imported file). Settings are forgiving (sanitizeSettings); layouts are strict,
 * and a broken one stops the import with a message, so a bad file never replaces anything.
 */
export function profileFromJson(data: unknown): ProfileResult {
  if (!isObject(data)) return { ok: false, error: "This isn't an Overjoyed profile." };
  if (data.version !== 1) return { ok: false, error: "This profile is from a newer or unknown version of Overjoyed." };
  if (typeof data.name !== "string" || !data.name.trim()) return { ok: false, error: "The profile has no name." };
  const layouts: Record<string, Layout> = {};
  if (data.layouts !== undefined) {
    if (!isObject(data.layouts)) return { ok: false, error: "The profile's layouts are damaged." };
    for (const [id, raw] of Object.entries(data.layouts)) {
      const result = layoutFromJson(raw);
      if (!result.ok) return { ok: false, error: `Layout '${id}': ${result.error}` };
      layouts[id.toLowerCase()] = result.layout;
    }
  }
  const modules: Record<string, ModuleState> = {};
  if (isObject(data.modules)) {
    for (const [id, raw] of Object.entries(data.modules)) {
      if (!isObject(raw)) continue;
      modules[id] = { enabled: raw.enabled !== false, settings: isObject(raw.settings) ? { ...raw.settings } : {} };
    }
  }
  return {
    ok: true,
    profile: {
      version: 1,
      id: typeof data.id === "string" && data.id ? data.id : "imported",
      name: data.name.trim().slice(0, 60),
      settings: sanitizeSettings(data.settings),
      modules,
      layouts,
    },
  };
}

function numberIn(value: unknown, min: number, max: number, fallback: number): number {
  return typeof value === "number" && Number.isFinite(value) && value >= min && value <= max ? value : fallback;
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
