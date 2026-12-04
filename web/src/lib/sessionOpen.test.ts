import { describe, expect, it } from "vitest";
import { createSessionOpen, SESSION_MARK, type SessionChannel, type SessionStore } from "./sessionOpen";

function memoryStore(): SessionStore {
  const data = new Map<string, string>();
  return {
    getItem: (key) => data.get(key) ?? null,
    setItem: (key, value) => { data.set(key, value); },
    removeItem: (key) => { data.delete(key); },
  };
}

function network() {
  const inbound = new Set<(e: { data: unknown }) => void>();
  const create = (): SessionChannel => {
    const local = new Set<(e: MessageEvent) => void>();
    const receive = (e: { data: unknown }) => { for (const fn of local) fn(e as MessageEvent); };
    inbound.add(receive);
    return {
      postMessage(data: unknown) {
        for (const fn of inbound) if (fn !== receive) fn({ data });
      },
      addEventListener(_type: "message", fn: (e: MessageEvent) => void) { local.add(fn); },
      removeEventListener(_type: "message", fn: (e: MessageEvent) => void) { local.delete(fn); },
      close() { inbound.delete(receive); },
    };
  };
  return { create };
}

describe("session open mark", () => {
  it("treats a fresh mark as the same browser session, including after a reload", async () => {
    const storage = memoryStore();
    let now = 1_000_000;
    const tab = createSessionOpen({ storage, now: () => now, channel: null });
    tab.markSessionOpen();
    expect(tab.sessionMarkIsFresh()).toBe(true);
    now += 10_000;
    expect(await tab.browserSessionStillOpen()).toBe(true);
    tab.dispose();
  });

  it("treats a missing mark with no other tab as a closed browser", async () => {
    const tab = createSessionOpen({ storage: memoryStore(), now: () => 1_000_000, channel: null, askMs: 20 });
    expect(tab.sessionMarkIsFresh()).toBe(false);
    expect(await tab.browserSessionStillOpen()).toBe(false);
    tab.dispose();
  });

  it("treats a mark left behind by a restored browser session as closed", async () => {
    const storage = memoryStore();
    let now = 1_000_000;
    const tab = createSessionOpen({ storage, now: () => now, channel: null, askMs: 20 });
    tab.markSessionOpen();
    now += 30_000;
    expect(tab.sessionMarkIsFresh()).toBe(false);
    expect(await tab.browserSessionStillOpen()).toBe(false);
    tab.dispose();
  });

  it("lets a new tab stay signed in when an already open tab still has a fresh mark", async () => {
    const net = network();
    let now = 1_000_000;
    const openTab = createSessionOpen({ storage: memoryStore(), now: () => now, channel: net.create() });
    openTab.markSessionOpen();

    const newTab = createSessionOpen({ storage: memoryStore(), now: () => now, channel: net.create(), askMs: 50 });
    expect(newTab.sessionMarkIsFresh()).toBe(false);
    expect(await newTab.browserSessionStillOpen()).toBe(true);
    openTab.dispose();
    newTab.dispose();
  });

  it("signs the restored tab out when no open tab answers", async () => {
    const net = network();
    const storage = memoryStore();
    let now = 1_000_000;
    const tab = createSessionOpen({ storage, now: () => now, channel: net.create(), askMs: 30 });
    tab.markSessionOpen();
    now += 60_000;
    expect(await tab.browserSessionStillOpen()).toBe(false);
    tab.clearSessionMark();
    expect(storage.getItem(SESSION_MARK)).toBeNull();
    tab.dispose();
  });
});
