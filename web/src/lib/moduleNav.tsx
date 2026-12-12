import { createContext, useContext, type ReactNode } from "react";

const ShellModuleStrip = createContext(false);

/** The shell is showing this module's pages, so a page does not draw a second strip. */
export function ShellModuleStripProvider({ children }: { children: ReactNode }) {
  return <ShellModuleStrip.Provider value={true}>{children}</ShellModuleStrip.Provider>;
}

export function useShellModuleStrip(): boolean {
  return useContext(ShellModuleStrip);
}
