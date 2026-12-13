import { useEffect } from "react";
import { api } from "./api";
import { useAuth } from "./auth";
import { setCompanyDate } from "./dates";

export type AppValues = Record<string, Record<string, boolean | number | string>>;

/** Applies the Display settings that are simple to apply everywhere. Everything is off until an Admin turns it on. */
export function applyDisplay(v: AppValues | null) {
  document.documentElement.classList.toggle("compact-tables", v?.display?.compactTables === true);
  const name = String(v?.more?.applicationName ?? "").trim();
  document.title = name || "TORQ'D";
  setCompanyDate(String(v?.more?.dateFormat ?? "MM/DD/YYYY"));
  setCompanyLanding(String(v?.more?.landingPage ?? "/"));
}

let companyLanding = "/";
export function setCompanyLanding(path: string) { companyLanding = path || "/"; }
export function companyLandingPath() { return companyLanding || "/"; }

export function useAppSettings() {
  const { state } = useAuth();
  const signedIn = state.status === "signedIn";
  useEffect(() => {
    if (!signedIn) return;
    api<AppValues>("/api/settings").then(applyDisplay).catch(() => undefined);
  }, [signedIn]);
}
