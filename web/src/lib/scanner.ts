// Barcode scanners in keyboard mode ("keyboard wedge") type a code very fast and press Enter.
// This tells a scan apart from a person typing.
export type ScanOptions = { maxGapMs: number; minLength: number };
export const defaultScanOptions: ScanOptions = { maxGapMs: 40, minLength: 4 };

export class ScanDetector {
  private buffer = "";
  private last = 0;
  private readonly opts: ScanOptions;

  constructor(opts: Partial<ScanOptions> = {}) {
    this.opts = { ...defaultScanOptions, ...opts };
  }

  /** Feed each key with its timestamp. Returns the scanned code when a scan finishes, otherwise null. */
  feed(key: string, at: number): string | null {
    const gap = at - this.last;
    this.last = at;
    if (key === "Enter") {
      const code = this.buffer;
      this.buffer = "";
      return code.length >= this.opts.minLength && gap <= this.opts.maxGapMs * 3 ? code : null;
    }
    if (key.length !== 1) return null;
    if (this.buffer.length > 0 && gap > this.opts.maxGapMs) this.buffer = "";
    this.buffer += key;
    return null;
  }

  reset() {
    this.buffer = "";
  }
}
