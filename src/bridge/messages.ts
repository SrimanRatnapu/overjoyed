// The messages between the web hub and the C# MAUI helper app: docs/BRIDGE_API.md, as types.
// A draft until Anthony agrees. Change both together.

export const API_VERSION = 0;

export type ControlKind = "button" | "stick" | "cursor";

export interface BridgeOutput {
  id: string;
  name: string;
  available: boolean;
  reason?: string;
  controls: { name: string; kind: ControlKind }[];
}

export interface BridgeInput {
  id: string;
  name: string;
  triggers: { name: string; kind: "press" | "move" }[];
}

type Empty = Record<string, never>;

/** JS → C#: [request data, reply data]. */
export interface Requests {
  hello: [{ apiVersion: number; appVersion: string }, { apiVersion: number; appVersion: string; outputs: BridgeOutput[]; inputs: BridgeInput[] }];
  "outputs.list": [Empty, { outputs: BridgeOutput[] }];
  "output.press": [{ output: string; control: string }, Empty];
  "output.release": [{ output: string; control: string }, Empty];
  "output.tap": [{ output: string; control: string; holdMs?: number; gapMs?: number }, Empty];
  "output.move": [{ output: string; control: string; x: number; y: number }, Empty];
  "output.releaseAll": [{ output?: string }, Empty];
  heartbeat: [Empty, Empty];
  "storage.get": [{ key: string }, { value: string | null }];
  "storage.set": [{ key: string; value: string }, Empty];
  "storage.delete": [{ key: string }, Empty];
  "storage.list": [{ prefix: string }, { keys: string[] }];
  "file.save": [{ suggestedName: string; content: string }, { saved: boolean }];
  "file.open": [{ extensions: string[] }, { content: string | null }];
}

/** C# → JS events. */
export interface Events {
  "foreground.changed": { process: string; title?: string };
  "outputs.changed": { outputs: BridgeOutput[] };
  "input.signal": { trigger: string; kind: "press" | "release" | "move"; x?: number; y?: number };
  "inputs.changed": { inputs: BridgeInput[] };
  "output.error": { output: string; control?: string; message: string };
}

export type RequestType = keyof Requests;
export type EventType = keyof Events;

export interface Bridge {
  /** "mock" in a normal browser, "webview" inside the MAUI app. */
  readonly kind: "mock" | "webview";
  request<K extends RequestType>(type: K, data: Requests[K][0]): Promise<Requests[K][1]>;
  on<K extends EventType>(type: K, handler: (data: Events[K]) => void): () => void;
}

export class BridgeError extends Error {
  constructor(
    readonly code: string,
    message: string,
  ) {
    super(message);
  }
}
