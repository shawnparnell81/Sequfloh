import { useCallback, useEffect, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { fmtYmd } from "../../lib/dates";
import { Hero } from "../../components/Hero";
import { Modal } from "../../components/Modal";
import { PrintButton } from "../../components/RecordBar";
import { SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

/** Shared building blocks for the quality system pages (CAPA, complaints, suppliers, SCARs ...). */

export type Field = {
  key: string; label: string; kind?: "text" | "long" | "date" | "number" | "select" | "bool";
  options?: string[]; labels?: Record<string, string>; hint?: string; wide?: boolean; mono?: boolean;
};

export type Column<T> = { label: string; cell: (row: T) => ReactNode; mono?: boolean; num?: boolean };

export function day(v?: string | null) { return v ? fmtYmd(v) : "—"; }
export function isLate(due?: string | null, done = false) { return !!due && !done && due < new Date().toISOString().slice(0, 10); }

const TONE: Record<string, string> = {
  Closed: "t-ok", Verified: "t-ok", Approved: "t-ok", Released: "t-ok", Done: "t-ok", Responded: "t-ok", Passed: "t-ok", Effective: "t-ok",
  Cancelled: "t-mute", Rejected: "t-mute", Retired: "t-mute", Obsolete: "t-mute",
  Escalated: "t-bad", Disqualified: "t-bad", Overdue: "t-bad", Failed: "t-bad", "Out of calibration": "t-bad", Quarantined: "t-bad",
  Conditional: "t-warn", Verifying: "t-warn", Investigating: "t-warn", "In review": "t-warn", Submitted: "t-warn",
};
export function Pill({ status }: { status: string }) {
  return <span className={`qms-pill ${TONE[status] ?? ""}`}>{status}</span>;
}

/** A module list: header, search, status filter, table, and a New button. */
export function QmsList<T extends { id: string }>({ title, kicker, endpoint, statuses, columns, newLabel, canNew, onNew, rowPath, extra, headerExtra }: {
  title: string; kicker?: string; endpoint: string; statuses: string[]; columns: Column<T>[];
  newLabel?: string; canNew?: boolean; onNew?: () => void; rowPath: (row: T) => string; extra?: ReactNode; headerExtra?: ReactNode;
}) {
  const navigate = useNavigate();
  const [rows, setRows] = useState<T[] | null>(null);
  const [q, setQ] = useState("");
  const [status, setStatus] = useState("open");
  const [error, setError] = useState("");
  const load = useCallback(() => {
    const p = new URLSearchParams();
    if (status) p.set("status", status);
    if (q.trim()) p.set("q", q.trim());
    api<T[]>(`${endpoint}?${p}`).then(setRows).catch((e) => setError(e.message));
  }, [endpoint, q, status]);
  useEffect(() => { const t = setTimeout(load, 200); return () => clearTimeout(t); }, [load]);
  return (
    <>
      <Hero compact title={title} kicker={kicker} actions={<><PrintButton />{canNew && onNew && <button className="btn primary" onClick={onNew}>{newLabel ?? "+ New"}</button>}{headerExtra}</>} />
      <section className="content">
        {error && <div className="error" onClick={() => setError("")}>{error}</div>}
        {extra}
        <div className="qms-toolbar no-print">
          <input type="search" placeholder="Search…" value={q} onChange={(e) => setQ(e.target.value)} aria-label="Search" />
          <select value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Status">
            <option value="open">Open</option>
            <option value="">All</option>
            {statuses.map((s) => <option key={s} value={s}>{s}</option>)}
          </select>
          {rows && <span className="muted">{rows.length} shown</span>}
        </div>
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="check" title={`Nothing here`} hint="Change the filter, or add a new record." />}
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr>{columns.map((c) => <th key={c.label} className={c.num ? "num" : undefined}>{c.label}</th>)}</tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} onClick={() => navigate(rowPath(r))}>
                {columns.map((c) => <td key={c.label} className={[c.mono ? "mono" : "", c.num ? "num" : ""].join(" ").trim() || undefined}>{c.cell(r)}</td>)}
              </tr>
            ))}</tbody>
          </table>
        )}
      </section>
    </>
  );
}

/** Read-only property list for a record. */
export function Props({ fields, value }: { fields: Field[]; value: Record<string, unknown> }) {
  return (
    <dl className="props">
      {fields.map((f) => {
        const v = value[f.key];
        let shown: ReactNode = v === null || v === undefined || v === "" ? "—" : String(v);
        if (f.kind === "date" && typeof v === "string") shown = day(v);
        if (f.kind === "bool") shown = v ? "Yes" : "No";
        return [<dt key={f.key + "t"}>{f.label}</dt>, <dd key={f.key + "d"} className={[f.kind === "long" ? "pre" : "", f.mono ? "mono" : ""].join(" ").trim() || undefined}>{shown}</dd>];
      })}
    </dl>
  );
}

/** Editable fields, two columns, long text across. */
export function FieldsForm({ fields, value, onChange }: { fields: Field[]; value: Record<string, unknown>; onChange: (v: Record<string, unknown>) => void }) {
  const set = (k: string, v: unknown) => onChange({ ...value, [k]: v });
  return (
    <div className="fields two">
      {fields.map((f) => {
        const v = value[f.key];
        const label = <>{f.label}{f.hint && <small> {f.hint}</small>}</>;
        const cls = f.kind === "long" || f.wide ? "span2" : undefined;
        if (f.kind === "bool") return <label key={f.key} className="check"><input type="checkbox" checked={!!v} onChange={(e) => set(f.key, e.target.checked)} /> {f.label}</label>;
        if (f.kind === "select") return <label key={f.key} className={cls}>{label}<select value={(v as string) ?? ""} onChange={(e) => set(f.key, e.target.value || null)}><option value="">—</option>{f.options?.map((o) => <option key={o} value={o}>{f.labels?.[o] ?? o}</option>)}</select></label>;
        if (f.kind === "long") return <label key={f.key} className={cls}>{label}<textarea rows={3} value={(v as string) ?? ""} onChange={(e) => set(f.key, e.target.value)} /></label>;
        const type = f.kind === "date" ? "date" : f.kind === "number" ? "number" : "text";
        return <label key={f.key} className={cls}>{label}<input type={type} className={f.mono ? "mono" : undefined} value={(v as string | number) ?? ""}
          onChange={(e) => set(f.key, f.kind === "number" ? (e.target.value === "" ? null : Number(e.target.value)) : e.target.value)} /></label>;
      })}
    </div>
  );
}

/** Workflow buttons for the moves this record may make. Asks for a reason when the move needs one. */
export function Moves({ next, needsReason = [], onMove, disabled }: { next: string[]; needsReason?: string[]; onMove: (to: string, reason?: string) => Promise<void>; disabled?: boolean }) {
  const [asking, setAsking] = useState<string | null>(null);
  const [reason, setReason] = useState("");
  if (next.length === 0) return null;
  return (
    <div className="qms-moves no-print" role="group" aria-label="Move to">
      <span className="muted">Move to</span>
      {next.map((n) => <button key={n} className="btn" disabled={disabled} onClick={() => needsReason.includes(n) ? setAsking(n) : onMove(n)}>{n}</button>)}
      {asking && (
        <Modal title={`Move to ${asking}`} onClose={() => setAsking(null)}
          actions={<button className="rb primary" disabled={!reason.trim()} onClick={async () => { await onMove(asking, reason.trim()); setAsking(null); setReason(""); }}>Move</button>}>
          <div className="fields"><label>Reason<textarea rows={3} autoFocus value={reason} onChange={(e) => setReason(e.target.value)} /></label></div>
        </Modal>
      )}
    </div>
  );
}

/** Cleans a form value before sending: blank strings become null. */
export function body(v: Record<string, unknown>) {
  const out: Record<string, unknown> = {};
  for (const [k, x] of Object.entries(v)) out[k] = typeof x === "string" && x.trim() === "" ? null : x;
  return out;
}
