import { useEffect, useRef, useState } from "react";
import { api } from "../../lib/api";
import type { FormPick, PartPick, WiPick } from "../../lib/wo";

/** Type or scan a part number; the list shows matches from the Part Master with their linked drawing. */
export function PartPicker({ value, onPick }: { value: PartPick | null; onPick: (p: PartPick | null) => void }) {
  const [q, setQ] = useState("");
  const [hits, setHits] = useState<PartPick[]>([]);
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const t = setTimeout(() => api<PartPick[]>(`/api/wo/parts?q=${encodeURIComponent(q.trim())}`).then(setHits).catch(() => setHits([])), 150);
    return () => clearTimeout(t);
  }, [q, open]);
  useEffect(() => {
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", off); return () => document.removeEventListener("mousedown", off);
  }, []);
  if (value) return (
    <div className="picked">
      <b className="mono">{value.partNumber}</b><span>{value.description}</span><small>{value.lineName}</small>
      <button type="button" className="mini ghost" onClick={() => { onPick(null); setQ(""); }}>Change</button>
    </div>
  );
  return (
    <div className="picker" ref={box}>
      <input className="mono" placeholder="Type or scan a part number" value={q} onFocus={() => setOpen(true)}
        onChange={(e) => { setQ(e.target.value); setOpen(true); }}
        onKeyDown={(e) => { if (e.key === "Enter") { e.preventDefault(); const exact = hits.find((h) => h.partNumber.toLowerCase() === q.trim().toLowerCase()); if (exact) { onPick(exact); setOpen(false); } } }} />
      {open && (
        <div className="picker-list">
          {hits.length === 0 && <div className="muted pad">No parts match.</div>}
          {hits.map((h) => (
            <button type="button" key={h.id} onClick={() => { onPick(h); setOpen(false); }}>
              <b className="mono">{h.partNumber}</b><span>{h.description}</span>
              <small>{h.lineName}{h.drawing ? ` · drawing ${h.drawing.drawingNumber}` : " · no drawing linked"}</small>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

export function WiSelect({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const [list, setList] = useState<WiPick[]>([]);
  useEffect(() => { api<WiPick[]>("/api/wo/work-instructions").then(setList).catch(() => undefined); }, []);
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">Don't include</option>
      {list.map((w) => <option key={w.id} value={w.id}>{w.number} — {w.title}{w.revision ? ` (rev ${w.revision}` : " ("}{w.status !== "Released" ? `, ${w.status.toLowerCase()})` : ")"}</option>)}
    </select>
  );
}

export function FormSelect({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const [data, setData] = useState<{ configured: boolean; folderName?: string; forms: FormPick[] } | null>(null);
  useEffect(() => { api<{ configured: boolean; folderName?: string; forms: FormPick[] }>("/api/wo/validation-forms").then(setData).catch(() => undefined); }, []);
  if (data && !data.configured) return <div className="note-box">Admin hasn't picked the folder that holds the blank validation forms yet (Admin → Work order types).</div>;
  const groups = new Map<string, FormPick[]>();
  data?.forms.forEach((f) => groups.set(f.path, [...(groups.get(f.path) ?? []), f]));
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">None</option>
      {[...groups].map(([path, fs]) => path
        ? <optgroup key={path} label={path}>{fs.map((f) => <option key={f.id} value={f.id}>{f.name}</option>)}</optgroup>
        : fs.map((f) => <option key={f.id} value={f.id}>{f.name}</option>))}
    </select>
  );
}
