export const SESSION_MARK = "torqd.open";
const FRESH_MS = 30_000;
const ASK_MS = 400;

export type SessionStore = {
  getItem: (key: string) => string | null;
  setItem: (key: string, value: string) => void;
  removeItem: (key: string) => void;
};

export type SessionChannel = {
  postMessage: (data: unknown) => void;
  addEventListener: (type: "message", fn: (e: MessageEvent) => void) => void;
  removeEventListener: (type: "message", fn: (e: MessageEvent) => void) => void;
  close?: () => void;
};

export type SessionOpenOptions = {
  storage?: SessionStore;
  now?: () => number;
  channel?: SessionChannel | null;
  askMs?: number;
};

function memoryStore(): SessionStore {
  const data = new Map<string, string>();
  return {
    getItem: (key) => data.get(key) ?? null,
    setItem: (key, value) => { data.set(key, value); },
    removeItem: (key) => { data.delete(key); },
  };
}

function liveChannel(): SessionChannel | null {
  if (typeof BroadcastChannel === "undefined") return null;
  try {
    return new BroadcastChannel("torqd.open");
  } catch {
    return null;
  }
}

function liveStorage(): SessionStore {
  return typeof sessionStorage === "undefined" ? memoryStore() : sessionStorage;
}

export function createSessionOpen(overrides: SessionOpenOptions = {}) {
  const storage = overrides.storage ?? liveStorage();
  const now = overrides.now ?? (() => Date.now());
  const channel = overrides.channel === undefined ? liveChannel() : overrides.channel;
  const askMs = overrides.askMs ?? ASK_MS;

  const sessionMarkIsFresh = () => {
    const raw = storage.getItem(SESSION_MARK);
    if (raw === null) return false;
    return now() - Number(raw) < FRESH_MS;
  };

  const markSessionOpen = () => { storage.setItem(SESSION_MARK, String(now())); };
  const clearSessionMark = () => { storage.removeItem(SESSION_MARK); };

  const onAsk = (e: MessageEvent) => {
    if (e.data === "ask" && sessionMarkIsFresh()) channel?.postMessage("open");
  };
  channel?.addEventListener("message", onAsk);

  const browserSessionStillOpen = async () => {
    if (sessionMarkIsFresh()) return true;
    if (!channel) return false;
    return new Promise<boolean>((done) => {
      const t = setTimeout(() => {
        channel.removeEventListener("message", onOpen);
        done(false);
      }, askMs);
      const onOpen = (e: MessageEvent) => {
        if (e.data !== "open") return;
        clearTimeout(t);
        channel.removeEventListener("message", onOpen);
        done(true);
      };
      channel.addEventListener("message", onOpen);
      channel.postMessage("ask");
    });
  };

  const startSessionKeepAlive = () => {
    const tick = () => { if (storage.getItem(SESSION_MARK) !== null) markSessionOpen(); };
    const id = setInterval(tick, 10_000);
    const onHide = () => tick();
    if (typeof window !== "undefined") window.addEventListener("pagehide", onHide);
    return () => {
      clearInterval(id);
      if (typeof window !== "undefined") window.removeEventListener("pagehide", onHide);
    };
  };

  const dispose = () => {
    channel?.removeEventListener("message", onAsk);
    channel?.close?.();
  };

  return { markSessionOpen, clearSessionMark, sessionMarkIsFresh, browserSessionStillOpen, startSessionKeepAlive, dispose };
}

const live = createSessionOpen();

export const markSessionOpen = live.markSessionOpen;
export const clearSessionMark = live.clearSessionMark;
export const sessionMarkIsFresh = live.sessionMarkIsFresh;
export const browserSessionStillOpen = live.browserSessionStillOpen;
export const startSessionKeepAlive = live.startSessionKeepAlive;
