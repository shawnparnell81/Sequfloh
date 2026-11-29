import type { ReactNode } from "react";
import { fmtDateTime, fmtDay } from "../../lib/dates";
import { COMPLETED_KEY, matches, rowsOf, showValue, type FieldDef, type FormDef, type Row, type SectionDef, type Signature, type TableDef } from "../../lib/builtForms";

export type SheetHeader = { documentId: string; rev: string; title: string; date: string | null; approvedBy: string };
type Values = Record<string, string | null>;
type Props = {
  def: FormDef; header: SheetHeader; values: Values; editable: boolean; onChange?: (key: string, value: string | null) => void;
  recordNo?: string; status?: string; meta?: ReactNode; signatures?: Signature[]; signSlot?: (key: string) => ReactNode;
  revisionHistory?: { rev: string; releasedAt: string; changeDescription: string; approvedByName: string }[];
  onAttach?: (key: string, file: File) => void; fileName?: (id: string) => string | undefined; fileHref?: (id: string) => string;
};

/** The controlled document: header (Document ID | Rev | Title | Date | Approved By, Page X of Y), numbered sections, tables and signatures. */
export function FormSheet(p: Props) {
  const { def, header, values } = p;
  const visibleSections = def.sections.filter((s) => !s.parent && matches(s.visibleWhen, values));
  return (
    <article className={`fsheet${def.page?.orientation === "landscape" ? " landscape" : ""}`}>
      <table className="sheet-frame"><thead><tr><td>
        <div className="hdr">
          <div className="row1">
            <div className="title">{header.documentId} – {header.title}</div>
          </div>
          <div className="meta">
            <div><span>Document ID:</span> {header.documentId}</div>
            <div><span>Rev:</span> {header.rev}</div>
            <div><span>Title:</span> {header.title}</div>
            <div><span>Date:</span> {header.date ? fmtDay(header.date) : ""}</div>
            <div><span>Approved By:</span> {header.approvedBy}</div>
          </div>
        </div>
        {(p.recordNo || p.meta) && <div className="rec">{p.recordNo && <span>Record No. <b>{p.recordNo}</b></span>}{p.status && <span>Status <b>{p.status}</b></span>}{p.meta}</div>}
      </td></tr></thead>
      <tbody><tr><td>
        {visibleSections.map((s, i) => <SectionBlock key={s.key} s={s} n={`${i + 1}.0`} {...p} />)}
        {p.recordNo && !def.signatures.some((g) => g.required !== false) && <CompletedBy {...p} />}
        {p.revisionHistory && p.revisionHistory.length > 0 && (
          <section className="sh-section keep">
            <h3>Revision History</h3>
            <table className="t"><thead><tr><th>Rev</th><th>Date</th><th>Description of Change</th><th>Authorized By</th></tr></thead>
              <tbody>{p.revisionHistory.map((r) => <tr key={r.rev}><td>{r.rev}</td><td>{fmtDay(r.releasedAt)}</td><td>{r.changeDescription}</td><td>{r.approvedByName}</td></tr>)}</tbody></table>
          </section>
        )}
        <div className="foot"><span>Controlled copy when viewed in TORQ'D. Printed copies are uncontrolled.</span><span>{header.documentId} Rev {header.rev}{p.recordNo ? ` · ${p.recordNo}` : ""}</span></div>
      </td></tr></tbody></table>
    </article>
  );
}

function SectionBlock(p: Props & { s: SectionDef; n: string }) {
  const { def, s, values } = p;
  const fields = def.fields.filter((f) => f.section === s.key);
  const tables = def.tables.filter((t) => t.section === s.key && matches(t.visibleWhen, values));
  const signs = def.signatures.filter((g) => g.section === s.key).sort((a, b) => (a.order ?? 0) - (b.order ?? 0));
  const children = def.sections.filter((c) => c.parent === s.key && matches(c.visibleWhen, values));
  const cols = Math.min(Math.max(s.columns ?? 2, 1), 4);
  return (
    <section className={`sh-section${s.style ? ` st-${s.style}` : ""}`}>
      <h3>{p.n} {s.title}</h3>
      {s.instructions && <p className="note">{s.instructions}</p>}
      {s.repeatable ? <Repeat {...p} fields={fields} cols={cols} /> : <FieldGrid {...p} fields={fields} cols={cols} values={values} onChange={p.onChange} />}
      {tables.map((t) => <TableBlock key={t.key} t={t} {...p} />)}
      {signs.length > 0 && (
        <div className="sig">{signs.map((g) => {
          const done = p.signatures?.find((x) => x.blockKey === g.key);
          return (
            <div key={g.key}>
              <div className="role">{g.label}{g.required !== false && !done ? " *" : ""}</div>
              {done ? <><div className="name">{done.signedByName}</div><div className="m">Meaning: {done.meaning} · {fmtDateTime(done.signedAt)}</div></>
                : <><div className="name">&nbsp;</div><div className="m">Meaning: {g.meaning}</div>{p.signSlot?.(g.key)}</>}
            </div>);
        })}</div>
      )}
      {children.map((c, i) => <SectionBlock key={c.key} {...p} s={c} n={`${p.n.replace(/\.0$/, "")}.${i + 1}`} />)}
    </section>
  );
}

/** A form with no required signature lines is signed off once, by the person who did the work, as completed. */
function CompletedBy(p: Props) {
  const done = p.signatures?.find((x) => x.blockKey === COMPLETED_KEY);
  return (
    <section className="sh-section keep completed-by">
      <h3>Completion</h3>
      <div className="sig">
        <div>
          <div className="role">Completed by{done ? "" : " *"}</div>
          {done ? <><div className="name">{done.signedByName}</div><div className="m">Meaning: {done.meaning} · {fmtDateTime(done.signedAt)}</div></>
            : <><div className="name">&nbsp;</div><div className="m">Meaning: Completed</div>{p.signSlot?.(COMPLETED_KEY)}</>}
        </div>
      </div>
    </section>
  );
}

function FieldGrid(p: Props & { fields: FieldDef[]; cols: number; values: Values; onChange?: (k: string, v: string | null) => void }) {
  const shown = p.fields.filter((f) => matches(f.visibleWhen, p.values));
  if (!shown.length) return null;
  return (
    <div className="fields-grid" style={{ gridTemplateColumns: `repeat(12, 1fr)` }}>
      {shown.map((f) => {
        const span = f.type === "instruction" || f.type === "longtext" ? 12 : Math.min(12, f.width ?? Math.round(12 / p.cols));
        if (f.type === "instruction") return <div key={f.key} className="instr" style={{ gridColumn: `span 12` }}>{f.help}</div>;
        const req = f.required || (f.requiredWhen && matches(f.requiredWhen, p.values));
        return (
          <div key={f.key} className={`fcell${f.type === "calc" ? " calc" : ""}`} style={{ gridColumn: `span ${span}` }}>
            <label>{f.label}{req ? " *" : ""}{f.unit ? ` (${f.unit})` : ""}</label>
            <Input f={f} v={p.values[f.key] ?? null} editable={p.editable && f.type !== "calc"} onChange={(v) => p.onChange?.(f.key, v)}
              onAttach={p.onAttach && ((file) => p.onAttach!(f.key, file))} fileName={p.fileName} fileHref={p.fileHref} />
            {f.help && p.editable && <small className="help">{f.help}</small>}
          </div>
        );
      })}
    </div>
  );
}

function Repeat(p: Props & { s: SectionDef; fields: FieldDef[]; cols: number }) {
  const { s } = p;
  const items = rowsOf(p.values[s.key]);
  const put = (list: Row[]) => p.onChange?.(s.key, JSON.stringify(list));
  return (
    <div className="repeat">
      {items.map((it, i) => (
        <div key={i} className="repeat-item">
          <div className="repeat-head">{s.repeatLabel ?? "Entry"} {i + 1}{p.editable && <button className="mini danger no-print" onClick={() => put(items.filter((_, k) => k !== i))}>Remove</button>}</div>
          <FieldGrid {...p} values={{ ...p.values, ...it }} onChange={(k, v) => put(items.map((x, j) => (j === i ? { ...x, [k]: v } : x)))} />
        </div>
      ))}
      {p.editable && <button className="mini no-print" onClick={() => put([...items, {}])}>+ Add {(s.repeatLabel ?? "entry").toLowerCase()}</button>}
      {!items.length && !p.editable && <div className="muted small">None.</div>}
    </div>
  );
}

function total(rows: Row[], col: string, fn: string): string {
  const nums = rows.map((r) => Number(r[col])).filter((n, i) => rows[i][col] != null && rows[i][col] !== "" && !Number.isNaN(n));
  if (fn === "count") return String(rows.filter((r) => r[col] != null && r[col] !== "").length);
  if (!nums.length) return "";
  const sum = nums.reduce((a, b) => a + b, 0);
  const r = fn === "sum" ? sum : fn === "average" ? sum / nums.length : fn === "min" ? Math.min(...nums) : fn === "max" ? Math.max(...nums) : fn === "range" ? Math.max(...nums) - Math.min(...nums)
    : fn === "stdev" ? (nums.length < 2 ? NaN : Math.sqrt(nums.reduce((a, b) => a + (b - sum / nums.length) ** 2, 0) / (nums.length - 1))) : NaN;
  return Number.isNaN(r) ? "" : String(Math.round(r * 1e6) / 1e6);
}

function TableBlock(p: Props & { t: TableDef }) {
  const { t } = p;
  const stored = rowsOf(p.values[t.key]);
  const fixed = t.fixedRows ?? null;
  const rows: Row[] = fixed ? fixed.map((_, i) => stored[i] ?? {}) : stored.length ? stored : Array.from({ length: Math.max(t.minRows ?? 0, p.editable ? 1 : 0) }, () => ({}));
  const put = (list: Row[]) => p.onChange?.(t.key, JSON.stringify(list));
  const set = (i: number, k: string, v: string | null) => put(rows.map((r, j) => (j === i ? { ...r, [k]: v } : r)));
  return (
    <div className="tblock">
      {t.title && <div className="tblock-title">{t.title}</div>}
      {t.instructions && <p className="note">{t.instructions}</p>}
      <table className="t">
        <thead>
          {t.headerGroups && t.headerGroups.length > 0 && <tr>{fixed && <th />}{t.headerGroups.map((g, i) => <th key={i} colSpan={g.span} className="grp">{g.label}</th>)}{p.editable && !fixed && <th />}</tr>}
          <tr>{fixed && <th />}{t.columns.map((c) => <th key={c.key}>{c.label}{c.required ? " *" : ""}{c.unit ? ` (${c.unit})` : ""}</th>)}{p.editable && !fixed && <th className="no-print" />}</tr>
        </thead>
        <tbody>{rows.map((r, i) => (
          <tr key={i}>
            {fixed && <td className="rowlabel">{fixed[i]}</td>}
            {t.columns.map((c) => <td key={c.key} className={c.type === "calc" ? "calc" : ""}>
              <Input f={c} v={r[c.key] ?? null} editable={p.editable && c.type !== "calc"} compact onChange={(v) => set(i, c.key, v)} />
            </td>)}
            {p.editable && !fixed && <td className="no-print"><button className="mini danger" title="Remove row" onClick={() => put(rows.filter((_, k) => k !== i))}>×</button></td>}
          </tr>))}
        </tbody>
        {t.totals && t.totals.length > 0 && (
          <tfoot><tr>{fixed && <td />}{t.columns.map((c) => { const tt = t.totals!.find((x) => x.column === c.key); return <td key={c.key} className="tot">{tt ? <><small>{tt.label ?? tt.function}</small> {total(rows, c.key, tt.function)}</> : null}</td>; })}{p.editable && !fixed && <td className="no-print" />}</tr></tfoot>
        )}
      </table>
      {p.editable && !fixed && <button className="mini no-print" onClick={() => put([...rows, {}])}>+ Row</button>}
    </div>
  );
}

function Input({ f, v, editable, onChange, compact, onAttach, fileName, fileHref }: { f: FieldDef; v: string | null; editable: boolean; onChange: (v: string | null) => void; compact?: boolean; onAttach?: (file: File) => void; fileName?: (id: string) => string | undefined; fileHref?: (id: string) => string }) {
  const set = (x: string) => onChange(x === "" ? null : x);
  if (!editable) {
    if ((f.type === "attachment" || f.type === "photo") && v) {
      let ids: string[] = []; try { ids = JSON.parse(v); } catch { /* shown as text */ }
      return <div className="v">{ids.map((id) => <div key={id}>{fileHref ? <a href={fileHref(id)}>{fileName?.(id) ?? "File"}</a> : fileName?.(id) ?? "File"}</div>)}</div>;
    }
    const shown = showValue(f, v);
    if (f.type === "passfail" && v) return <span className={`pf ${v === "pass" ? "p" : v === "fail" ? "f" : ""}`}>{shown}</span>;
    if (f.type === "calc" && f.resultLabels && v) return <span className={`pf ${v === f.resultLabels[0] ? "p" : "f"}`}>{v}</span>;
    return <div className="v">{shown || (compact ? "" : "\u00a0")}</div>;
  }
  switch (f.type) {
    case "longtext": return <textarea rows={3} value={v ?? ""} onChange={(e) => set(e.target.value)} />;
    case "number": case "integer": case "measurement": case "currency": case "percent":
      return <input inputMode="decimal" value={v ?? ""} onChange={(e) => set(e.target.value)} />;
    case "date": return <input type="date" className={v ? undefined : "blank"} value={v ?? ""} onChange={(e) => set(e.target.value)} />;
    case "time": return <input type="time" className={v ? undefined : "blank"} value={v ?? ""} onChange={(e) => set(e.target.value)} />;
    case "datetime": return <input type="datetime-local" className={v ? undefined : "blank"} value={v ? toLocal(v) : ""} onChange={(e) => onChange(e.target.value ? new Date(e.target.value).toISOString() : null)} />;
    case "boolean": return <div className="choice-row">{[["true", "Yes"], ["false", "No"]].map(([k, l]) => <label key={k}><input type="radio" checked={v === k} onChange={() => onChange(k)} /> {l}</label>)}{v && <button className="linkish no-print" onClick={() => onChange(null)}>clear</button>}</div>;
    case "passfail": return <div className="pf-pick">{[["pass", "PASS"], ["fail", "FAIL"], ["na", "N/A"]].map(([k, l]) => <button key={k} type="button" className={v === k ? `on ${k}` : ""} onClick={() => onChange(v === k ? null : k)}>{l}</button>)}</div>;
    case "choice": return <select value={v ?? ""} onChange={(e) => set(e.target.value)}><option value="" />{(f.options ?? []).map((o) => <option key={o}>{o}</option>)}</select>;
    case "radio": return <div className="choice-row">{(f.options ?? []).map((o) => <label key={o}><input type="radio" checked={v === o} onChange={() => onChange(o)} /> {o}</label>)}</div>;
    case "multichoice": {
      let picked: string[] = []; try { picked = v ? JSON.parse(v) : []; } catch { picked = []; }
      return <div className="choice-row">{(f.options ?? []).map((o) => <label key={o}><input type="checkbox" checked={picked.includes(o)} onChange={(e) => { const n = e.target.checked ? [...picked, o] : picked.filter((x) => x !== o); onChange(n.length ? JSON.stringify(n) : null); }} /> {o}</label>)}</div>;
    }
    case "attachment": case "photo": {
      let ids: string[] = []; try { ids = v ? JSON.parse(v) : []; } catch { ids = []; }
      return <div className="files-cell">
        {ids.map((id) => <div key={id}>{fileHref ? <a href={fileHref(id)}>{fileName?.(id) ?? "File"}</a> : fileName?.(id) ?? "File"} <button className="mini danger" onClick={() => { const n = ids.filter((x) => x !== id); onChange(n.length ? JSON.stringify(n) : null); }}>×</button></div>)}
        {onAttach && <input type="file" accept={f.type === "photo" ? "image/*" : undefined} onChange={(e) => { const file = e.target.files?.[0]; if (file) onAttach(file); e.target.value = ""; }} />}
      </div>;
    }
    default: return <input value={v ?? ""} maxLength={f.maxLength ?? undefined} onChange={(e) => set(e.target.value)} />;
  }
}

function toLocal(iso: string) {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "";
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

