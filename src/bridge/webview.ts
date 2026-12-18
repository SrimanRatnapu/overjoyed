import { BridgeClient, type Transport } from "./client";

// The transport inside Anthony's MAUI app. Which one he uses is question 1 in docs/BRIDGE_API.md; both common ones
// are here, and whichever the page finds is used.

interface WebView2 {
  postMessage(message: unknown): void;
  addEventListener(type: "message", listener: (e: { data: unknown }) => void): void;
  removeEventListener(type: "message", listener: (e: { data: unknown }) => void): void;
}

declare global {
  interface Window {
    chrome?: { webview?: WebView2 };
    HybridWebView?: { SendRawMessage(message: string): void };
  }
}

/** The transport of the app hosting this page, or null in a normal browser. */
export function findTransport(): Transport | null {
  if (typeof window === "undefined") return null;
  const webview = window.chrome?.webview;
  if (webview) {
    // WebView2 (also what MAUI uses on Windows): window.chrome.webview.postMessage / "message" events.
    return {
      send: (message) => webview.postMessage(message),
      listen(handler) {
        const listener = (e: { data: unknown }) => handler(typeof e.data === "string" ? e.data : JSON.stringify(e.data));
        webview.addEventListener("message", listener);
        return () => webview.removeEventListener("message", listener);
      },
    };
  }
  const hybrid = window.HybridWebView;
  if (hybrid) {
    // .NET MAUI HybridWebView raw messages: SendRawMessage out, "HybridWebViewMessageReceived" events in.
    return {
      send: (message) => hybrid.SendRawMessage(message),
      listen(handler) {
        const listener = (e: Event) => handler(String((e as CustomEvent<{ message: string }>).detail?.message ?? ""));
        window.addEventListener("HybridWebViewMessageReceived", listener);
        return () => window.removeEventListener("HybridWebViewMessageReceived", listener);
      },
    };
  }
  return null;
}

export function connectToHost(onProblem: (message: string) => void): BridgeClient | null {
  const transport = findTransport();
  return transport ? new BridgeClient(transport, onProblem) : null;
}
