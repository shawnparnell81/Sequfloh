import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import { api, type Me } from "./api";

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
    setState({ status: "signedOut" });
  }, []);

  useEffect(() => {
    refresh().catch(() => setState({ status: "signedOut" }));
  }, [refresh]);

  const can = (p: string) => state.status === "signedIn" && state.me.permissions.includes(p);
  return <Ctx.Provider value={{ state, refresh, signOut, can }}>{children}</Ctx.Provider>;
}

export function useAuth() {
  const v = useContext(Ctx);
  if (!v) throw new Error("useAuth outside AuthProvider");
  return v;
}
