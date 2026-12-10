import { useMemo } from "react";
import { qrModules, qrPath } from "../lib/qr";

/** A QR code a phone camera opens straight to `value`. */
export function QrCode({ value, size = 88, label }: { value: string; size?: number; label?: string }) {
  const QUIET = 4;
  const drawn = useMemo(() => {
    try { const m = qrModules(value); return { n: m.length + QUIET * 2, d: qrPath(m, QUIET) }; } catch { return null; }
  }, [value]);
  if (!drawn) return null;
  return (
    <svg className="qr" viewBox={`0 0 ${drawn.n} ${drawn.n}`} width={size} height={size} shapeRendering="crispEdges" role="img" aria-label={label ?? `QR code for ${value}`}>
      <rect width={drawn.n} height={drawn.n} fill="#fff" />
      <path d={drawn.d} fill="#000" />
    </svg>
  );
}
