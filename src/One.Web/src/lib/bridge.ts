import type { OneState } from "./types";
import { mockCall, mockState } from "./mock";

/**
 * Talks to ONE's C# side through WebView2 messages.
 * Request:  { id, method, params }   Response: { id, result } or { id, error }
 * Push:     { event: "state", data: OneState }
 * Outside WebView2 (e.g. `npm run dev` in a browser) a mock with sample data answers instead.
 */

interface WebView {
  postMessage(message: unknown): void;
  addEventListener(type: "message", listener: (e: MessageEvent) => void): void;
}

const webview: WebView | undefined = (window as unknown as { chrome?: { webview?: WebView } }).chrome?.webview;
export const isMock = !webview;

type Pending = { resolve: (v: unknown) => void; reject: (e: Error) => void };
const pending = new Map<number, Pending>();
const stateListeners = new Set<(s: OneState) => void>();
let nextId = 1;

if (webview) {
  webview.addEventListener("message", (e) => {
    const msg = e.data as { id?: number; result?: unknown; error?: string; event?: string; data?: unknown };
    if (msg.event === "state") {
      stateListeners.forEach((l) => l(msg.data as OneState));
      return;
    }
    if (msg.id && pending.has(msg.id)) {
      const p = pending.get(msg.id)!;
      pending.delete(msg.id);
      if (msg.error) p.reject(new Error(msg.error));
      else p.resolve(msg.result);
    }
  });
}

export function call<T = unknown>(method: string, params: Record<string, unknown> = {}): Promise<T> {
  if (!webview) return mockCall(method, params, (s) => stateListeners.forEach((l) => l(s))) as Promise<T>;
  const id = nextId++;
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve: resolve as (v: unknown) => void, reject });
    webview.postMessage({ id, method, params });
  });
}

/**
 * Subscribes to state updates and asks for the current state right away
 * (a push sent before the page finished loading would otherwise be lost).
 */
export function onState(listener: (s: OneState) => void, onError?: (e: Error) => void): () => void {
  stateListeners.add(listener);
  if (!webview) listener(mockState());
  else call<OneState>("getState").then(listener, (e: Error) => onError?.(e));
  return () => stateListeners.delete(listener);
}
