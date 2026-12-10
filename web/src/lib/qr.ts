import { BarcodeFormat, EncodeHintType, QRCodeWriter } from "@zxing/library";

/** The dark and light modules of a QR code for `text`, without a quiet zone. */
export function qrModules(text: string): boolean[][] {
  const hints = new Map<EncodeHintType, unknown>([[EncodeHintType.MARGIN, 0]]);
  const m = new QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, 0, 0, hints);
  return Array.from({ length: m.getHeight() }, (_, y) => Array.from({ length: m.getWidth() }, (_, x) => m.get(x, y)));
}

/** One SVG path that draws every dark module, offset by the quiet zone. */
export function qrPath(modules: boolean[][], quiet: number): string {
  let d = "";
  modules.forEach((row, y) => row.forEach((dark, x) => { if (dark) d += `M${x + quiet} ${y + quiet}h1v1h-1z`; }));
  return d;
}
