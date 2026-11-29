import { useEffect, useRef, useState } from "react";
import { api } from "../../lib/api";
import { withMatch, type FormPick, type PartPick, type WiPick } from "../../lib/wo";

/** Type or scan a part number; the list shows matches from the Part Master with their linked drawing. */
export function PartPicker({ value, onPick }: { value: PartPick | null; onPick: (p: PartPick | null) => void }) {
  const [q, setQ] = useState("");
  const [hits, setHits] = useState<PartPick[]>([]);
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const t = setTimeout(() => api<PartPick[]>(`/api/wo/parts?q=${encodeURIComponent(q.trim())}`).then((h) => setHits(h.map(withMatch))).catch(() => setHits([])), 150);
    return () => clearTimeout(t);
  }, [q, open]);
  useEffect(() => {
    const off = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", off); return () => document.removeEventListener("mousedown", off);
  }, []);
  if (value) return (
    <div className="picked">
      <b className="mono">{value.partNumber}</b><span>{value.description}</span><small>{value.lineName}{value.masterPartNumber && ` · ${value.matchedOn} of Part Master ${value.masterPartNumber}`}</small>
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
              <small>{h.lineName}{h.masterPartNumber && ` · matched on ${h.matchedOn} · Part Master ${h.masterPartNumber}`}{h.drawing ? ` · drawing ${h.drawing.drawingNumber}` : " · no drawing linked"}</small>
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

/**
 * FAI validation forms from the Forms library. Forms someone assigned to the part's product line are listed first.
 * Nothing is picked for you: the choice stays "None" until a person picks one.
 */
export function FormSelect({ value, onChange, partId }: { value: string; onChange: (v: string) => void; partId?: string | null }) {
  const [data, setData] = useState<{ lineName: string | null; assigned: FormPick[]; others: FormPick[] } | null>(null);
  useEffect(() => {
    api<{ lineName: string | null; assigned: FormPick[]; others: FormPick[] }>(`/api/wo/validation-forms${partId ? `?partId=${partId}` : ""}`).then(setData).catch(() => undefined);
  }, [partId]);
  if (data && data.assigned.length + data.others.length === 0) return <div className="note-box">No validation or FAI forms in the Forms library yet. Add one in Forms, then pick it here.</div>;
  const opt = (f: FormPick) => <option key={f.id} value={f.id}>{f.title}{f.fileName && f.fileName !== f.title ? ` — ${f.fileName}` : ""}</option>;
  return (
    <>
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">None</option>
        {data && data.assigned.length > 0 && <optgroup label={`Assigned to ${data.lineName}`}>{data.assigned.map(opt)}</optgroup>}
        {data && data.others.length > 0 && <optgroup label={data.assigned.length > 0 ? "Other forms" : "Forms library"}>{data.others.map(opt)}</optgroup>}
      </select>
      {data?.lineName && <small className="hint">{data.assigned.length > 0 ? `${data.assigned.length} form${data.assigned.length === 1 ? "" : "s"} assigned to ${data.lineName} listed first.` : `No forms are assigned to ${data.lineName} yet.`}</small>}
    </>
  );
}
