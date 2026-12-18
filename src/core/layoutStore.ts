import { parseLayout, type Layout } from "./layout";

/** A layout plus where it came from. */
export interface StoredLayout {
  /** The file name without ".json" for samples, the storage id for the player's own. Unique, lower case. */
  id: string;
  layout: Layout;
  /** True for the player's own layout; false for a bundled sample nobody has changed. */
  isUser: boolean;
  /** True if a sample with this id exists (so deleting the player's copy brings the sample back). */
  hasSample: boolean;
}

/**
 * All layouts the player can pick: their own first (sorted by name), then samples they haven't changed.
 * Changing a sample saves the player's own copy with the same id, which then replaces the sample here.
 * A layout that can't be read is reported, and the others still load.
 */
export function mergeLayouts(
  samples: Record<string, string>,
  user: Record<string, Layout>,
): { layouts: StoredLayout[]; problems: string[] } {
  const problems: string[] = [];
  const sampleLayouts = new Map<string, Layout>();
  for (const [file, text] of Object.entries(samples)) {
    const id = idFromFile(file);
    const result = parseLayout(text);
    if (result.ok) sampleLayouts.set(id, result.layout);
    else problems.push(`Sample layout ${file}: ${result.error}`);
  }
  const userIds = new Set(Object.keys(user).map((id) => id.toLowerCase()));
  const byName = (a: StoredLayout, b: StoredLayout) => a.layout.name.localeCompare(b.layout.name);
  const own = Object.entries(user)
    .map(([id, layout]) => ({ id: id.toLowerCase(), layout, isUser: true, hasSample: sampleLayouts.has(id.toLowerCase()) }))
    .sort(byName);
  const rest = [...sampleLayouts.entries()]
    .filter(([id]) => !userIds.has(id))
    .map(([id, layout]) => ({ id, layout, isUser: false, hasSample: true }))
    .sort(byName);
  return { layouts: [...own, ...rest], problems };
}

/** "../../layouts/Shotgun-King.json" → "shotgun-king". */
export function idFromFile(file: string): string {
  const base = file.split(/[\\/]/).pop() ?? file;
  return base.replace(/\.jsonc?$/i, "").toLowerCase();
}

/** A new id for a layout name that isn't one of `taken`: "My Game!" → "my-game", then "my-game-2"... */
export function newLayoutId(name: string, taken: Iterable<string>): string {
  const used = new Set([...taken].map((t) => t.toLowerCase()));
  const base = name.toLowerCase().normalize("NFKD").replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "").slice(0, 40) || "layout";
  if (!used.has(base)) return base;
  for (let i = 2; ; i++) if (!used.has(`${base}-${i}`)) return `${base}-${i}`;
}
