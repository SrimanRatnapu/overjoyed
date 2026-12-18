import { sameId } from "./signal";
import type { StoredLayout } from "./layoutStore";

/** A process name as compared everywhere: trimmed, without ".exe", ignoring case. */
export function normalizeProcess(name: string): string {
  const trimmed = name.trim();
  return (trimmed.toLowerCase().endsWith(".exe") ? trimmed.slice(0, -4) : trimmed).toLowerCase();
}

/**
 * The layout to switch to when `process` comes to the front, or null to stay on the current one.
 * Never reacts to the hub itself (`ignore`), so clicking the hub doesn't undo the switch. The first layout listing
 * the process wins, so a user's layout (listed first) beats a sample.
 */
export function layoutForProcess(process: string, layouts: StoredLayout[], ignore: string[] = []): StoredLayout | null {
  const name = normalizeProcess(process);
  if (!name || ignore.some((i) => normalizeProcess(i) === name)) return null;
  return layouts.find((l) => (l.layout.games ?? []).some((g) => sameId(normalizeProcess(g), name))) ?? null;
}
