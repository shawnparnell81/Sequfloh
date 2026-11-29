import { describe, expect, it } from "vitest";
import { closeTab, emptyTabs, loadTabs, MAX_TABS, openTab, retitleTab } from "./tabs";

describe("open-page tabs", () => {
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
