import { describe, expect, it } from "vitest";
import { BinaryBitmap, HybridBinarizer, QRCodeReader, RGBLuminanceSource } from "@zxing/library";
import { qrModules, qrPath } from "./qr";

describe("qrModules", () => {
  it("makes a square QR code with the three finder corners dark", () => {
    const m = qrModules("https://www.sequfloh.com/work-orders/7f1c2b9e-0000-4000-8000-000000000001");
    const n = m.length;
    expect(n).toBeGreaterThanOrEqual(21);
    expect((n - 21) % 4).toBe(0);
    m.forEach((row) => expect(row.length).toBe(n));
    expect([m[0][0], m[0][n - 1], m[n - 1][0]]).toEqual([true, true, true]);
    expect(m[n - 1][n - 1]).toBe(false);
  });
});

describe("qr round trip", () => {
  it("reads back the work order link it encodes", () => {
    const url = "https://www.sequfloh.com/work-orders/7f1c2b9e-0000-4000-8000-000000000001";
    const m = qrModules(url), scale = 4, quiet = 4, n = (m.length + quiet * 2) * scale;
    const px = new Uint8ClampedArray(n * n);
    for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) {
      const my = Math.floor(y / scale) - quiet, mx = Math.floor(x / scale) - quiet;
      px[y * n + x] = m[my]?.[mx] ? 0 : 255;
    }
    const bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(px, n, n)));
    expect(new QRCodeReader().decode(bitmap).getText()).toBe(url);
  });
});

describe("qrPath", () => {
  it("draws one square per dark module, shifted by the quiet zone", () => {
    expect(qrPath([[true, false], [false, true]], 4)).toBe("M4 4h1v1h-1zM5 5h1v1h-1z");
  });
});
