import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { FORM_KINDS, byCategory, kindLabel, reorder, type FormRow } from "../../lib/forms";
import { typeBadge } from "../../lib/files";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { FormsFrame } from "./FormsFrame";
import { useImportsOn } from "../../lib/imports";
import { SkeletonRows } from "../../components/Skeleton";

/** The blank forms library: the company's blanks grouped by its own categories, drag to reorder, add, import and export packages. */
export function FormsLibrary() {
  const { can } = useAuth();
  const importsOn = useImportsOn();
  const navigate = useNavigate();
  const manage = can("forms.manage");
  const [rows, setRows] = useState<FormRow[] | null>(null);
  const [kind, setKind] = useState("");
  const [q, setQ] = useState("");
  const [retired, setRetired] = useState(false);
  const [adding, setAdding] = useState(false);
  const [importing, setImporting] = useState(false);
  const [dragId, setDragId] = useState<string | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => api<FormRow[]>(`/api/forms?kind=${kind}&q=${encodeURIComponent(q)}&retired=${retired}`).then(setRows).catch((e) => setError(e.message)), [kind, q, retired]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);

  const dropOn = (target: string) => {
    if (!rows || !dragId) return;
    const ids = reorder(rows.map((r) => r.id), dragId, target);
    setRows(ids.map((id) => rows.find((r) => r.id === id)!));
    api("/api/forms/order", { method: "PUT", body: ids }).catch((e) => setError(e.message));
  };
  const filters = !!(kind || q || retired);
  const totals = { all: rows?.length ?? 0, filled: rows?.reduce((n, r) => n + r.filledCount, 0) ?? 0 };

  return (
    <FormsFrame title="Forms Library" kicker={`${totals.all} blank${totals.all === 1 ? "" : "s"} · ${totals.filled} filled`}
      actions={manage && <button className="btn primary" onClick={() => setAdding(true)}>+ Add blank form</button>}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search narrow" placeholder="Search forms" title="Search title, category and description" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="chips-filter">
          <button className={kind === "" ? "on" : ""} onClick={() => setKind("")}>All</button>
          {FORM_KINDS.map(([k, l]) => <button key={k} className={kind === k ? "on" : ""} onClick={() => setKind(k)}>{l}</button>)}
        </div>
        <label className="inline-check"><input type="checkbox" checked={retired} onChange={(e) => setRetired(e.target.checked)} /> Show retired</label>
        <span className="spacer" />        {manage && importsOn && <button className="btn" onClick={() => setImporting(true)}>Import package</button>}
        {manage && <a className="btn" href="/api/forms/export">Export package</a>}<PrintButton />
      </div>

      {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && (
        <div className="drop-empty"><b>{filters ? "No blanks match" : "No blank forms yet"}</b>
          {manage && !filters && <span>Add a blank (Excel, Word, PDF or CSV) or import a forms package. File names stay exactly as they are.</span>}</div>
      )}

      {manage && !filters && rows && rows.length > 1 && <div className="muted small no-print drag-hint">Drag cards to reorder the library.</div>}
      {rows && byCategory(rows).map(([cat, list]) => (
        <section key={cat} className="form-group">
          <div className="fg-head"><h2>{cat}</h2><span>{list.length}</span></div>
          <div className="fsheet-grid">
            {list.map((r) => {
              const b = typeBadge(r.extension);
              return (
                <article key={r.id} className={`fsheet k-${r.kind}${r.isRetired ? " retired" : ""}${dragId === r.id ? " dragging" : ""}`}
                  draggable={manage && !filters} onDragStart={() => setDragId(r.id)} onDragEnd={() => setDragId(null)}
                  onDragOver={(e) => dragId && e.preventDefault()} onDrop={() => dropOn(r.id)}
                  onClick={() => navigate(`/forms/${r.id}`)}>
                  <div className="fsheet-fold" aria-hidden />
                  <div className="fsheet-top"><span className="fsheet-kind">{kindLabel(r.kind)}</span><span className={`ftype ${b.tone}`}>{b.label}</span></div>
                  <h3><Link to={`/forms/${r.id}`} onClick={(e) => e.stopPropagation()}>{r.title}</Link></h3>
                  <div className="fsheet-file mono">{r.fileName}</div>
                  <div className="fsheet-lines">{r.lines.length > 0 ? r.lines.map((l) => <span key={l} className="line-chip">{l}</span>) : r.kind !== "general" ? <span className="muted small">Not assigned to a product line</span> : null}</div>
                  <div className="fsheet-foot">
                    <span><b>{r.filledCount}</b> filled</span><span>v{r.version}</span>{r.isRetired && <span className="flag">Retired</span>}
                  </div>
                </article>
              );
            })}
          </div>
        </section>
      ))}
      {adding && <AddBlank onClose={() => setAdding(false)} onSaved={(id) => navigate(`/forms/${id}`)} />}
      {importing && <ImportPackage onClose={() => setImporting(false)} onDone={() => { setImporting(false); load(); }} />}
    </FormsFrame>
  );
}

function AddBlank({ onClose, onSaved }: { onClose: () => void; onSaved: (id: string) => void }) {
  const [f, setF] = useState({ title: "", kind: "general", category: "", description: "" });
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const send = async () => {
    setBusy(true);
    try {
      const fd = new FormData(); Object.entries(f).forEach(([k, v]) => fd.append(k, v)); fd.append("file", file!);
      onSaved((await upload<{ id: string }>("/api/forms", fd)).id);
    } catch (e) { setError((e as Error).message); setBusy(false); }
  };
  return (
    <Modal title="Add blank form" onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !file || !f.title.trim()} onClick={send}>{busy ? "Saving…" : "Add to library"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields two">
        <label className="span2">File <small>kept exactly as named</small><input type="file" accept=".xlsx,.xlsm,.xls,.docx,.doc,.pdf,.csv,.ods,.odt" onChange={(e) => { const x = e.target.files?.[0] ?? null; setFile(x); if (x && !f.title) setF({ ...f, title: x.name.replace(/\.[^.]+$/, "") }); }} /></label>
        <label>Title <small>what people see in the library</small><input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
        <label>For<select value={f.kind} onChange={(e) => setF({ ...f, kind: e.target.value })}>{FORM_KINDS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
        <label>Category <small>optional, your own grouping</small><input value={f.category} onChange={(e) => setF({ ...f, category: e.target.value })} /></label>
        <label>Description <small>optional</small><input value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      </div>
      <p className="muted">Validation and FAI forms are only assigned to product lines when someone assigns them.</p>
    </Modal>
  );
}

type ImportItem = { title: string; fileName: string; kind: string; outcome: string; message: string | null };
function ImportPackage({ onClose, onDone }: { onClose: () => void; onDone: () => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [items, setItems] = useState<ImportItem[] | null>(null);
  const [done, setDone] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const send = async (confirm: boolean) => {
    setBusy(true); setError("");
    try {
      const fd = new FormData(); fd.append("file", file!); fd.append("confirm", String(confirm));
      const r = await upload<{ created: number; items: ImportItem[] }>("/api/forms/import", fd);
      setItems(r.items); if (confirm) setDone(r.created);
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  const fresh = items?.filter((i) => i.outcome === "new").length ?? 0;
  return (
    <Modal title="Import forms package" wide onClose={done !== null ? onDone : onClose}
      actions={done !== null ? <button className="rb primary" onClick={onDone}>Done</button>
        : items ? <button className="rb primary" disabled={busy || fresh === 0} onClick={() => send(true)}>{busy ? "Importing…" : `Import ${fresh} blank${fresh === 1 ? "" : "s"}`}</button>
          : <button className="rb primary" disabled={busy || !file} onClick={() => send(false)}>{busy ? "Reading…" : "Preview"}</button>}>
      {error && <div className="error">{error}</div>}
      {!items && <div className="fields"><label>Package <small>a TORQ'D forms package, or any zip of blank forms</small><input type="file" accept=".zip" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
        <p className="muted">You'll see what's in it before anything is saved. Titles that already exist are skipped, never overwritten. Product-line assignments are never imported; you make those.</p></div>}
      {items && (
        <>
          {done !== null && <div className="ok-box">Imported {done} blank form{done === 1 ? "" : "s"}.</div>}
          <table className="grid-table compact">
            <thead><tr><th>Title</th><th>File</th><th>For</th><th>Result</th></tr></thead>
            <tbody>{items.map((i, n) => (
              <tr key={n} className="static"><td className="b">{i.title}</td><td className="mono small">{i.fileName}</td><td>{kindLabel(i.kind)}</td>
                <td>{i.outcome === "skip" ? <span className="flag">Skipped · {i.message}</span> : i.outcome === "created" ? <span className="state ok">Added</span> : <span className="state ok">Will be added</span>}</td></tr>))}</tbody>
          </table>
        </>
      )}
    </Modal>
  );
}
