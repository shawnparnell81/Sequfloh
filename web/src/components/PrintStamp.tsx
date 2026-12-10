import { useEffect, useState } from "react";
import { flushSync } from "react-dom";
import { useAuth } from "../lib/auth";
import { stampCss, stampFor, useIsControlled } from "../lib/printStamp";

/**
 * The line at the foot of every printed page: controlled or not, when it was printed and by whom.
 * It prints in the page's bottom margin (a CSS page-margin box), so it never covers the document.
 */
export function PrintStamp() {
  const { state } = useAuth();
  const controlled = useIsControlled();
  const [at, setAt] = useState(() => new Date());
  useEffect(() => {
    const now = () => flushSync(() => setAt(new Date()));
    window.addEventListener("beforeprint", now);
    return () => window.removeEventListener("beforeprint", now);
  }, []);
  return <style media="print">{stampCss(stampFor(controlled, at, state.status === "signedIn" ? state.me.displayName : null))}</style>;
}
