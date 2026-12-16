import { useEffect, useState } from "react";
import { api } from "./api";
import { companyLandingPath } from "./appSettings";
import { look, replaceLook, setThemePref, themePref, type Look, type ThemePref } from "./company";
import { setPersonalDate } from "./dates";

export type SavedView = { name: string; status: string; typeId: string; q: string; sort: "newest" | "due"; mine: boolean; fai: boolean };

/** Choices saved on the signed-in account. A missing key means the company default or the usual order. */
export type AccountPrefs = {
  theme?: ThemePref | null;
  look?: Look | null;
  dateFormat?: string | null;
  landing?: string | null;
  menuOrder?: string[] | null;
  pageOrder?: Record<string, string[]> | null;
  folderOrder?: Record<string, string[]> | null;
  /** Which table columns show, and in what order. */
  columns?: Record<string, string[]> | null;
  /** Saved work order filters. */
  views?: SavedView[] | null;
};

let stored: AccountPrefs = {};
const listeners = new Set<(p: AccountPrefs) => void>();
let saving = false;

function publish() { listeners.forEach((l) => l(stored)); }

export function accountPrefs(): AccountPrefs { return stored; }

export function useAccountPrefs(): AccountPrefs {
  const [p, setP] = useState(stored);
  useEffect(() => { listeners.add(setP); setP(stored); return () => { listeners.delete(setP); }; }, []);
  return p;
}

function applyAccount(p: AccountPrefs) {
  if ("theme" in p) setThemePref((p.theme || "") as ThemePref, true);
  if ("look" in p && p.look) replaceLook(p.look, true);
  if ("dateFormat" in p) setPersonalDate(p.dateFormat);
  else setPersonalDate(null);
}

export async function loadAccountPrefs() {
  try {
    stored = await api<AccountPrefs>("/api/me/preferences");
    applyAccount(stored);
    publish();
  } catch { /* stay with this browser's choices */ }
}

export async function patchAccountPrefs(change: AccountPrefs) {
  saving = true;
  try {
    stored = await api<AccountPrefs>("/api/me/preferences", { method: "PUT", body: change });
    applyAccount(stored);
    publish();
  } finally { saving = false; }
}

/** The page a fresh sign-in opens. A personal choice wins, then the company one, then Shop Floor. */
export function landingPath(): string {
  return stored.landing || companyLandingPath() || "/";
}

export function orderByKey<T>(items: T[], key: (item: T) => string, order: string[] | null | undefined): T[] {
  if (!order?.length) return items;
  const rank = new Map(order.map((id, i) => [id, i]));
  return items.slice().sort((a, b) => (rank.get(key(a)) ?? 1e9) - (rank.get(key(b)) ?? 1e9));
}

function rememberLocalLook() {
  if (saving) return;
  void patchAccountPrefs({ theme: themePref(), look: look() });
}

if (typeof window !== "undefined") {
  window.addEventListener("torqd:theme", rememberLocalLook);
  window.addEventListener("torqd:look", rememberLocalLook);
}
