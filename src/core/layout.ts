import { parse, printParseErrorCode, type ParseError } from "jsonc-parser";

/** How a press on a trigger is passed on to the output. */
export type Behavior = "hold" | "tap" | "toggle";
export const BEHAVIORS: readonly Behavior[] = ["hold", "tap", "toggle"];

/** One rule: "when this trigger fires, do this on that output". */
export interface Binding {
  /** Full trigger id, e.g. "dial.north". */
  trigger: string;
  /** Output id, e.g. "xbox". */
  output: string;
  /** Control on that output, e.g. "A" or "LeftStick". */
  control: string;
  /** Hold (default): down while the trigger is active. Tap: a short press. Toggle: press once to hold, again to let go. */
  behavior?: Behavior;
  /** Multiplier for moves (sensitivity). Ignored for presses. Default 1. */
  scale?: number;
}

/** A named set of bindings, usually one per game. */
export interface Layout {
  name: string;
  /** Process names (without .exe) that switch to this layout automatically. */
  games?: string[];
  bindings: Binding[];
}

/** The largest scale allowed either way: beyond any real use, and a huge one would throw the cursor to the edge. */
export const MAX_SCALE = 1000;

/** What the validator and the designer need to know about a trigger. */
export interface KnownTrigger {
  id: string;
  kind: "press" | "move";
}

export type ControlKind = "button" | "stick" | "cursor";

/** What the validator and the designer need to know about an output. */
export interface KnownOutput {
  id: string;
  name?: string;
  controls: { name: string; kind: ControlKind }[];
}

export function behaviorOf(binding: Binding): Behavior {
  return binding.behavior ?? "hold";
}

export function scaleOf(binding: Binding): number {
  return binding.scale ?? 1;
}

const LAYOUT_KEYS = new Set(["name", "games", "bindings"]);
const BINDING_KEYS = new Set(["trigger", "output", "control", "behavior", "scale"]);

export type ParseResult = { ok: true; layout: Layout } | { ok: false; error: string };

/**
 * Read a layout file: JSON with // comments allowed. A misspelled property is an error, so a typo never fails
 * silently. Behavior names ignore letter case ("Tap" from the C# version's files works).
 */
export function parseLayout(text: string): ParseResult {
  const errors: ParseError[] = [];
  const data: unknown = parse(text, errors, { allowTrailingComma: true, disallowComments: false });
  if (errors.length > 0) {
    const e = errors[0]!;
    const line = text.slice(0, e.offset).split("\n").length;
    return { ok: false, error: `Line ${line}: ${printParseErrorCode(e.error)}.` };
  }
  return layoutFromJson(data);
}

/** Check and copy a layout that's already been parsed (e.g. from an imported profile). */
export function layoutFromJson(data: unknown): ParseResult {
  if (!isObject(data)) return { ok: false, error: "A layout must be an object { name, games, bindings }." };
  for (const key of Object.keys(data)) {
    if (!LAYOUT_KEYS.has(key)) return { ok: false, error: `Unknown property '${key}'.` };
  }
  if (typeof data.name !== "string") return { ok: false, error: "'name' must be text." };
  const games = data.games ?? [];
  if (!Array.isArray(games) || games.some((g) => typeof g !== "string")) {
    return { ok: false, error: "'games' must be a list of process names." };
  }
  if (!Array.isArray(data.bindings)) return { ok: false, error: "'bindings' must be a list." };

  const bindings: Binding[] = [];
  for (const [i, b] of data.bindings.entries()) {
    const where = `Binding ${i + 1}`;
    if (!isObject(b)) return { ok: false, error: `${where} must be an object.` };
    for (const key of Object.keys(b)) {
      if (!BINDING_KEYS.has(key)) return { ok: false, error: `${where}: unknown property '${key}'.` };
    }
    for (const key of ["trigger", "output", "control"] as const) {
      if (typeof b[key] !== "string") return { ok: false, error: `${where}: '${key}' must be text.` };
    }
    const binding: Binding = { trigger: b.trigger as string, output: b.output as string, control: b.control as string };
    if (b.behavior !== undefined) {
      const behavior = typeof b.behavior === "string" ? (b.behavior.toLowerCase() as Behavior) : undefined;
      if (!behavior || !BEHAVIORS.includes(behavior)) {
        return { ok: false, error: `${where}: 'behavior' must be Hold, Tap or Toggle.` };
      }
      binding.behavior = behavior;
    }
    if (b.scale !== undefined) {
      if (typeof b.scale !== "number" || !Number.isFinite(b.scale) || Math.abs(b.scale) > MAX_SCALE) {
        return { ok: false, error: `${where}: 'scale' must be a number between -${MAX_SCALE} and ${MAX_SCALE}.` };
      }
      binding.scale = b.scale;
    }
    bindings.push(binding);
  }
  return { ok: true, layout: { name: data.name, games: [...(games as string[])], bindings } };
}

/** Write a layout as the JSON the files use (two-space indent, defaults left out). */
export function serializeLayout(layout: Layout): string {
  const clean: Layout = {
    name: layout.name,
    games: layout.games ?? [],
    bindings: layout.bindings.map((b) => {
      const out: Binding = { trigger: b.trigger, output: b.output, control: b.control };
      if (b.behavior && b.behavior !== "hold") out.behavior = b.behavior;
      if (b.scale !== undefined && b.scale !== 1) out.scale = b.scale;
      return out;
    }),
  };
  return JSON.stringify(clean, null, 2) + "\n";
}

export function cloneLayout(layout: Layout): Layout {
  return { name: layout.name, games: [...(layout.games ?? [])], bindings: layout.bindings.map((b) => ({ ...b })) };
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
