import { useEffect, useState } from "react";
import { api, type FileRec } from "../../lib/api";
import { isWordDoc } from "../../lib/files";

type P =
  | { kind: "pdf" | "image" | "none" | "tooLarge" | "error" }
  | { kind: "table"; sheets: { name: string; rows: string[][]; truncated: boolean }[] }
  | { kind: "text"; paragraphs: string[] };

/** A read-only look inside the file. The download is always the original, byte for byte. */
export function Preview({ file, version, previewUrl, inlineUrl }: { file: Pick<FileRec, "id" | "name" | "extension">; version: number; previewUrl?: string; inlineUrl?: string }) {
  const [p, setP] = useState<P | null>(null);
  const [sheet, setSheet] = useState(0);
  useEffect(() => {
    setP(null); setSheet(0);
    api<P>(previewUrl ?? `/api/files/${file.id}/preview?v=${version}`).then(setP).catch(() => setP({ kind: "error" }));
  }, [file.id, version, previewUrl]);

  if (!p) return <div className="preview-note">Loading preview…</div>;
  const src = inlineUrl ?? `/api/files/${file.id}/inline?v=${version}`;
  if (p.kind === "pdf") return <iframe className="preview-frame" src={src} title={file.name} />;
  if (p.kind === "image") return <img className="preview-img" src={src} alt={file.name} />;
  if (p.kind === "none") return <div className="preview-note">{isWordDoc(file.extension) ? "Use View to open this Word document in the browser. Viewing doesn't change the file." : `No preview for .${file.extension || "?"} files. Download it to open it in its own program.`}</div>;
  if (p.kind === "tooLarge") return <div className="preview-note">Too large to preview here. Download it instead.</div>;
  if (p.kind === "error") return <div className="preview-note">This file couldn't be read for a preview. The download is unaffected.</div>;
  if (p.kind === "text") return <div className="preview-text">{p.paragraphs.map((t, i) => <p key={i}>{t || "\u00a0"}</p>)}</div>;
  if (p.kind !== "table") return null;

  const s = p.sheets[sheet];
  const width = Math.max(0, ...(s?.rows.map((r) => r.length) ?? [0]));
  return (
    <div className="preview-sheet">
      {p.sheets.length > 1 && (
        <div className="sheet-tabs">{p.sheets.map((x, i) => <button key={i} className={i === sheet ? "on" : ""} onClick={() => setSheet(i)}>{x.name}</button>)}</div>
      )}
      {s && (
        <div className="sheet-scroll">
          <table className="sheet">
            <thead><tr><th />{Array.from({ length: width }, (_, i) => <th key={i}>{colName(i)}</th>)}</tr></thead>
            <tbody>{s.rows.map((r, i) => <tr key={i}><th>{i + 1}</th>{Array.from({ length: width }, (_, j) => <td key={j}>{r[j] ?? ""}</td>)}</tr>)}</tbody>
          </table>
        </div>
      )}
      {s?.truncated && <div className="preview-note">Showing the first rows only. Download for the full file.</div>}
      <div className="preview-note small">Preview shows values only. Formatting, formulas and layout stay exactly as saved in the file.</div>
    </div>
  );
}

function colName(i: number): string {
  let s = "";
  for (let n = i + 1; n > 0; n = Math.floor((n - 1) / 26)) s = String.fromCharCode(65 + ((n - 1) % 26)) + s;
  return s;
}
