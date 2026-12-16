import { describe, expect, it } from "vitest";
import { titleFor } from "./stations";
import { activePath, closePage, closeSection, emptyTabs, headingTarget, loadTabs, MAX_TABS, openTab, orderSections, pageCount, restoreTabs, retitleTab, saveTabs, sectionTarget, type SectionId } from "./tabs";

const paths = (s: ReturnType<typeof openTab>, id: SectionId) => s.sections.find((sec) => sec.id === id)?.pages.map((p) => p.path) ?? [];

describe("open-page tabs", () => {
  it("keeps the existing title when a module page is opened", () => {
    expect(titleFor("/")).toBe("Shop Floor");
    expect(titleFor("/quality")).toBe("Quality Dashboard");
    expect(titleFor("/engineering")).toBe("Engineering");
    expect(titleFor("/m/capa")).toBe("CAPA / 8D");
    const s = openTab(emptyTabs, "/quality", titleFor("/quality"));
    expect(s.sections).toEqual([{ id: "quality", active: "/quality", pages: [{ path: "/quality", title: "Quality Dashboard" }] }]);
    expect(s.active).toBe("quality");
    expect(activePath(s)).toBe("/quality");
  });

  it("opens one main tab per section and one inner tab per page", () => {
    let s = openTab(emptyTabs, "/", "Shop Floor");
    s = openTab(s, "/admin/users", "Users");
    s = openTab(s, "/admin/roles", "Roles");
    s = openTab(s, "/admin/users", "Users");
    expect(s.sections.map((sec) => sec.id)).toEqual(["shop", "admin"]);
    expect(paths(s, "admin")).toEqual(["/admin/users", "/admin/roles"]);
    expect(s.active).toBe("admin");
    expect(activePath(s)).toBe("/admin/users");
  });

  it("closes a section home and a sub-page in either order", () => {
    const s = openTab(openTab(emptyTabs, "/", "Shop Floor"), "/work-orders", "Work Orders");
    const homeFirst = closePage(openTab(s, "/", "Shop Floor"), "/");
    expect(paths(homeFirst.state, "shop")).toEqual(["/work-orders"]);
    expect(homeFirst.next).toBe("/work-orders");
    const subFirst = closePage(s, "/work-orders");
    expect(paths(subFirst.state, "shop")).toEqual(["/"]);
    expect(subFirst.next).toBe("/");
    expect(closePage(subFirst.state, "/").next).toBe("/");
    expect(closePage(subFirst.state, "/").state.sections).toEqual([]);
  });

  it("closes Users without closing the Admin section first, and does not send you back to /admin", () => {
    // /admin only redirects to the first admin page. It is not an inner tab, so closing Users cannot land there and bounce back.
    let s = openTab(emptyTabs, "/admin", "Admin");
    s = openTab(s, "/admin/users", "Users");
    s = openTab(s, "/admin/roles", "Roles");
    s = openTab(s, "/admin/users", "Users");
    expect(paths(s, "admin")).toEqual(["/admin/users", "/admin/roles"]);
    expect(activePath(s)).toBe("/admin/users");
    const closedUsers = closePage(s, "/admin/users");
    expect(paths(closedUsers.state, "admin")).toEqual(["/admin/roles"]);
    expect(closedUsers.state.sections.some((sec) => sec.id === "admin")).toBe(true);
    expect(closedUsers.next).toBe("/admin/roles");
    expect(closedUsers.next).not.toBe("/admin");
    const closedRoles = closePage(s, "/admin/roles");
    expect(paths(closedRoles.state, "admin")).toEqual(["/admin/users"]);
    expect(activePath(closedRoles.state)).toBe("/admin/users");
    expect(closedRoles.next).toBeUndefined();
  });

  it("closing the last inner tab closes the section, and closing a section closes its inner tabs", () => {
    const s = openTab(openTab(emptyTabs, "/quality", "Quality Dashboard"), "/admin/users", "Users");
    const last = closePage(s, "/admin/users");
    expect(last.state.sections.map((sec) => sec.id)).toEqual(["quality"]);
    expect(last.next).toBe("/quality");
    const section = closeSection(s, "admin");
    expect(section.state.sections.map((sec) => sec.id)).toEqual(["quality"]);
    expect(paths(section.state, "admin")).toEqual([]);
    expect(section.next).toBe("/quality");
  });

  it("sends a top-bar section link to the last open page, or the section home when nothing is open", () => {
    expect(sectionTarget("/", undefined)).toBe("/");
    const open = openTab(openTab(emptyTabs, "/", "Shop Floor"), "/work-orders", "Work Orders");
    const shop = open.sections.find((sec) => sec.id === "shop");
    expect(sectionTarget("/", shop)).toBe("/work-orders");
    expect(sectionTarget("/quality", undefined)).toBe("/quality");
    expect(sectionTarget("/admin/users", undefined)).toBe("/admin/users");
  });

  it("opens the Quality dashboard from the Quality heading even when another Quality page is open", () => {
    const quality = openTab(openTab(emptyTabs, "/quality", "Quality Dashboard"), "/m/ncr", "NCR").sections.find((sec) => sec.id === "quality");
    expect(headingTarget("quality", "/quality", quality)).toBe("/quality");
    const shop = openTab(openTab(emptyTabs, "/", "Shop Floor"), "/work-orders", "Work Orders").sections.find((sec) => sec.id === "shop");
    expect(headingTarget("shop", "/", shop)).toBe("/work-orders");
    expect(headingTarget("engineering", "/engineering", undefined)).toBe("/engineering");
    expect(headingTarget("documents", "/files", undefined)).toBe("/files");
    expect(headingTarget("reports", "/reports", undefined)).toBe("/reports");
    expect(headingTarget("admin", "/admin/users", undefined)).toBe("/admin/users");
  });

  it("draws section tabs in the person's top-tab order", () => {
    const s = openTab(openTab(emptyTabs, "/", "Shop Floor"), "/admin/users", "Users");
    expect(orderSections(s, ["admin", "shop"]).map((sec) => sec.id)).toEqual(["admin", "shop"]);
  });

  it("caps the number of pages without dropping the one being opened", () => {
    let s = emptyTabs;
    for (let i = 0; i < MAX_TABS + 3; i++) s = openTab(s, `/work-orders/p${i}`, `P${i}`);
    expect(pageCount(s)).toBe(MAX_TABS);
    expect(paths(s, "shop").at(-1)).toBe(`/work-orders/p${MAX_TABS + 2}`);
  });

  it("renames an inner tab and ignores bad saved data", () => {
    const s = retitleTab(openTab(emptyTabs, "/admin/roles/1", "Loading"), "/admin/roles/1", "Test Role");
    expect(paths(s, "admin")).toEqual(["/admin/roles/1"]);
    expect(s.sections[0].pages[0].title).toBe("Test Role");
    expect(loadTabs("not json")).toEqual(emptyTabs);
    expect(loadTabs(JSON.stringify({ tabs: [{ path: "javascript:x", title: "x" }], active: "" })).sections).toEqual([]);
  });
});

describe("tabs coming back on sign-in", () => {
  const s = openTab(openTab(emptyTabs, "/", "Shop Floor"), "/forms", "Forms");
  const focused = openTab(s, "/forms", "Forms");
  const t0 = Date.UTC(2026, 10, 28, 12, 0, 0);
  it("restores the same person's grouped tabs within the window", () => {
    expect(restoreTabs(saveTabs(focused, "u1", t0), "u1", t0 + 29 * 60_000, 30)).toEqual(focused);
  });
  it("groups an older flat list without dropping real pages", () => {
    const raw = JSON.stringify({
      tabs: [
        { path: "/", title: "Shop Floor" },
        { path: "/admin", title: "Admin" },
        { path: "/admin/users", title: "Users" },
        { path: "/forms", title: "Forms" },
      ],
      active: "/admin/users",
      savedAt: t0,
      userId: "u1",
    });
    const back = restoreTabs(raw, "u1", t0 + 60_000, 30);
    expect(back).not.toBeNull();
    expect(paths(back!, "shop")).toEqual(["/"]);
    expect(paths(back!, "admin")).toEqual(["/admin/users"]);
    expect(paths(back!, "documents")).toEqual(["/forms"]);
    expect(activePath(back!)).toBe("/admin/users");
  });
  it("clears them after the window, for someone else, or when Admin sets 0", () => {
    const raw = saveTabs(focused, "u1", t0);
    expect(restoreTabs(raw, "u1", t0 + 31 * 60_000, 30)).toBeNull();
    expect(restoreTabs(raw, "u2", t0 + 60_000, 30)).toBeNull();
    expect(restoreTabs(raw, "u1", t0 + 60_000, 0)).toBeNull();
    expect(restoreTabs(JSON.stringify({ tabs: focused.sections, active: "/forms" }), "u1", t0, 30)).toBeNull();
    expect(restoreTabs("not json", "u1", t0, 30)).toBeNull();
  });
});
