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

/** Each person's own light or dark choice, kept in this browser. Blank follows Admin · Company. */
export type ThemePref = "" | "light" | "dark";
export const THEME_KEY = "torqd.theme";
const themeListeners = new Set<(t: ThemePref) => void>();

export function themePref(): ThemePref {
  try { const t = localStorage.getItem(THEME_KEY); return t === "light" || t === "dark" ? t : ""; } catch { return ""; }
}

export function effectiveMode(c: Company, pref: ThemePref = themePref()): "light" | "dark" {
  return pref || c.mode;
}

export function setThemePref(t: ThemePref) {
  try { if (t) localStorage.setItem(THEME_KEY, t); else localStorage.removeItem(THEME_KEY); } catch { /* private browsing */ }
  applyCompany(current);
  themeListeners.forEach((l) => l(t));
}

export function applyCompany(c: Company) {
  current = c;
  const root = document.documentElement;
  const dark = effectiveMode(c) === "dark";
  for (const v of VARS) root.style.removeProperty(v);
  for (const [k, v] of Object.entries(colorVars(c.color, dark))) root.style.setProperty(k, v);
  if (dark) root.dataset.theme = "dark"; else delete root.dataset.theme;
  listeners.forEach((l) => l(c));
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
