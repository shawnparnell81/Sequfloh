import { useEffect, useState } from "react";
import { BUILD, NEW_BUILD_EVENT, checkBuild, newerBuild } from "../lib/api";

/** Loads the newest build: the same address with a fresh ?v= so no cached page is reused. */
export function refreshToLatest() {
  const url = new URL(location.href);
  url.searchParams.set("v", String(Date.now()));
  location.replace(url.toString());
}

/**
 * "A new version of TORQ'D is available" with Refresh, when a newer build is deployed than the one this tab loaded.
 * Checks /api/version every 60 seconds and when the tab comes back into view; every other API reply is checked too. Never reloads on its own, so nobody loses an edit.
 */
export function UpdateBanner() {
  const [live, setLive] = useState<string | null>(newerBuild());
  const [hidden, setHidden] = useState<string | null>(null);
  useEffect(() => {
    if (BUILD === "dev") return;
    const seen = () => setLive(newerBuild());
    const poll = () => { if (document.visibilityState === "visible") fetch("/api/version", { cache: "no-store", credentials: "same-origin" }).then(checkBuild).catch(() => {}); };
    window.addEventListener(NEW_BUILD_EVENT, seen);
    window.addEventListener("focus", poll);
    document.addEventListener("visibilitychange", poll);
    const t = window.setInterval(poll, 60_000);
    return () => { window.removeEventListener(NEW_BUILD_EVENT, seen); window.removeEventListener("focus", poll); document.removeEventListener("visibilitychange", poll); window.clearInterval(t); };
  }, []);
  if (!live || hidden === live) return null;
  return (
    <div className="update-banner no-print" role="status">
      <span>A new version of TORQ'D is available.</span>
      <span className="muted">Save anything you're working on, then refresh.</span>
      <span className="spacer" />
      <button className="btn primary" onClick={refreshToLatest}>Refresh</button>
      <button className="btn ghost" onClick={() => setHidden(live)}>Later</button>
    </div>
  );
}
