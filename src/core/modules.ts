// The module system: the "JavaScript API" every input module plugs into.
// Don't change these interfaces without telling the team: every module depends on them.

import type { KnownTrigger } from "./layout";
import type { Signal } from "./signal";

/** A setting a module offers. The Modules screen draws these as an accessible form. */
export type SettingField =
  | { key: string; label: string; type: "boolean"; default: boolean; help?: string }
  | { key: string; label: string; type: "number"; default: number; min: number; max: number; step?: number; unit?: string; help?: string }
  | { key: string; label: string; type: "choice"; default: string; choices: { value: string; label: string }[]; help?: string };

/** What the hub gives a module while it runs. */
export interface ModuleContext {
  /** Report what the player did. Ignored once the module is stopped. */
  emit(signal: Signal): void;
  /** The module's settings, with defaults filled in. */
  readonly settings: Readonly<Record<string, unknown>>;
  /** A status message the player sees (and a screen reader announces). */
  report(message: string): void;
}

export interface OverjoyedModule {
  /** Short id, also the prefix of its triggers: "dial" → "dial.north". */
  readonly id: string;
  /** Name shown to the player. */
  readonly name: string;
  /** One sentence on what it does, for the Modules screen. */
  readonly description: string;
  /** On for new profiles? */
  readonly enabledByDefault: boolean;
  readonly settingsSchema?: SettingField[];
  /** The triggers it can raise with these settings, for the designer and the validator. */
  triggers(settings: Readonly<Record<string, unknown>>): KnownTrigger[];
  /** Start reporting. May throw or reject if a device or permission is missing; the hub tells the player. */
  start(context: ModuleContext): void | Promise<void>;
  /** Stop. No signals after this returns. */
  stop(): void;
  /** Settings changed while running (optional: otherwise the hub restarts the module). */
  updateSettings?(settings: Readonly<Record<string, unknown>>): void;
}

export type ModuleStatus = "off" | "running" | "failed";

/** Settings with every field of the schema present and valid (bad values fall back to the default). */
export function settingsWithDefaults(schema: SettingField[] | undefined, saved: Record<string, unknown> = {}): Record<string, unknown> {
  const out: Record<string, unknown> = {};
  for (const f of schema ?? []) {
    const v = saved[f.key];
    if (f.type === "boolean") out[f.key] = typeof v === "boolean" ? v : f.default;
    else if (f.type === "number") out[f.key] = typeof v === "number" && Number.isFinite(v) && v >= f.min && v <= f.max ? v : f.default;
    else out[f.key] = typeof v === "string" && f.choices.some((c) => c.value === v) ? v : f.default;
  }
  return out;
}

interface Entry {
  module: OverjoyedModule;
  enabled: boolean;
  settings: Record<string, unknown>;
  status: ModuleStatus;
  error?: string;
  /** Bumped on every start/stop, so a late emit from an old run is ignored. */
  generation: number;
}

export interface RegistryHost {
  /** A signal from a running module. */
  signal(signal: Signal): void;
  /** A module stopped or failed: let go of whatever it was holding. */
  released(moduleId: string): void;
  report(message: string): void;
  /** Something about the modules changed (status, settings), e.g. to redraw. */
  changed(): void;
}

/**
 * Starts and stops modules, keeps each one's on/off switch and settings, and contains errors: a module that throws
 * is stopped, its held triggers are released, and the player is told. The other modules keep running.
 */
export class ModuleRegistry {
  private readonly entries = new Map<string, Entry>();
  private running = false;

  constructor(private readonly host: RegistryHost) {}

  register(module: OverjoyedModule): void {
    if (this.entries.has(module.id.toLowerCase())) throw new Error(`Two modules with the id '${module.id}'.`);
    this.entries.set(module.id.toLowerCase(), {
      module,
      enabled: module.enabledByDefault,
      settings: settingsWithDefaults(module.settingsSchema),
      status: "off",
      generation: 0,
    });
  }

  get(id: string): OverjoyedModule | undefined {
    return this.entries.get(id.toLowerCase())?.module;
  }

  list(): { module: OverjoyedModule; enabled: boolean; status: ModuleStatus; error?: string; settings: Record<string, unknown> }[] {
    return [...this.entries.values()].map((e) => ({ module: e.module, enabled: e.enabled, status: e.status, error: e.error, settings: e.settings }));
  }

  /** Apply a profile's saved module states (unknown modules ignored, missing ones get their defaults). */
  load(states: Record<string, { enabled: boolean; settings: Record<string, unknown> }>): void {
    for (const e of this.entries.values()) {
      const saved = Object.entries(states).find(([id]) => id.toLowerCase() === e.module.id.toLowerCase())?.[1];
      const enabled = saved ? saved.enabled : e.module.enabledByDefault;
      const settings = settingsWithDefaults(e.module.settingsSchema, saved?.settings);
      const wasOn = e.enabled;
      e.enabled = enabled;
      e.settings = settings;
      if (this.running) {
        if (wasOn && e.status === "running") this.stopEntry(e);
        if (enabled) this.startEntry(e);
      }
    }
    this.host.changed();
  }

  /** The states to save in the profile. */
  save(): Record<string, { enabled: boolean; settings: Record<string, unknown> }> {
    const out: Record<string, { enabled: boolean; settings: Record<string, unknown> }> = {};
    for (const e of this.entries.values()) out[e.module.id] = { enabled: e.enabled, settings: { ...e.settings } };
    return out;
  }

  /** All triggers of the enabled modules (or all modules, for the designer's full list). */
  triggers(onlyEnabled = true): KnownTrigger[] {
    return [...this.entries.values()].filter((e) => !onlyEnabled || e.enabled).flatMap((e) => e.module.triggers(e.settings));
  }

  startAll(): void {
    this.running = true;
    for (const e of this.entries.values()) if (e.enabled) this.startEntry(e);
    this.host.changed();
  }

  stopAll(): void {
    this.running = false;
    for (const e of this.entries.values()) if (e.status !== "off") this.stopEntry(e);
    this.host.changed();
  }

  setEnabled(id: string, enabled: boolean): void {
    const e = this.entries.get(id.toLowerCase());
    if (!e || e.enabled === enabled) return;
    e.enabled = enabled;
    if (this.running) {
      if (enabled) this.startEntry(e);
      else this.stopEntry(e);
    }
    this.host.changed();
  }

  setSetting(id: string, key: string, value: unknown): void {
    const e = this.entries.get(id.toLowerCase());
    if (!e) return;
    e.settings = settingsWithDefaults(e.module.settingsSchema, { ...e.settings, [key]: value });
    if (e.status === "running") {
      if (e.module.updateSettings) {
        try {
          e.module.updateSettings(e.settings);
        } catch (err) {
          this.fail(e, err);
        }
      } else {
        this.stopEntry(e);
        this.startEntry(e);
      }
    }
    this.host.changed();
  }

  private startEntry(e: Entry): void {
    const generation = ++e.generation;
    e.status = "running";
    e.error = undefined;
    const context: ModuleContext = {
      emit: (signal) => {
        if (e.generation === generation && e.status === "running") this.host.signal(signal);
      },
      settings: e.settings,
      report: (message) => this.host.report(`${e.module.name}: ${message}`),
    };
    try {
      const result = e.module.start(context);
      if (result instanceof Promise) {
        result.catch((err) => {
          if (e.generation === generation) this.fail(e, err);
        });
      }
    } catch (err) {
      this.fail(e, err);
    }
  }

  private stopEntry(e: Entry): void {
    e.generation++;
    const wasRunning = e.status === "running";
    e.status = "off";
    if (wasRunning) {
      try {
        e.module.stop();
      } catch (err) {
        this.host.report(`${e.module.name} didn't stop cleanly: ${errorText(err)}`);
      }
    }
    this.host.released(e.module.id);
  }

  private fail(e: Entry, err: unknown): void {
    e.generation++;
    try {
      e.module.stop();
    } catch {
      // It already failed; the player is told below.
    }
    e.status = "failed";
    e.error = errorText(err);
    this.host.released(e.module.id);
    this.host.report(`${e.module.name} stopped: ${e.error}`);
    this.host.changed();
  }
}

function errorText(err: unknown): string {
  return err instanceof Error ? err.message : String(err);
}
