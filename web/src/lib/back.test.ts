import { describe, expect, it } from "vitest";
import { parentPath, showBack } from "./back";

describe("back", () => {
  it("goes up one level, or Home from a top-level page", () => {
    expect(parentPath("/work-orders/123")).toBe("/work-orders");
    expect(parentPath("/admin/roles/abc")).toBe("/admin/roles");
    expect(parentPath("/files")).toBe("/");
  });
  it("is hidden on Home and sign-in", () => {
    expect(showBack("/")).toBe(false);
    expect(showBack("/login")).toBe(false);
    expect(showBack("/files")).toBe(true);
  });
});
