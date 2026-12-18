import { BridgeError, type Bridge, type EventType, type Events, type RequestType, type Requests } from "./messages";

/** How raw JSON strings travel; the only part that differs between WebView2, MAUI HybridWebView and tests. */
export interface Transport {
  send(message: string): void;
  /** Call handler for each incoming message; returns a function that stops listening. */
  listen(handler: (message: string) => void): () => void;
}

const TIMEOUT_MS = 5000;

/**
 * A Bridge over any transport: numbers requests, matches replies by id, times out requests that get no answer, and
 * hands events to their handlers. A bad message from the other side is reported, never thrown.
 */
export class BridgeClient implements Bridge {
  readonly kind = "webview" as const;
  private nextId = 1;
  private readonly pending = new Map<number, { resolve: (v: never) => void; reject: (e: Error) => void; timer: ReturnType<typeof setTimeout> }>();
  private readonly handlers = new Map<string, Set<(data: never) => void>>();

  constructor(
    private readonly transport: Transport,
    private readonly onProblem: (message: string) => void = () => {},
  ) {
    transport.listen((raw) => this.receive(raw));
  }

  request<K extends RequestType>(type: K, data: Requests[K][0]): Promise<Requests[K][1]> {
    const id = this.nextId++;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new BridgeError("timeout", `The Overjoyed app didn't answer '${type}'.`));
      }, TIMEOUT_MS);
      this.pending.set(id, { resolve: resolve as (v: never) => void, reject, timer });
      try {
        this.transport.send(JSON.stringify({ v: 1, id, type, data }));
      } catch (e) {
        clearTimeout(timer);
        this.pending.delete(id);
        reject(new BridgeError("send_failed", e instanceof Error ? e.message : String(e)));
      }
    });
  }

  on<K extends EventType>(type: K, handler: (data: Events[K]) => void): () => void {
    let set = this.handlers.get(type);
    if (!set) this.handlers.set(type, (set = new Set()));
    set.add(handler as (data: never) => void);
    return () => set.delete(handler as (data: never) => void);
  }

  private receive(raw: string): void {
    let msg: { id?: unknown; type?: unknown; ok?: unknown; data?: unknown; error?: { code?: string; message?: string } };
    try {
      msg = typeof raw === "string" ? JSON.parse(raw) : raw;
    } catch {
      this.onProblem("The Overjoyed app sent a message that isn't JSON.");
      return;
    }
    if (msg.type === "reply" && typeof msg.id === "number") {
      const p = this.pending.get(msg.id);
      if (!p) return;
      this.pending.delete(msg.id);
      clearTimeout(p.timer);
      if (msg.ok) p.resolve((msg.data ?? {}) as never);
      else p.reject(new BridgeError(msg.error?.code ?? "error", msg.error?.message ?? "The Overjoyed app reported an error."));
      return;
    }
    if (typeof msg.type !== "string") return;
    for (const h of this.handlers.get(msg.type) ?? []) {
      try {
        h(msg.data as never);
      } catch (e) {
        this.onProblem(`Handling '${msg.type}' failed: ${e instanceof Error ? e.message : String(e)}`);
      }
    }
  }
}
