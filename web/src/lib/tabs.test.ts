import { describe, expect, it } from "vitest";
import { titleFor } from "./stations";
import { closeTab, emptyTabs, loadTabs, MAX_TABS, openTab, restoreTabs, retitleTab, saveTabs } from "./tabs";

describe("open-page tabs", () => {
  it("keeps the existing title when a module page is opened", () => {
    expect(titleFor("/")).toBe("Shop Floor");
    expect(titleFor("/quality")).toBe("Quality Dashboard");
    expect(titleFor("/engineering")).toBe("Engineering");
    expect(titleFor("/m/capa")).toBe("CAPA / 8D");
    const s = openTab(emptyTabs, "/quality", titleFor("/quality"));
    expect(s.tabs[0]).toEqual({ path: "/quality", title: "Quality Dashboard" });
    expect(s.active).toBe("/quality");
  });

  it("opens each page once and makes it active", () => {
    let s = openTab(emptyTabs, "/", "Shop Floor");
    s = openTab(s, "/admin/users", "Users");
    s = openTab(s, "/", "Shop Floor");
    expect(s.tabs.map((t) => t.path)).toEqual(["/", "/admin/users"]);
    expect(s.active).toBe("/");
  });

  it("closing the active tab moves to its neighbour, and to home when none are left", () => {
    let s = openTab(openTab(openTab(emptyTabs, "/a", "A"), "/b", "B"), "/c", "C");
    s = { ...s, active: "/b" };
    const r = closeTab(s, "/b");
    expect(r.next).toBe("/c");
    expect(closeTab({ tabs: [{ path: "/x", title: "X" }], active: "/x" }, "/x").next).toBe("/");
    expect(closeTab(s, "/a").next).toBeUndefined();
  });

  it("caps the number of tabs without dropping the one being opened", () => {
    let s = emptyTabs;
    for (let i = 0; i < MAX_TABS + 3; i++) s = openTab(s, `/p${i}`, `P${i}`);
    expect(s.tabs.length).toBe(MAX_TABS);
    expect(s.tabs.at(-1)?.path).toBe(`/p${MAX_TABS + 2}`);
  });

  it("renames a tab and ignores bad saved data", () => {
    const s = retitleTab(openTab(emptyTabs, "/r/1", "Loading"), "/r/1", "Test Role");
    expect(s.tabs[0].title).toBe("Test Role");
    expect(loadTabs("not json")).toEqual(emptyTabs);
    expect(loadTabs(JSON.stringify({ tabs: [{ path: "javascript:x", title: "x" }], active: "" })).tabs).toEqual([]);
  });
});

describe("tabs coming back on sign-in", () => {
  const s = { tabs: [{ path: "/", title: "Shop Floor" }, { path: "/forms", title: "Forms" }], active: "/forms" };
  const t0 = Date.UTC(2026, 10, 28, 12, 0, 0);
  it("restores the same person's tabs within the window", () => {
    expect(restoreTabs(saveTabs(s, "u1", t0), "u1", t0 + 29 * 60_000, 30)).toEqual(s);
  });
  it("clears them after the window, for someone else, or when Admin sets 0", () => {
    const raw = saveTabs(s, "u1", t0);
    expect(restoreTabs(raw, "u1", t0 + 31 * 60_000, 30)).toBeNull();
    expect(restoreTabs(raw, "u2", t0 + 60_000, 30)).toBeNull();
    expect(restoreTabs(raw, "u1", t0 + 60_000, 0)).toBeNull();
    expect(restoreTabs(JSON.stringify(s), "u1", t0, 30)).toBeNull(); // no timestamp: start fresh
    expect(restoreTabs("not json", "u1", t0, 30)).toBeNull();
  });
});
