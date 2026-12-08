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

/** Word documents that open in the browser through the document server, view only. */
export const isWordDoc = (ext: string) => {
  const e = ext.toLowerCase().replace(/^\./, "");
  return e === "doc" || e === "docx";
};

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

/** Resolves to the promise's value, or to `fallback` if it takes longer than `ms` (a read that never finishes). */
export function within<T>(p: Promise<T>, ms: number, fallback: T): Promise<T> {
  return new Promise((ok) => {
    const t = setTimeout(() => ok(fallback), ms);
    p.then((v) => { clearTimeout(t); ok(v); }, () => { clearTimeout(t); ok(fallback); });
  });
}

export type PieceError = Error & { status?: number };

/** Reads a whole file into memory, so sending it can't stall or fail half way on a file the computer won't hand over. */
export async function readAll(file: Blob): Promise<Blob | null> {
  try { return new Blob([await file.arrayBuffer()], { type: file.type }); } catch { return null; }
}

/** Uploads every item in pieces and returns one result per item, in the order they finished.
 *  Each file is read into memory first. A file the browser can't read (or that doesn't finish reading in time:
 *  20 s plus 10 s per MB) is reported on its own and the rest carry on.
 *  A piece that fails is split in half and tried again, down to single files, so one bad file can't stop the folder.
 *  The server's own refusal of a single file (or a lost sign-in) is reported as is. */
export async function sendInPieces<T extends { file: Blob; path: string }, R>(items: T[], o: {
  send: (piece: T[]) => Promise<R[]>;
  fail: (it: T, why: string) => R;
  read?: (file: Blob) => Promise<Blob | null>;
  progress?: (done: number, total: number) => void;
  checkMs?: number; maxBytes?: number; maxFiles?: number;
}): Promise<R[]> {
  const out: R[] = [];
  const read = o.read ?? readAll;
  let done = 0;
  const tick = (n: number) => { done += n; o.progress?.(done, items.length); };
  let stop = "";
  const go = async (list: T[], retried: boolean): Promise<void> => {
    if (list.length === 0) return;
    if (stop) { list.forEach((it) => out.push(o.fail(it, stop))); tick(list.length); return; }
    try { out.push(...(await o.send(list))); tick(list.length); return; }
    catch (e) {
      const err = e as PieceError;
      if (err.status === 401 || err.status === 403) { stop = err.message; list.forEach((it) => out.push(o.fail(it, err.message))); tick(list.length); return; }
      if (list.length > 1) { const mid = Math.ceil(list.length / 2); await go(list.slice(0, mid), false); await go(list.slice(mid), false); return; }
      if (!retried && err.status === undefined) return go(list, true);
      out.push(o.fail(list[0], err.message || "Upload failed")); tick(1);
    }
  };
  for (const group of batches(items, o.maxBytes, o.maxFiles)) {
    const ok: T[] = [];
    for (const it of group) {
      const bytes = await within(read(it.file), (o.checkMs ?? 20000) + (it.file.size / (1024 * 1024)) * 10000, null);
      if (bytes) ok.push({ ...it, file: bytes });
      else { out.push(o.fail(it, "unreadable")); tick(1); }
    }
    await go(ok, false);
  }
  return out;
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
