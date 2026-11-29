import { useState } from "react";
import type { WoPartLine } from "../../lib/wo";

export const blankLine = (): WoPartLine => ({ partNumber: "", description: "", quantity: 1, notes: "" });

/** A repair order's parts list: typed lines, drag the grip to reorder. Not tied to inventory. */
export function PartsListEditor({ lines, onChange }: { lines: WoPartLine[]; onChange: (l: WoPartLine[]) => void }) {
  const [drag, setDrag] = useState<number | null>(null);
  const set = (i: number, patch: Partial<WoPartLine>) => onChange(lines.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  const move = (from: number, to: number) => { const n = [...lines]; const [x] = n.splice(from, 1); n.splice(to, 0, x); onChange(n); };
  return (
    <div className="plist">
      <table className="grid-table plist-table">
        <thead><tr><th style={{ width: 28 }} /><th>Part number</th><th>Description</th><th className="num" style={{ width: 90 }}>Qty</th><th>Notes</th><th style={{ width: 40 }} /></tr></thead>
        <tbody>
          {lines.length === 0 && <tr className="static"><td colSpan={6} className="muted">No parts yet. Add a line for each part used.</td></tr>}
          {lines.map((l, i) => (
            <tr key={i} className={`static${drag === i ? " dragging" : ""}`} onDragOver={(e) => { if (drag !== null) e.preventDefault(); }}
              onDrop={(e) => { e.preventDefault(); if (drag !== null && drag !== i) move(drag, i); setDrag(null); }}>
              <td className="grip" draggable onDragStart={(e) => { setDrag(i); e.dataTransfer.effectAllowed = "move"; }} onDragEnd={() => setDrag(null)} title="Drag to reorder">⋮⋮</td>
              <td><input className="mono" value={l.partNumber} onChange={(e) => set(i, { partNumber: e.target.value })} aria-label={`Line ${i + 1} part number`} /></td>
              <td><input value={l.description ?? ""} onChange={(e) => set(i, { description: e.target.value })} aria-label={`Line ${i + 1} description`} /></td>
              <td><input className="num mono" type="number" min="0" step="any" value={l.quantity} onChange={(e) => set(i, { quantity: Number(e.target.value) })} aria-label={`Line ${i + 1} quantity`} /></td>
              <td><input value={l.notes ?? ""} onChange={(e) => set(i, { notes: e.target.value })} aria-label={`Line ${i + 1} notes`} /></td>
              <td><button type="button" className="mini ghost" onClick={() => onChange(lines.filter((_, j) => j !== i))} aria-label={`Remove line ${i + 1}`}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      <button type="button" className="btn ghost" onClick={() => onChange([...lines, blankLine()])}>+ Add part line</button>
    </div>
  );
}

export function PartsListView({ lines }: { lines: WoPartLine[] }) {
  if (lines.length === 0) return <div className="muted">No parts on this order.</div>;
  return (
    <table className="grid-table plist-table">
      <thead><tr><th style={{ width: 40 }}>#</th><th>Part number</th><th>Description</th><th className="num">Qty</th><th>Notes</th></tr></thead>
      <tbody>{lines.map((l, i) => <tr key={l.id ?? i} className="static"><td className="mono">{i + 1}</td><td className="mono b">{l.partNumber}</td><td>{l.description}</td><td className="num mono">{l.quantity}</td><td>{l.notes}</td></tr>)}</tbody>
    </table>
  );
}

export const cleanLines = (lines: WoPartLine[]) => lines.filter((l) => l.partNumber.trim() || l.description?.trim())
  .map((l) => ({ partNumber: l.partNumber.trim(), description: l.description?.trim() || null, quantity: l.quantity, notes: l.notes?.trim() || null }));
