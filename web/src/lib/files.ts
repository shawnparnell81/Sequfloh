/** A file picked or dropped, with the folder path it came from (exactly as it was named). */
export type Picked = { file: File; path: string };

export function fmtSize(n: number): string {
  if (n < 1024) return `${n} B`;
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`;
  if (n < 1024 * 1024 * 1024) return `${(n / 1024 / 1024).toFixed(1)} MB`;
  return `${(n / 1024 / 1024 / 1024).toFixed(2)} GB`;
}

/** The type badge shown on a file: the extension the company gave it, uppercased. */
export function typeBadge(ext: string): { label: string; tone: string } {
  const e = ext.toLowerCase();
  if (["xlsx", "xlsm", "xls", "csv"].includes(e)) return { label: e || "file", tone: "sheet" };
  if (["docx", "docm", "doc", "txt", "rtf"].includes(e)) return { label: e, tone: "doc" };
  if (e === "pdf") return { label: e, tone: "pdf" };
  if (["png", "jpg", "jpeg", "gif", "webp"].includes(e)) return { label: e, tone: "img" };
  if (["pptx", "ppt"].includes(e)) return { label: e, tone: "deck" };
  return { label: e || "file", tone: "other" };
}

const KIND: Record<string, string> = {
  xlsx: "Excel workbook", xlsm: "Excel macro workbook", xls: "Excel 97-2003", csv: "CSV", docx: "Word document", docm: "Word macro document",
  doc: "Word 97-2003", pdf: "PDF", txt: "Text", png: "Image", jpg: "Image", jpeg: "Image", gif: "Image", webp: "Image", pptx: "PowerPoint", zip: "Zip archive",
};
/** Plain-language type, like Explorer's Type column. */
export const kindName = (ext: string) => KIND[ext.toLowerCase()] ?? (ext ? `${ext.toUpperCase()} file` : "File");

export const editable = (ext: string) => ["xlsx", "xlsm", "xls", "csv", "docx", "docm", "doc", "txt", "rtf", "odt", "ods", "pptx", "ppt", "odp"].includes(ext.toLowerCase());

/** Splits a big upload into requests of at most maxFiles files and about maxBytes each (a file bigger than that goes alone),
 *  so one huge folder never rides on a single request the hosting proxy can cut off. Order is kept. */
export function batches<T extends { file: { size: number } }>(items: T[], maxBytes = 50 * 1024 * 1024, maxFiles = 100): T[][] {
  const out: T[][] = [];
  let cur: T[] = [];
  let bytes = 0;
  for (const it of items) {
    if (cur.length > 0 && (cur.length >= maxFiles || bytes + it.file.size > maxBytes)) { out.push(cur); cur = []; bytes = 0; }
    cur.push(it);
    bytes += it.file.size;
  }
  if (cur.length > 0) out.push(cur);
  return out;
}

/** True when the browser can still read the file. A file that's open and locked in another program (Excel's ~$ owner files),
 *  changed since it was picked, or not downloaded from the cloud can't be read, and would make the whole request fail. */
export async function readable(file: Blob): Promise<boolean> {
  try { await file.slice(0, 1).arrayBuffer(); return true; } catch { return false; }
}

/** Files from an <input>, keeping the folder path when a folder was chosen. */
export function fromInput(list: FileList | null): Picked[] {
  return Array.from(list ?? []).map((file) => ({ file, path: (file as File & { webkitRelativePath?: string }).webkitRelativePath || file.name }));
}

type Entry = { isFile: boolean; isDirectory: boolean; name: string; fullPath: string;
  file?: (ok: (f: File) => void, bad: (e: unknown) => void) => void;
  createReader?: () => { readEntries: (ok: (e: Entry[]) => void, bad: (e: unknown) => void) => void } };

async function walk(entry: Entry, prefix: string, out: Picked[]) {
  if (entry.isFile && entry.file) {
    const file = await new Promise<File>((ok, bad) => entry.file!(ok, bad));
    out.push({ file, path: prefix + entry.name });
  } else if (entry.isDirectory && entry.createReader) {
    const reader = entry.createReader();
    // readEntries hands back entries in batches until it returns none.
    for (;;) {
      const batch = await new Promise<Entry[]>((ok, bad) => reader.readEntries(ok, bad));
      if (batch.length === 0) break;
      for (const e of batch) await walk(e, `${prefix}${entry.name}/`, out);
    }
  }
}

/** Everything dropped from the desktop, walking into dropped folders. */
export async function fromDrop(dt: DataTransfer): Promise<Picked[]> {
  const entries = Array.from(dt.items ?? [])
    .map((i) => (i.webkitGetAsEntry?.() ?? null) as unknown as Entry | null)
    .filter((e): e is Entry => !!e);
  if (entries.length === 0) return Array.from(dt.files).map((file) => ({ file, path: file.name }));
  const out: Picked[] = [];
  for (const e of entries) await walk(e, "", out);
  return out;
}

/** True when a drag carries files from outside the browser (not a row being moved). */
export const isOutsideDrag = (dt: DataTransfer) => Array.from(dt.types).includes("Files");
export const MOVE_TYPE = "application/x-torqd-move";
