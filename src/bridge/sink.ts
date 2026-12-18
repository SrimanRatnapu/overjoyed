import type { OutputSink } from "../core/engine";
import type { Bridge } from "./messages";

/** The engine's output, sent over the bridge. Failures are reported, never thrown at the engine. */
export function bridgeSink(bridge: Bridge, report: (message: string) => void): OutputSink {
  const send = (p: Promise<unknown>) => void p.catch((e: unknown) => report(e instanceof Error ? e.message : String(e)));
  return {
    press: (output, control) => send(bridge.request("output.press", { output, control })),
    release: (output, control) => send(bridge.request("output.release", { output, control })),
    tap: (output, control) => send(bridge.request("output.tap", { output, control })),
    move: (output, control, x, y) => send(bridge.request("output.move", { output, control, x, y })),
    releaseAll: () => send(bridge.request("output.releaseAll", {})),
  };
}
