import { useEffect, useState } from "react";
import { flushSync } from "react-dom";
import { useAuth } from "../lib/auth";
import { stampFor, useIsControlled } from "../lib/printStamp";

/** The line at the foot of every printed page: controlled or not, when it was printed and by whom. Hidden on screen. */
export function PrintStamp() {
  const { state } = useAuth();
  const controlled = useIsControlled();
  const [at, setAt] = useState(() => new Date());
  useEffect(() => {
    const now = () => flushSync(() => setAt(new Date()));
    window.addEventListener("beforeprint", now);
    return () => window.removeEventListener("beforeprint", now);
  }, []);
  const s = stampFor(controlled, at, state.status === "signedIn" ? state.me.displayName : null);
  return (
    <div className={`print-stamp${controlled ? " controlled" : ""}`} aria-hidden="true">
      <b>{s.label}</b><span>{s.hint}</span><span>{s.printed}</span>
    </div>
  );
}
