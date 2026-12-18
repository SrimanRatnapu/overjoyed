import { layoutForProcess } from "../core/autoSwitch";
import { BUILTIN_OUTPUTS } from "../core/builtins";
import { Engine } from "../core/engine";
import type { Binding, KnownOutput, Layout } from "../core/layout";
import { mergeLayouts, newLayoutId, type StoredLayout } from "../core/layoutStore";
import { ModuleRegistry, type ModuleStatus, type OverjoyedModule } from "../core/modules";
import { newProfile, profileFromJson, sanitizeSettings, type Profile, type Settings } from "../core/profile";
import { MockBridge } from "../bridge/mock";
import type { Bridge, BridgeOutput } from "../bridge/messages";
import { bridgeSink } from "../bridge/sink";
import { NativeInputsModule } from "../modules/native";
import { DialModule } from "../modules/dial";
import { GamepadModule } from "../modules/gamepad";
import { KeysModule } from "../modules/keys";

const APP_VERSION = "0.1.0";
const HEARTBEAT_MS = 500;
/** Process names of the hub itself: never auto-switch away when it comes to the front. */
const HUB_PROCESSES = ["Overjoyed", "OverjoyedHub", "msedgewebview2"];

export interface HubState {
  ready: boolean;
  running: boolean;
  bridgeKind: "mock" | "webview";
  profile: Profile;
  profiles: { id: string; name: string }[];
  layouts: StoredLayout[];
  layoutProblems: string[];
  layoutId: string | null;
  outputs: KnownOutput[];
  modules: { id: string; name: string; description: string; enabled: boolean; status: ModuleStatus; error?: string; settings: Record<string, unknown>; module: OverjoyedModule }[];
  /** The latest status message, with a counter so the same message twice is still announced. */
  status: { text: string; n: number };
  foreground: string | null;
}

/**
 * Everything the screens use: the bridge, the engine, the modules, profiles and layouts. The screens read the
 * state with useHub() and call the methods; nothing else talks to the engine or the bridge.
 */
export class Hub {
  readonly bridge: Bridge;
  readonly mock: MockBridge | null;
  readonly dial = new DialModule();
  private readonly engine: Engine;
  private readonly registry: ModuleRegistry;
  private readonly native: NativeInputsModule;
  private readonly listeners = new Set<() => void>();
  private heartbeat: ReturnType<typeof setInterval> | null = null;
  private statusCount = 0;
  private state: HubState;

  constructor(
    bridge: Bridge,
    private readonly samples: Record<string, string>,
  ) {
    this.bridge = bridge;
    this.mock = bridge instanceof MockBridge ? bridge : null;
    this.engine = new Engine({ sink: bridgeSink(bridge, (m) => this.say(m)), outputs: BUILTIN_OUTPUTS, report: (m) => this.say(m) });
    this.registry = new ModuleRegistry({
      signal: (s) => this.engine.handle(s),
      released: (id) => this.engine.releaseModule(id),
      report: (m) => this.say(m),
      changed: () => this.refresh(),
    });
    this.native = new NativeInputsModule(bridge);
    for (const m of [this.dial, new GamepadModule(), new KeysModule(), this.native]) this.registry.register(m);

    const profile = newProfile("default", "Player 1");
    this.state = {
      ready: false,
      running: false,
      bridgeKind: bridge.kind,
      profile,
      profiles: [{ id: profile.id, name: profile.name }],
      layouts: [],
      layoutProblems: [],
      layoutId: null,
      outputs: BUILTIN_OUTPUTS,
      modules: [],
      status: { text: "", n: 0 },
      foreground: null,
    };

    bridge.on("foreground.changed", (d) => this.onForeground(d.process));
    bridge.on("outputs.changed", (d) => this.setOutputs(d.outputs));
    bridge.on("output.error", (d) => this.say(`${d.output}${d.control ? ` ${d.control}` : ""}: ${d.message}`));
    if (typeof window !== "undefined") window.addEventListener("pagehide", () => this.stop());
  }

  // ---- reading state (for useSyncExternalStore) ----

  getState = (): HubState => this.state;

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  // ---- start-up ----

  async init(): Promise<void> {
    try {
      const hello = await this.bridge.request("hello", { apiVersion: 0, appVersion: APP_VERSION });
      this.setOutputs(hello.outputs);
      this.native.setInputs(hello.inputs);
    } catch (e) {
      this.say(`Couldn't reach the Overjoyed app: ${text(e)}`);
    }
    const index = await this.load<{ id: string; name: string }[]>("profiles");
    const activeId = await this.load<string>("activeProfile");
    const profiles = Array.isArray(index) && index.length > 0 ? index : [{ id: "default", name: "Player 1" }];
    const id = profiles.find((p) => p.id === activeId)?.id ?? profiles[0]!.id;
    const profile = (await this.readProfile(id)) ?? newProfile(id, profiles.find((p) => p.id === id)?.name ?? "Player 1");
    this.state = { ...this.state, profiles };
    this.useProfile(profile);
    this.state = { ...this.state, ready: true };
    this.refresh();
  }

  // ---- start and stop ----

  start(): void {
    if (this.state.running) return;
    const layout = this.currentLayout();
    if (!layout) {
      this.say("Pick a layout first.");
      return;
    }
    this.engine.start(layout.layout);
    this.registry.startAll();
    this.heartbeat = setInterval(() => void this.bridge.request("heartbeat", {}).catch(() => {}), HEARTBEAT_MS);
    void this.bridge.request("heartbeat", {}).catch(() => {});
    this.state = { ...this.state, running: true };
    this.say(`Started: ${layout.layout.name}.`);
  }

  stop(): void {
    if (!this.state.running) return;
    this.registry.stopAll();
    this.engine.stop();
    if (this.heartbeat) clearInterval(this.heartbeat);
    this.heartbeat = null;
    this.state = { ...this.state, running: false };
    this.say("Stopped. Everything is released.");
  }

  toggleRunning(): void {
    if (this.state.running) this.stop();
    else this.start();
  }

  // ---- layouts ----

  selectLayout(id: string, why?: string): void {
    const stored = this.state.layouts.find((l) => l.id === id);
    if (!stored) return;
    this.state = { ...this.state, layoutId: id };
    this.updateSettings({ layoutId: id }, false);
    if (this.state.running) this.engine.setLayout(stored.layout);
    this.say(why ?? `Layout: ${stored.layout.name}.`);
  }

  /** Save a layout as the player's own. Pass the id to replace (a sample's id makes the player's copy), or null for a new one. */
  saveLayout(id: string | null, layout: Layout): string {
    const newId = id ?? newLayoutId(layout.name, this.state.layouts.map((l) => l.id));
    const profile = { ...this.state.profile, layouts: { ...this.state.profile.layouts, [newId]: layout } };
    this.setProfile(profile);
    if (this.state.layoutId === newId && this.state.running) this.engine.setLayout(layout);
    this.say(`Saved ${layout.name}.`);
    return newId;
  }

  /** Delete the player's own layout. A changed sample goes back to the sample. */
  deleteLayout(id: string): void {
    const own = this.state.profile.layouts[id];
    if (!own) return;
    const layouts = { ...this.state.profile.layouts };
    delete layouts[id];
    this.setProfile({ ...this.state.profile, layouts });
    const stillThere = this.state.layouts.find((l) => l.id === id);
    if (this.state.layoutId === id && !stillThere) {
      const first = this.state.layouts[0];
      if (first) this.selectLayout(first.id);
    } else if (this.state.layoutId === id && stillThere && this.state.running) {
      this.engine.setLayout(stillThere.layout);
    }
    this.say(stillThere ? `Deleted your changes to ${own.name}; the sample is back.` : `Deleted ${own.name}.`);
  }

  /** "Try it": after a countdown (to click into the game), send one binding as a tap, or a short stick push. */
  tryBinding(binding: Binding, delayMs = 3000): () => void {
    const kind = this.state.outputs.find((o) => o.id.toLowerCase() === binding.output.toLowerCase())?.controls.find((c) => c.name.toLowerCase() === binding.control.toLowerCase())?.kind;
    this.say(`Trying ${binding.output} ${binding.control} in ${Math.round(delayMs / 1000)} seconds. Switch to the game now.`);
    const timer = setTimeout(() => {
      const report = (e: unknown) => this.say(text(e));
      if (kind === "stick") {
        void this.bridge.request("output.move", { output: binding.output, control: binding.control, x: 1, y: 0 }).catch(report);
        setTimeout(() => void this.bridge.request("output.move", { output: binding.output, control: binding.control, x: 0, y: 0 }).catch(report), 300);
      } else if (kind === "cursor") {
        void this.bridge.request("output.move", { output: binding.output, control: binding.control, x: 20, y: 0 }).catch(report);
      } else {
        void this.bridge.request("output.tap", { output: binding.output, control: binding.control }).catch(report);
      }
      this.say(`Sent ${binding.output} ${binding.control}.`);
    }, delayMs);
    return () => clearTimeout(timer);
  }

  // ---- settings ----

  updateSettings(change: Partial<Settings>, announce = true): void {
    const settings = sanitizeSettings({ ...this.state.profile.settings, ...change });
    this.setProfile({ ...this.state.profile, settings });
    this.dial.setTiming(settings.dwellMs, settings.graceMs);
    if (announce && change.autoSwitch !== undefined) this.say(change.autoSwitch ? "Layouts switch automatically." : "Automatic switching is off.");
  }

  // ---- modules ----

  setModuleEnabled(id: string, enabled: boolean): void {
    this.registry.setEnabled(id, enabled);
    this.saveModules();
    const m = this.registry.get(id);
    if (m) this.say(`${m.name} ${enabled ? "on" : "off"}.`);
  }

  setModuleSetting(id: string, key: string, value: unknown): void {
    this.registry.setSetting(id, key, value);
    this.saveModules();
  }

  triggers(onlyEnabled = false) {
    return this.registry.triggers(onlyEnabled);
  }

  // ---- profiles ----

  async switchProfile(id: string): Promise<void> {
    if (id === this.state.profile.id) return;
    const profile = await this.readProfile(id);
    if (!profile) {
      this.say("That profile couldn't be read.");
      return;
    }
    this.stop();
    this.useProfile(profile);
    await this.store("activeProfile", id);
    this.say(`Profile: ${profile.name}.`);
  }

  async createProfile(name: string): Promise<void> {
    const id = newLayoutId(name, this.state.profiles.map((p) => p.id));
    const profile = newProfile(id, name.trim() || "New player");
    await this.writeProfiles([...this.state.profiles, { id, name: profile.name }]);
    await this.store(`profile/${id}`, profile);
    await this.switchProfile(id);
  }

  async renameProfile(name: string): Promise<void> {
    const trimmed = name.trim().slice(0, 60);
    if (!trimmed) return;
    this.setProfile({ ...this.state.profile, name: trimmed });
    await this.writeProfiles(this.state.profiles.map((p) => (p.id === this.state.profile.id ? { ...p, name: trimmed } : p)));
    this.say(`Renamed to ${trimmed}.`);
  }

  async deleteProfile(): Promise<void> {
    if (this.state.profiles.length <= 1) {
      this.say("This is the only profile, so it can't be deleted.");
      return;
    }
    const gone = this.state.profile;
    const rest = this.state.profiles.filter((p) => p.id !== gone.id);
    await this.writeProfiles(rest);
    await this.bridge.request("storage.delete", { key: `profile/${gone.id}` }).catch(() => {});
    await this.switchProfile(rest[0]!.id);
    this.say(`Deleted ${gone.name}. Profile: ${this.state.profile.name}.`);
  }

  exportText(): string {
    return JSON.stringify(this.state.profile, null, 2) + "\n";
  }

  async exportProfile(): Promise<void> {
    const name = `${this.state.profile.name.replace(/[^\w -]+/g, "").trim() || "profile"}.overjoyed.json`;
    try {
      const r = await this.bridge.request("file.save", { suggestedName: name, content: this.exportText() });
      this.say(r.saved ? `Exported ${this.state.profile.name}.` : "Export cancelled.");
    } catch (e) {
      this.say(`Export failed: ${text(e)}`);
    }
  }

  /** Import a profile file's text as a new profile. Nothing changes if the file is bad. */
  async importProfile(content: string): Promise<boolean> {
    let data: unknown;
    try {
      data = JSON.parse(content);
    } catch {
      this.say("That file isn't an Overjoyed profile.");
      return false;
    }
    const result = profileFromJson(data);
    if (!result.ok) {
      this.say(`Couldn't import: ${result.error}`);
      return false;
    }
    const taken = this.state.profiles.map((p) => p.id);
    const id = newLayoutId(result.profile.name, taken);
    const name = this.state.profiles.some((p) => p.name === result.profile.name) ? `${result.profile.name} (imported)` : result.profile.name;
    const profile = { ...result.profile, id, name };
    await this.store(`profile/${id}`, profile);
    await this.writeProfiles([...this.state.profiles, { id, name }]);
    await this.switchProfile(id);
    this.say(`Imported ${name}.`);
    return true;
  }

  /** Ask the C# app for a file (inside the MAUI app). Returns null in a normal browser: use a file input there. */
  async openFileFromHost(): Promise<string | null> {
    if (this.bridge.kind === "mock") return null;
    const r = await this.bridge.request("file.open", { extensions: [".json"] });
    return r.content;
  }

  /** A status message for the player; the screens show and announce it. */
  say(message: string): void {
    this.state = { ...this.state, status: { text: message, n: ++this.statusCount } };
    this.notify();
  }

  // ---- internals ----

  private onForeground(process: string): void {
    this.state = { ...this.state, foreground: process };
    this.notify();
    if (!this.state.profile.settings.autoSwitch) return;
    const match = layoutForProcess(process, this.state.layouts, HUB_PROCESSES);
    if (match && match.id !== this.state.layoutId) this.selectLayout(match.id, `${process} is in front: switched to ${match.layout.name}.`);
  }

  private currentLayout(): StoredLayout | undefined {
    return this.state.layouts.find((l) => l.id === this.state.layoutId);
  }

  private setOutputs(outputs: BridgeOutput[]): void {
    const known = outputs.map((o) => ({ id: o.id, name: o.name, controls: o.controls }));
    this.engine.setOutputs(known);
    const missing = outputs.filter((o) => !o.available);
    this.state = { ...this.state, outputs: known };
    if (missing.length > 0) this.say(missing.map((o) => `${o.name} isn't available${o.reason ? `: ${o.reason}` : "."}`).join(" "));
    this.notify();
  }

  private useProfile(profile: Profile): void {
    this.registry.load(profile.modules);
    this.dial.setTiming(profile.settings.dwellMs, profile.settings.graceMs);
    this.state = { ...this.state, profile };
    this.rebuildLayouts();
    const layoutId = this.state.layouts.some((l) => l.id === profile.settings.layoutId) ? profile.settings.layoutId : (this.state.layouts[0]?.id ?? null);
    this.state = { ...this.state, layoutId };
    this.refresh();
  }

  private setProfile(profile: Profile): void {
    this.state = { ...this.state, profile };
    this.rebuildLayouts();
    this.refresh();
    void this.store(`profile/${profile.id}`, profile);
  }

  private rebuildLayouts(): void {
    const { layouts, problems } = mergeLayouts(this.samples, this.state.profile.layouts);
    this.state = { ...this.state, layouts, layoutProblems: problems };
  }

  private saveModules(): void {
    this.setProfile({ ...this.state.profile, modules: this.registry.save() });
  }

  private async readProfile(id: string): Promise<Profile | null> {
    const data = await this.load<unknown>(`profile/${id}`);
    if (data === null) return null;
    const result = profileFromJson(data);
    if (!result.ok) {
      this.say(`Profile ${id} couldn't be read: ${result.error}`);
      return null;
    }
    return { ...result.profile, id };
  }

  private async writeProfiles(profiles: { id: string; name: string }[]): Promise<void> {
    this.state = { ...this.state, profiles };
    this.notify();
    await this.store("profiles", profiles);
  }

  private async load<T>(key: string): Promise<T | null> {
    try {
      const r = await this.bridge.request("storage.get", { key });
      return r.value === null ? null : (JSON.parse(r.value) as T);
    } catch {
      return null;
    }
  }

  private async store(key: string, value: unknown): Promise<void> {
    try {
      await this.bridge.request("storage.set", { key, value: JSON.stringify(value) });
    } catch (e) {
      this.say(`Couldn't save: ${text(e)}`);
    }
  }

  private refresh(): void {
    this.state = {
      ...this.state,
      modules: this.registry.list().map((e) => ({
        id: e.module.id,
        name: e.module.name,
        description: e.module.description,
        enabled: e.enabled,
        status: e.status,
        error: e.error,
        settings: e.settings,
        module: e.module,
      })),
    };
    this.notify();
  }

  private notify(): void {
    for (const l of this.listeners) l();
  }
}

function text(e: unknown): string {
  return e instanceof Error ? e.message : String(e);
}
