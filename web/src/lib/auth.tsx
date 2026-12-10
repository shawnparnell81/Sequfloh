import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import { api, type Me } from "./api";
import { setPrefsOwner } from "./company";
import { browserSessionStillOpen, clearSessionMark, markSessionOpen, startSessionKeepAlive } from "./sessionOpen";

type AuthState =
  | { status: "loading" }
  | { status: "setup" }
  | { status: "signedOut" }
  | { status: "signedIn"; me: Me };

type AuthCtx = { state: AuthState; refresh: () => Promise<void>; signOut: () => Promise<void>; can: (p: string) => boolean };

const Ctx = createContext<AuthCtx | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<AuthState>({ status: "loading" });

  const refresh = useCallback(async () => {
    const setup = await api<{ needed: boolean }>("/api/setup");
    if (setup.needed) return setState({ status: "setup" });
    try {
      setState({ status: "signedIn", me: await api<Me>("/api/me") });
    } catch {
      setState({ status: "signedOut" });
    }
  }, []);

  const signOut = useCallback(async () => {
    await api("/api/auth/logout", { method: "POST" });
    clearSessionMark();
    setState({ status: "signedOut" });
  }, []);

  useEffect(() => {
    const stop = startSessionKeepAlive();
    // Closing the browser must sign out, even when Chrome or Edge bring the session cookie back
    // ("Continue where you left off"). A fresh mark in this tab, or one from another open tab, means
    // the browser is still open. A restored tab has a stale or missing mark, so the cookie is cleared.
    (async () => {
      if (await browserSessionStillOpen()) markSessionOpen();
      else {
        clearSessionMark();
        await api("/api/auth/logout", { method: "POST" }).catch(() => {});
      }
      await refresh();
    })().catch(() => setState({ status: "signedOut" }));
    return stop;
  }, [refresh]);

  const who = state.status === "signedIn" ? state.me.id : state.status === "loading" ? undefined : null;
  useEffect(() => { if (who !== undefined) setPrefsOwner(who); }, [who]);

  const can = (p: string) => state.status === "signedIn" && state.me.permissions.includes(p);
  return <Ctx.Provider value={{ state, refresh, signOut, can }}>{children}</Ctx.Provider>;
}

export function useAuth() {
  const v = useContext(Ctx);
  if (!v) throw new Error("useAuth outside AuthProvider");
  return v;
}
