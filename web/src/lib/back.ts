/** Where Back goes when the page was opened fresh (no earlier page in this tab): the section it belongs to, or Home. */
export function parentPath(path: string): string {
  const parts = path.split("/").filter(Boolean);
  if (parts.length <= 1) return "/";
  return "/" + parts.slice(0, -1).join("/");
}

/** Home and the sign-in page have nothing to go back to. */
export const showBack = (path: string) => path !== "/" && path !== "/login";

/** True when this tab has an earlier page of the app to return to (react-router keeps the position in history.state). */
export function hasHistory(): boolean {
  const idx = (window.history.state as { idx?: number } | null)?.idx;
  return typeof idx === "number" && idx > 0;
}
