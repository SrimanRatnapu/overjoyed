import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import { MockBridge } from "../bridge/mock";
import { Hub } from "./hub";

const dir = join(__dirname, "../../layouts");
const samples = Object.fromEntries(readdirSync(dir).map((f) => [f, readFileSync(join(dir, f), "utf8")]));
const flush = () => new Promise((r) => setTimeout(r, 0));
let hubs: Hub[] = [];

async function setup(mock = new MockBridge()) {
  const hub = new Hub(mock, samples);
  hubs.push(hub);
  await hub.init();
  return { hub, mock };
}

afterEach(() => {
  for (const h of hubs) h.stop();
  hubs = [];
});

describe("Hub", () => {
  it("loads the samples and picks the first layout", async () => {
    const { hub } = await setup();
    expect(hub.getState().layouts.map((l) => l.id)).toEqual(["keyboard-test", "shotgun-king"]);
    expect(hub.getState().layoutId).toBe("keyboard-test");
  });

  it("drives the mock's outputs from the dial, and releases everything on stop", async () => {
    const { hub, mock } = await setup();
    hub.selectLayout("shotgun-king");
    hub.start();
    hub.dial.logic!.select(0);
    await flush();
    expect([...mock.getState().pressed]).toEqual(["xbox.LeftStick.Up"]);
    hub.stop();
    await flush();
    expect(mock.getState().pressed.size).toBe(0);
  });

  it("switches layout when a listed game comes to the front, and not when it's off", async () => {
    const { hub, mock } = await setup();
    mock.emit("foreground.changed", { process: "ShotgunKing.exe" });
    expect(hub.getState().layoutId).toBe("shotgun-king");
    expect(hub.getState().status.text).toContain("switched to Shotgun King");
    hub.updateSettings({ autoSwitch: false });
    mock.emit("foreground.changed", { process: "notepad" });
    expect(hub.getState().layoutId).toBe("shotgun-king");
  });

  it("saves the player's layouts and settings in the profile, and reads them back", async () => {
    const mock = new MockBridge();
    const { hub } = await setup(mock);
    const id = hub.saveLayout(null, { name: "My Game", games: [], bindings: [] });
    hub.updateSettings({ dwellMs: 500, theme: "light" });
    await flush();
    const again = (await setup(mock)).hub;
    expect(again.getState().layouts.map((l) => l.id)).toContain(id);
    expect(again.getState().profile.settings.dwellMs).toBe(500);
  });

  it("brings a sample back when the player's copy is deleted", async () => {
    const { hub } = await setup();
    hub.saveLayout("shotgun-king", { name: "My Shotgun King", games: [], bindings: [] });
    expect(hub.getState().layouts.find((l) => l.id === "shotgun-king")?.isUser).toBe(true);
    hub.deleteLayout("shotgun-king");
    expect(hub.getState().layouts.find((l) => l.id === "shotgun-king")?.layout.name).toBe("Shotgun King");
  });

  it("creates, switches, exports and imports profiles; a bad import changes nothing", async () => {
    const { hub } = await setup();
    await hub.createProfile("Sam");
    expect(hub.getState().profile.name).toBe("Sam");
    hub.updateSettings({ textSize: 150 });
    const exported = hub.exportText();
    expect(await hub.importProfile("{ not json")).toBe(false);
    expect(hub.getState().profiles).toHaveLength(2);
    expect(await hub.importProfile(exported)).toBe(true);
    expect(hub.getState().profile.name).toBe("Sam (imported)");
    expect(hub.getState().profile.settings.textSize).toBe(150);
    await hub.deleteProfile();
    expect(hub.getState().profiles).toHaveLength(2);
  });
});
