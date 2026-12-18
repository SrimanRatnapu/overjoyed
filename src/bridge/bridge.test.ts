import { describe, expect, it, vi } from "vitest";
import { BridgeClient, type Transport } from "./client";
import { MockBridge } from "./mock";

function fakeTransport() {
  const sent: string[] = [];
  let handler: (m: string) => void = () => {};
  const transport: Transport = { send: (m) => sent.push(m), listen: (h) => ((handler = h), () => {}) };
  return { transport, sent, deliver: (m: unknown) => handler(JSON.stringify(m)) };
}

describe("BridgeClient", () => {
  it("matches replies to requests by id", async () => {
    const t = fakeTransport();
    const client = new BridgeClient(t.transport);
    const reply = client.request("storage.get", { key: "settings" });
    expect(JSON.parse(t.sent[0]!)).toEqual({ v: 1, id: 1, type: "storage.get", data: { key: "settings" } });
    t.deliver({ v: 1, id: 1, type: "reply", ok: true, data: { value: "x" } });
    await expect(reply).resolves.toEqual({ value: "x" });
  });

  it("rejects with the C# side's error", async () => {
    const t = fakeTransport();
    const client = new BridgeClient(t.transport);
    const reply = client.request("output.press", { output: "xbox", control: "AA" });
    t.deliver({ v: 1, id: 1, type: "reply", ok: false, error: { code: "unknown_control", message: "xbox has no control 'AA'." } });
    await expect(reply).rejects.toThrow("xbox has no control 'AA'.");
  });

  it("times out a request with no answer", async () => {
    vi.useFakeTimers();
    const client = new BridgeClient(fakeTransport().transport);
    const reply = client.request("heartbeat", {});
    vi.advanceTimersByTime(5001);
    await expect(reply).rejects.toThrow("didn't answer");
    vi.useRealTimers();
  });

  it("hands events to their handlers, and reports bad messages instead of throwing", () => {
    const t = fakeTransport();
    const problems: string[] = [];
    const client = new BridgeClient(t.transport, (p) => problems.push(p));
    const seen: string[] = [];
    client.on("foreground.changed", (d) => seen.push(d.process));
    t.deliver({ v: 1, type: "foreground.changed", data: { process: "ShotgunKing" } });
    expect(seen).toEqual(["ShotgunKing"]);
    client.on("output.error", () => {
      throw new Error("oops");
    });
    t.deliver({ v: 1, type: "output.error", data: { output: "xbox", message: "gone" } });
    expect(problems).toEqual(["Handling 'output.error' failed: oops"]);
  });
});

describe("MockBridge", () => {
  it("keeps what's held, and refuses unknown or unavailable controls", async () => {
    const m = new MockBridge();
    await m.request("output.press", { output: "XBOX", control: "a" });
    await m.request("output.move", { output: "xbox", control: "LeftStick", x: 0.5, y: 0 });
    expect([...m.getState().pressed]).toEqual(["xbox.A"]);
    expect(m.getState().sticks).toEqual({ "xbox.LeftStick": { x: 0.5, y: 0 } });
    await expect(m.request("output.press", { output: "xbox", control: "Z" })).rejects.toThrow("no control 'Z'");
    m.setOutputAvailable("xbox", false, "Install ViGEmBus.");
    await expect(m.request("output.press", { output: "xbox", control: "B" })).rejects.toThrow("Install ViGEmBus.");
    await m.request("output.releaseAll", {});
    expect(m.getState().pressed.size).toBe(0);
  });

  it("releases everything when the heartbeat stops", async () => {
    vi.useFakeTimers();
    const m = new MockBridge();
    await m.request("heartbeat", {});
    await m.request("output.press", { output: "keyboard", control: "W" });
    vi.advanceTimersByTime(2600);
    expect(m.getState().pressed.size).toBe(0);
    expect(m.getState().log.at(-1)?.text).toBe("Released everything: no heartbeat for 2 s.");
    m.dispose();
    vi.useRealTimers();
  });

  it("stores and lists keys", async () => {
    const m = new MockBridge();
    await m.request("storage.set", { key: "profile/a", value: "{}" });
    await m.request("storage.set", { key: "settings", value: "{}" });
    expect(await m.request("storage.list", { prefix: "profile/" })).toEqual({ keys: ["profile/a"] });
    expect(await m.request("storage.get", { key: "nope" })).toEqual({ value: null });
  });
});
