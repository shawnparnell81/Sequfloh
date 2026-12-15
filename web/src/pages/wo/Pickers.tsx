import { useEffect, useRef, useState } from "react";
import { api } from "../../lib/api";
import { drawingSource, hasJinboAndSensen, withMatch, type DrawingPick, type FormPick, type PartPick, type WiPick } from "../../lib/wo";
import { Modal } from "../../components/Modal";
import { SourceBadge } from "../../components/SourceBadge";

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
              <small>{h.lineName}{h.masterPartNumber && ` · matched on ${h.matchedOn} · Part Master ${h.masterPartNumber}`}{(h.drawings?.length ? h.drawings : h.drawing ? [h.drawing] : []).length ? ` · drawing ${(h.drawings?.length ? h.drawings : [h.drawing!]).map((d) => (drawingSource(d) ? `${drawingSource(d)} ${d.drawingNumber}` : d.drawingNumber) + (d.isOld ? " (OLD)" : "")).join(", ")}` : " · no drawing linked"}</small>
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

/** Search the drawings library, pick one match (the same number can live in more than one folder), then press Link. */
export function PickWoDrawing({ exclude, onClose, onPick }: { exclude?: Set<string>; onClose: () => void; onPick: (d: DrawingPick) => void }) {
  const [q, setQ] = useState("");
  const [rows, setRows] = useState<DrawingPick[] | null>(null);
  const [picked, setPicked] = useState<DrawingPick | null>(null);
  useEffect(() => {
    if (!q.trim()) { setRows(null); setPicked(null); return; }
    const t = setTimeout(() => api<DrawingPick[]>(`/api/wo/drawings?q=${encodeURIComponent(q.trim())}`).then((r) => { setRows(r); setPicked(null); }).catch(() => { setRows([]); setPicked(null); }), 180);
    return () => clearTimeout(t);
  }, [q]);
  const skip = exclude ?? new Set<string>();
  const list = (rows ?? []).filter((d) => !skip.has(d.id));
  return (
    <Modal title="Link a drawing" onClose={onClose} wide
      actions={<button type="button" className="rb primary" disabled={!picked} onClick={() => picked && onPick(picked)}>Link</button>}>
      <input className="picker-search" placeholder="Type a drawing number or title" value={q} onChange={(e) => setQ(e.target.value)} autoFocus />
      <div className="picker-list">
        {!q.trim() && <p className="muted pad">Type a drawing number to find it. If the same number is in more than one folder, every match is listed.</p>}
        {q.trim() && rows && list.length === 0 && <p className="muted pad">No drawings found.</p>}
        {list.map((d) => (
          <button type="button" key={d.id} className={`picker-row${picked?.id === d.id ? " on" : ""}`} onClick={() => setPicked(d)}>
            <span className="mono b">{d.drawingNumber}</span>
            {drawingSource(d) && <SourceBadge source={drawingSource(d)} />}
            <span>{d.title ?? ""}</span>
            <span className="mono">{d.revision ? `Rev ${d.revision}` : "No revision"}</span>
            <span className={`state ${d.revisionStatus === "Released" ? "ok" : "off"}`}>{d.revisionStatus ?? ""}</span>
            {d.folderPath && <small className="picker-path">{d.folderPath}</small>}
          </button>
        ))}
      </div>
    </Modal>
  );
}

/**
 * Drawings on a new work order. The part's already-linked drawings are offered as one-click picks;
 * nothing is added until someone picks one. Search is also available.
 */
export function WoDrawingPicks({ partId, selected, onChange, excludeIds, hint }: { partId?: string | null; selected: DrawingPick[]; onChange: (rows: DrawingPick[]) => void; excludeIds?: string[]; hint?: string }) {
  const [suggest, setSuggest] = useState<DrawingPick[]>([]);
  const [picking, setPicking] = useState(false);
  useEffect(() => {
    if (!partId) { setSuggest([]); return; }
    api<DrawingPick[]>(`/api/wo/parts/${partId}/drawings`).then(setSuggest).catch(() => setSuggest([]));
  }, [partId]);
  const have = new Set([...selected.map((d) => d.id), ...(excludeIds ?? [])]);
  const quick = suggest.filter((d) => !have.has(d.id));
  const choose = hasJinboAndSensen(suggest);
  const add = (d: DrawingPick) => { if (!have.has(d.id)) onChange([...selected, d]); };
  const useVendor = (d: DrawingPick) => {
    const src = drawingSource(d)?.toLowerCase();
    const next = selected.filter((x) => {
      const s = drawingSource(x)?.toLowerCase();
      if (src === "jinbo" && s === "sensen") return false;
      if (src === "sensen" && s === "jinbo") return false;
      return true;
    });
    if (!next.some((x) => x.id === d.id)) next.push(d);
    onChange(next);
  };
  return (
    <div className="field span2">
      <span className="flabel">Drawings <small>{choose ? "This part has Jinbo and Sensen drawings. Pick the one that matches the unit." : hint ?? "Optional · pick from the part or search. Nothing is added automatically."}</small></span>
      {selected.length === 0 && !(excludeIds && excludeIds.length) && !choose && <div className="note-box">No drawing on this order yet.</div>}
      {selected.map((d) => (
        <div className="picked" key={d.id}>
          <SourceBadge source={drawingSource(d)} />
          <b className="mono">{d.drawingNumber}</b>
          <span>{d.revision ? `Rev ${d.revision}` : "No revision file yet"}</span>
          <small>{[d.folderPath, d.revisionStatus ?? d.title].filter(Boolean).join(" · ")}</small>
          <button type="button" className="mini ghost" onClick={() => onChange(selected.filter((x) => x.id !== d.id))}>Remove</button>
        </div>
      ))}
      {choose && <VendorChoice drawings={suggest} linkedIds={have} onPick={useVendor} />}
      {!choose && quick.length > 0 && (
        <div className="wo-dwg-quick">
          <small className="hint">On the part, not yet on this order:</small>
          {quick.map((d) => (
            <button type="button" key={d.id} className="btn" onClick={() => add(d)}>{drawingSource(d) ? `${drawingSource(d)} · ` : ""}{d.drawingNumber}{d.revision ? ` · Rev ${d.revision}` : ""}{d.folderPath ? ` · ${d.folderPath}` : ""} — add</button>
          ))}
        </div>
      )}
      <div className="panel-acts"><button type="button" className="btn" onClick={() => setPicking(true)}>Link a drawing</button></div>
      {picking && <PickWoDrawing exclude={have} onClose={() => setPicking(false)} onPick={(d) => { add(d); setPicking(false); }} />}
    </div>
  );
}

/** One click picks the Jinbo or Sensen drawing that matches the unit. The one already on the order is marked. */
export function VendorChoice({ drawings, linkedIds, onPick }: { drawings: DrawingPick[]; linkedIds: Set<string>; onPick: (d: DrawingPick) => void }) {
  return (
    <div className="vendor-choice">
      <div className="vendor-choice-head">Jinbo or Sensen? <small>Pick the drawing that matches the unit in front of you.</small></div>
      <div className="vendor-choice-grid">
        {drawings.map((d) => {
          const src = drawingSource(d);
          const on = linkedIds.has(d.id);
          return (
            <button type="button" key={d.id} className={`vendor-card${on ? " on" : ""}`} onClick={() => onPick(d)}>
              <SourceBadge source={src} />
              <b className="mono">{d.drawingNumber}</b>
              <small>{[d.folderPath, d.title, d.revision ? `Rev ${d.revision}` : null].filter(Boolean).join(" · ") || "—"}</small>
              <em>{on ? "On this order" : `Use ${src ?? "this drawing"}`}</em>
            </button>
          );
        })}
      </div>
    </div>
  );
}

