import { useEffect, useState } from "react";
import { api } from "./api";

/** Admin · Company. All blank by default; blank keeps the TORQ'D wordmark, the petrol-teal color and light mode. */
export type Company = { name: string | null; color: string | null; mode: "light" | "dark"; logo: string | null };
export const NO_COMPANY: Company = { name: null, color: null, mode: "light", logo: null };

let current: Company = NO_COMPANY;
const listeners = new Set<(c: Company) => void>();

export const logoUrl = (c: Company) => (c.logo ? `/api/company/logo?v=${encodeURIComponent(c.logo)}` : null);

/** The CSS variables a main color sets. Nothing when no color is picked, so the stylesheet's own colors stay. */
export function colorVars(color: string | null, dark = false): Record<string, string> {
  if (!color) return {};
  return {
    "--brand": color, "--carbon": color, "--orange": color,
    "--brand-2": `color-mix(in srgb, ${color} 82%, white)`, "--carbon-3": `color-mix(in srgb, ${color} 82%, white)`,
    "--brand-3": `color-mix(in srgb, ${color} 78%, black)`, "--carbon-2": `color-mix(in srgb, ${color} 78%, black)`,
    "--brand-tint": `color-mix(in srgb, ${color} ${dark ? "30%, #11181c" : "10%, white"})`,
  };
}

const VARS = Object.keys(colorVars("#000000"));

/**
 * Personal look and light/dark choices are kept in this browser under the signed-in person's id, so a
 * shared floor PC shows each person their own choices. Signed out, the company look shows.
 */
const OWNER_KEY = "torqd.prefs-owner";
let owner = (() => { try { return localStorage.getItem(OWNER_KEY) ?? ""; } catch { return ""; } })();
export const prefKey = (base: string, who: string = owner) => (who ? `${base}:${who}` : "");
const readPref = (base: string) => { const k = prefKey(base); try { return k ? localStorage.getItem(k) : null; } catch { return null; } };
const writePref = (base: string, v: string | null) => {
  const k = prefKey(base);
  try { if (!k) return; if (v == null) localStorage.removeItem(k); else localStorage.setItem(k, v); } catch { /* private browsing */ }
};

export function setPrefsOwner(id: string | null) {
  const next = id ?? "";
  if (next === owner) return;
  owner = next;
  try { if (next) localStorage.setItem(OWNER_KEY, next); else localStorage.removeItem(OWNER_KEY); } catch { /* private browsing */ }
  applyCompany(current);
  const t = themePref(), l = look();
  themeListeners.forEach((x) => x(t));
  lookListeners.forEach((x) => x(l));
}

/** Each person's own light or dark choice. Blank follows Admin · Company. "system" follows the computer. */
export type ThemePref = "" | "light" | "dark" | "system";
export const THEME_KEY = "torqd.theme";
const themeListeners = new Set<(t: ThemePref) => void>();

export function themePref(): ThemePref {
  const t = readPref(THEME_KEY);
  return t === "light" || t === "dark" || t === "system" ? t : "";
}

export function effectiveMode(c: Company, pref: ThemePref = themePref()): "light" | "dark" {
  if (pref === "system") {
    if (typeof window === "undefined" || !window.matchMedia) return c.mode;
    return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }
  return pref || c.mode;
}

let watchingSystem = false;
function watchSystemTheme() {
  if (watchingSystem || typeof window === "undefined") return;
  watchingSystem = true;
  window.matchMedia("(prefers-color-scheme: dark)").addEventListener("change", () => {
    if (themePref() === "system") applyCompany(current);
  });
}

/** quiet skips telling My settings to save, used when the account's saved choice is applied. */
export function setThemePref(t: ThemePref, quiet = false) {
  writePref(THEME_KEY, t || null);
  watchSystemTheme();
  applyCompany(current);
  themeListeners.forEach((l) => l(t));
  if (!quiet) window.dispatchEvent(new CustomEvent("torqd:theme"));
}

/** Each person's own accent color, high contrast, soft cards, text size and table spacing. */
export type TextSize = "normal" | "large" | "xlarge";
export type Look = { accent: string | null; contrast: boolean; soft: boolean; text: TextSize; compact: boolean };
export const NO_LOOK: Look = { accent: null, contrast: false, soft: false, text: "normal", compact: false };
export const LOOK_KEY = "torqd.look";
export const ACCENTS: [string, string][] = [
  ["#0f766e", "Teal"], ["#2563eb", "Blue"], ["#7c3aed", "Violet"], ["#db2777", "Pink"], ["#ea580c", "Orange"], ["#15803d", "Green"],
];
const lookListeners = new Set<(l: Look) => void>();

export function parseLook(raw: string | null): Look {
  try {
    const v = JSON.parse(raw ?? "{}") as Partial<Look>;
    return { accent: typeof v.accent === "string" && /^#[0-9a-f]{6}$/i.test(v.accent) ? v.accent : null, contrast: v.contrast === true, soft: v.soft === true, text: v.text === "large" || v.text === "xlarge" ? v.text : "normal", compact: v.compact === true };
  } catch { return NO_LOOK; }
}

export function look(): Look {
  return parseLook(readPref(LOOK_KEY));
}

/** The main color on screen: the person's accent, else the company color, else the stylesheet's own. Printouts use the company color. */
export const mainColor = (c: Company, l: Look) => l.accent ?? c.color;

export function setLook(change: Partial<Look>, quiet = false) {
  const next = { ...look(), ...change };
  writePref(LOOK_KEY, JSON.stringify(next));
  applyCompany(current);
  lookListeners.forEach((l) => l(next));
  if (!quiet) window.dispatchEvent(new CustomEvent("torqd:look"));
}

/** Replaces the whole look. Used when the account's saved look is applied. */
export function replaceLook(next: Look, quiet = false) {
  writePref(LOOK_KEY, JSON.stringify(next));
  applyCompany(current);
  lookListeners.forEach((l) => l(next));
  if (!quiet) window.dispatchEvent(new CustomEvent("torqd:look"));
}

/** The personal accent applies on screen only; printouts keep the company color. */
export const accentCss = (vars: Record<string, string>) => {
  const body = Object.entries(vars).map(([k, v]) => `${k}: ${v} !important;`).join(" ");
  return body ? `@media screen { :root { ${body} } }` : "";
};

function accentStyle(vars: Record<string, string>) {
  let el = document.getElementById("torqd-accent");
  if (!el) { el = document.createElement("style"); el.id = "torqd-accent"; document.head.append(el); }
  el.textContent = accentCss(vars);
}

export function applyCompany(c: Company) {
  current = c;
  const root = document.documentElement;
  const dark = effectiveMode(c) === "dark";
  const l = look();
  for (const v of VARS) root.style.removeProperty(v);
  for (const [k, v] of Object.entries(colorVars(c.color, dark))) root.style.setProperty(k, v);
  accentStyle(l.accent ? colorVars(l.accent, dark) : {});
  if (dark) root.dataset.theme = "dark"; else delete root.dataset.theme;
  if (l.contrast) root.dataset.contrast = "high"; else delete root.dataset.contrast;
  if (l.soft) root.dataset.cards = "soft"; else delete root.dataset.cards;
  if (l.text !== "normal") root.dataset.text = l.text; else delete root.dataset.text;
  if (l.compact) root.dataset.density = "compact"; else delete root.dataset.density;
  listeners.forEach((x) => x(c));
}

export function loadCompany() {
  return api<Company>("/api/company").then(applyCompany).catch(() => undefined);
}

export function useCompany(): Company {
  const [c, setC] = useState(current);
  useEffect(() => { listeners.add(setC); setC(current); return () => { listeners.delete(setC); }; }, []);
  return c;
}

export function useThemePref(): ThemePref {
  const [t, setT] = useState(themePref);
  useEffect(() => { themeListeners.add(setT); return () => { themeListeners.delete(setT); }; }, []);
  return t;
}

export function useLook(): Look {
  const [l, setL] = useState(look);
  useEffect(() => { lookListeners.add(setL); return () => { lookListeners.delete(setL); }; }, []);
  return l;
}
