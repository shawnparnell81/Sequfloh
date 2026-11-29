import { code128 } from "../lib/wo";

/** A Code 128 barcode a USB or phone scanner reads straight back into the search bar. */
export function Barcode({ value, height = 56, module = 2 }: { value: string; height?: number; module?: number }) {
  let widths: number[];
  try { widths = code128(value); } catch { return <span className="mono">{value}</span>; }
  const quiet = 10;
  const total = widths.reduce((a, b) => a + b, 0) + quiet * 2;
  let x = quiet;
  const bars: { x: number; w: number }[] = [];
  widths.forEach((w, i) => { if (i % 2 === 0) bars.push({ x, w }); x += w; });
  return (
    <svg className="barcode" viewBox={`0 0 ${total} 1`} width={total * module} height={height} preserveAspectRatio="none" role="img" aria-label={`Barcode ${value}`}>
      <rect width={total} height={1} fill="#fff" />
      {bars.map((b, i) => <rect key={i} x={b.x} width={b.w} height={1} fill="#000" />)}
    </svg>
  );
}
