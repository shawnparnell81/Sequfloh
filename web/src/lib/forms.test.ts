import { describe, expect, it } from "vitest";
import { byCategory, reorder, type FormRow } from "./forms";

const row = (title: string, category: string | null) => ({ id: title, title, category } as FormRow);

describe("forms helpers", () => {
  it("groups by the company's category with uncategorized last", () => {
    const g = byCategory([row("A", null), row("B", "Receiving"), row("C", "Final"), row("D", "Receiving")]);
    expect(g.map(([k]) => k)).toEqual(["Final", "Receiving", "Other forms"]);
    expect(g[1][1].map((r) => r.title)).toEqual(["B", "D"]);
  });
  it("reorders by dropping in front of another row", () => {
    expect(reorder(["a", "b", "c", "d"], "d", "b")).toEqual(["a", "d", "b", "c"]);
    expect(reorder(["a", "b", "c"], "a", "c")).toEqual(["b", "a", "c"]);
    expect(reorder(["a", "b"], "a", "a")).toEqual(["a", "b"]);
  });
});
