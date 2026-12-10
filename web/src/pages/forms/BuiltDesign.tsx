import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { fmtDay, fmtDateTime } from "../../lib/dates";
import { statusTone, type DesignDetail, type FormDef } from "../../lib/builtForms";
import { Modal } from "../../components/Modal";
import { FormsFrame } from "./FormsFrame";
import { BuiltDesigner } from "./BuiltDesigner";
import { FormSheet } from "./FormSheet";
import { ChangeHistory } from "../../components/ChangeHistory";
import { PrintButton } from "../../components/RecordBar";
import { Loading } from "../../components/Skeleton";

/** One built form: its controlled header, the designer, its released revisions and the records filled from it. */
export function BuiltDesign() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const manage = can("forms.manage");
  const [d, setD] = useState<DesignDetail | null>(null);
  const [def, setDef] = useState<FormDef | null>(null);
  const [dirty, setDirty] = useState(false);
  const [tab, setTab] = useState<"design" | "preview" | "records" | "revisions">("design");
  const [editing, setEditing] = useState(false);
  const [meta, setMeta] = useState({ title: "", documentId: "", category: "", description: "", recordPrefix: "" });
  const [releasing, setReleasing] = useState(false);
  const [starting, setStarting] = useState(false);
  const [error, setError] = useState("");
  const [note, setNote] = useState("");
  useTabTitle(d?.design.title);
  const load = useCallback(() => api<DesignDetail>(`/api/forms/built/${id}`).then((x) => { setD(x); setDef(x.definition); setDirty(false); }).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => { e.preventDefault(); };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);
  if (!d || !def) return <FormsFrame title="Built forms">{error ? <div className="error">{error}</div> : <Loading label="Opening…" />}</FormsFrame>;
  const x = d.design;
  const retired = x.status === "Retired";

  const saveDef = async () => {
    try { const r = await api<{ definition: FormDef }>(`/api/forms/built/${x.id}/definition`, { method: "PUT", body: { definition: def } }); setDef(r.definition); setDirty(false); setError(""); setNote("Saved."); await load(); }
    catch (e) { setError((e as Error).message); }
  };
  const saveMeta = async () => {
    try {
      await api(`/api/forms/built/${x.id}`, { method: "PUT", body: { title: meta.title, documentId: meta.documentId || null, category: meta.category || null, description: meta.description || null, recordPrefix: meta.recordPrefix || null } });
      setEditing(false); setError(""); await load();
    } catch (e) { setError((e as Error).message); }
  };
  const act = async (path: string, method = "POST") => {
    try { await api(`/api/forms/built/${x.id}${path}`, { method }); if (method === "DELETE") navigate("/forms/built"); else await load(); }
    catch (e) { setError((e as Error).message); }
  };

  return (
    <FormsFrame title="Built forms">
      <nav className="crumbs no-print"><Link to="/forms/built">Built forms</Link><span><i>/</i><a>{x.title}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {note && <div className="note-ok" onClick={() => setNote("")}>{note}</div>}
      <article className="record form-record">
        <div className="record-head">
          <div>
            <div className="record-kind">Built form · <span className={`tag t-${statusTone(x.status)}`}>{x.status}</span>{d.draftChanged && x.currentVersion > 0 && <span className="tag t-warn"> Unreleased changes</span>}</div>
            <h1 className="record-title">{x.documentId ? `${x.documentId} – ` : ""}{x.title}</h1>
            <div className="record-sub">{x.rev ? <>Rev {x.rev} · released {fmtDay(x.releasedAt!)}{x.approvedByName && ` · approved by ${x.approvedByName}`}</> : "Not released yet"}</div>
          </div>
          <div className="file-actions no-print">
            {can("forms.fill") && x.status === "Released" && <button className="btn primary" onClick={() => setStarting(true)}>Fill a new record</button>}
            {manage && !retired && <button className="btn" onClick={() => setReleasing(true)} disabled={dirty}>{x.currentVersion ? "Release again" : "Release"}</button>}
            {manage && !editing && <button className="btn" onClick={() => { setMeta({ title: x.title, documentId: x.documentId ?? "", category: x.category ?? "", description: x.description ?? "", recordPrefix: x.recordPrefix ?? "" }); setEditing(true); }}>Edit details</button>}
            {manage && (retired ? <button className="btn" onClick={() => act("/restore")}>Restore</button> : <button className="btn" onClick={() => act("/retire")}>Retire</button>)}
            <PrintButton />
            {manage && x.entries === 0 && <button className="btn danger" onClick={() => confirm(`Delete ${x.title}? This can't be undone.`) && act("", "DELETE")}>Delete</button>}
          </div>
        </div>
        {editing ? (
          <div className="fields two">
            <label>Title<input value={meta.title} onChange={(e) => setMeta({ ...meta, title: e.target.value })} /></label>
            <label>Document ID<input className="mono" value={meta.documentId} onChange={(e) => setMeta({ ...meta, documentId: e.target.value })} /></label>
            <label>Category<input value={meta.category} onChange={(e) => setMeta({ ...meta, category: e.target.value })} /></label>
            <label>Record number prefix<input className="mono" value={meta.recordPrefix} onChange={(e) => setMeta({ ...meta, recordPrefix: e.target.value })} /></label>
            <label className="span2">Description<input value={meta.description} onChange={(e) => setMeta({ ...meta, description: e.target.value })} /></label>
            <div className="span2"><button className="btn primary" onClick={saveMeta}>Save details</button> <button className="btn" onClick={() => setEditing(false)}>Cancel</button></div>
          </div>
        ) : (
          <dl className="props">
            <dt>Document ID</dt><dd className="mono">{x.documentId ?? "—"}</dd>
            <dt>Category</dt><dd>{x.category ?? "—"}</dd>
            <dt>Record numbers</dt><dd className="mono">{(x.recordPrefix ?? x.documentId ?? "REC")}-{new Date().getFullYear()}-001, …</dd>
            <dt>Description</dt><dd>{x.description ?? "—"}</dd>
            {x.libraryKey && <><dt>Started from</dt><dd>Built-in template <span className="mono">{x.libraryKey}</span></dd></>}
            <dt>Last change</dt><dd>{fmtDateTime(x.updatedAt)}{x.updatedByName && ` · ${x.updatedByName}`}</dd>
          </dl>
        )}
      </article>

      <div className="tabs-row no-print">
        <button className={tab === "design" ? "on" : ""} onClick={() => setTab("design")}>Design</button>
        <button className={tab === "preview" ? "on" : ""} onClick={() => setTab("preview")}>Preview</button>
        <button className={tab === "records" ? "on" : ""} onClick={() => setTab("records")}>Records <span className="count">{d.entries.length}</span></button>
        <button className={tab === "revisions" ? "on" : ""} onClick={() => setTab("revisions")}>Revision history <span className="count">{d.versions.length}</span></button>
        <span className="spacer" />
        {tab === "design" && manage && !retired && <>
          {dirty && <span className="muted small">Unsaved changes</span>}
          <button className="btn" disabled={!dirty} onClick={() => { setDef(d.definition); setDirty(false); }}>Undo changes</button>
          <button className="btn primary" disabled={!dirty} onClick={saveDef}>Save design</button>
        </>}
      </div>

      {tab === "design" && <BuiltDesigner def={def} readOnly={!manage || retired} onChange={(n) => { setDef(n); setDirty(true); }} />}
      {tab === "preview" && <><p className="muted small no-print">How the form reads with what's in the designer now{dirty ? " (including unsaved changes)" : ""}. Try it out here; nothing typed in the preview is kept.</p>
        <Preview def={def} header={{ documentId: x.documentId ?? "", rev: x.rev ?? "", title: x.title, date: x.releasedAt, approvedBy: x.approvedByName ?? "" }} /></>}
      {tab === "records" && (d.entries.length === 0 ? <div className="muted">No records yet.</div> : (<>
        <div className="pm-tools no-print"><span className="spacer" /><a className="btn" href={`/api/forms/built/${x.id}/xlsx`}>Export all records to Excel</a></div>
        <table className="grid-table">
          <thead><tr><th>Record</th><th>Reference</th><th>Rev</th><th>Status</th><th>Work order</th><th>Part</th><th>Last saved</th></tr></thead>
          <tbody>{d.entries.map((e) => (
            <tr key={e.id} onClick={() => navigate(`/forms/records/${e.id}`)}>
              <td className="mono b"><Link to={`/forms/records/${e.id}`}>{e.recordNo}</Link></td><td>{e.reference ?? "—"}</td><td className="mono">{e.rev}</td>
              <td><span className={`tag t-${statusTone(e.status)}`}>{e.status}</span></td><td className="mono">{e.workOrder ?? "—"}</td><td className="mono">{e.part ?? "—"}</td>
              <td>{fmtDateTime(e.updatedAt)}{e.updatedByName && ` · ${e.updatedByName}`}</td>
            </tr>))}</tbody>
        </table></>))}
      {tab === "revisions" && (d.versions.length === 0 ? <div className="muted">Not released yet.</div> : (
        <table className="grid-table">
          <thead><tr><th>Rev</th><th>Date</th><th>Description of Change</th><th>Authorized By</th></tr></thead>
          <tbody>{d.versions.map((v) => <tr key={v.number} className="static"><td className="mono b">{v.rev}</td><td>{fmtDay(v.releasedAt)}</td><td>{v.changeDescription}</td><td>{v.approvedByName}</td></tr>)}</tbody>
        </table>))}

      {starting && <StartRecord id={x.id} onClose={() => setStarting(false)} onMade={(eid) => navigate(`/forms/records/${eid}`)} />}
      {releasing && <ReleaseDialog id={x.id} first={!x.currentVersion} onClose={() => setReleasing(false)} onDone={async () => { setReleasing(false); setNote("Released."); await load(); }} />}
      <ChangeHistory type="form-design" id={x.id} />
    </FormsFrame>
  );
}

type Pick = { id: string; label: string };
/** Start a record: optionally from a work order, a part or a drawing, so the fields set to "Fill from" start filled in. */
function StartRecord({ id, onClose, onMade }: { id: string; onClose: () => void; onMade: (id: string) => void }) {
  const [orders, setOrders] = useState<{ id: string; number: string; title: string }[]>([]);
  const [wo, setWo] = useState("");
  const [reference, setReference] = useState("");
  const [part, setPart] = useState<Pick | null>(null);
  const [drawing, setDrawing] = useState<Pick | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { api<{ id: string; number: string; title: string }[]>("/api/wo?status=open").then(setOrders).catch(() => setOrders([])); }, []);
  return (
    <Modal title="Fill a new record" onClose={onClose}
      actions={<button className="rb primary" disabled={busy} onClick={async () => {
        setBusy(true);
        try { const r = await api<{ id: string }>(`/api/forms/built/${id}/entries`, { method: "POST", body: { workOrderId: wo || null, partId: part?.id ?? null, drawingId: drawing?.id ?? null, reference: reference.trim() || null } }); onMade(r.id); }
        catch (e) { setError((e as Error).message); setBusy(false); }
      }}>{busy ? "Starting…" : "Start"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Reference <small>optional — a lot, serial or date, typed by you</small><input value={reference} onChange={(e) => setReference(e.target.value)} autoFocus /></label>
        <label>Work order <small>optional</small><select value={wo} onChange={(e) => setWo(e.target.value)}><option value="">Not on a work order</option>{orders.map((o) => <option key={o.id} value={o.id}>{o.number} · {o.title}</option>)}</select></label>
        <Lookup label="Part" hint="optional — type a part number" url={(q) => `/api/eng/parts?q=${encodeURIComponent(q)}`} show={(r) => String(r.partNumber ?? "")} value={part} onPick={setPart} />
        <Lookup label="Drawing" hint="optional — type a drawing number" url={(q) => `/api/eng/drawings?q=${encodeURIComponent(q)}`} show={(r) => String(r.drawingNumber ?? "")} value={drawing} onPick={setDrawing} />
      </div>
      <p className="muted">Fields set to fill from a part, drawing or work order start with what TORQ'D holds for it. Anything TORQ'D doesn't hold stays blank.</p>
    </Modal>
  );
}

function Lookup({ label, hint, url, show, value, onPick }: { label: string; hint: string; url: (q: string) => string; show: (r: Record<string, unknown>) => string; value: Pick | null; onPick: (p: Pick | null) => void }) {
  const [q, setQ] = useState(value?.label ?? "");
  const [hits, setHits] = useState<Pick[]>([]);
  useEffect(() => {
    if (!q.trim() || q === value?.label) { setHits([]); return; }
    const t = setTimeout(() => api<Record<string, unknown>[] | { rows?: Record<string, unknown>[] }>(url(q.trim())).then((r) => {
      const list = Array.isArray(r) ? r : r.rows ?? [];
      setHits(list.slice(0, 8).map((x) => ({ id: String(x.id), label: show(x) })));
    }).catch(() => setHits([])), 200);
    return () => clearTimeout(t);
  }, [q]); // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <label className="lookup">{label} <small>{hint}</small>
      <input className="mono" value={q} onChange={(e) => { setQ(e.target.value); if (value) onPick(null); }} />
      {hits.length > 0 && <div className="lookup-hits">{hits.map((h) => <button key={h.id} type="button" onClick={() => { onPick(h); setQ(h.label); setHits([]); }}>{h.label}</button>)}</div>}
      {value && <small className="ok">Picked {value.label}</small>}
    </label>
  );
}

function Preview({ def, header }: { def: FormDef; header: { documentId: string; rev: string; title: string; date: string | null; approvedBy: string } }) {
  const [values, setValues] = useState<Record<string, string | null>>({});
  return <FormSheet def={def} header={header} values={values} editable onChange={(k, v) => setValues((c) => ({ ...c, [k]: v }))} />;
}

function ReleaseDialog({ id, first, onClose, onDone }: { id: string; first: boolean; onClose: () => void; onDone: () => void }) {
  const [f, setF] = useState({ rev: "", changeDescription: first ? "Initial release" : "", password: "" });
  const [check, setCheck] = useState<{ problems: string[] } | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    const t = setTimeout(() => api<{ problems: string[] }>(`/api/forms/built/${id}/check?rev=${encodeURIComponent(f.rev)}`).then(setCheck).catch(() => setCheck(null)), 200);
    return () => clearTimeout(t);
  }, [id, f.rev]);
  return (
    <Modal title={first ? "Release this form" : "Release the changes"} onClose={onClose}
      actions={<button className="rb primary" disabled={!f.password || !f.rev.trim()} onClick={async () => {
        try { await api(`/api/forms/built/${id}/release`, { method: "POST", body: f }); onDone(); } catch (e) { setError((e as Error).message); }
      }}>Sign and release</button>}>
      {error && <div className="error">{error}</div>}
      {check && check.problems.length > 0 && <ul className="check-list bad">{check.problems.map((p) => <li key={p}>{p}</li>)}</ul>}
      <div className="fields">
        <label>Revision <small>you choose it; keep the same letter unless the document's structure changed</small><input className="mono" value={f.rev} onChange={(e) => setF({ ...f, rev: e.target.value.toUpperCase() })} autoFocus /></label>
        <label>Description of change <small>goes in the revision history</small><input value={f.changeDescription} onChange={(e) => setF({ ...f, changeDescription: e.target.value })} /></label>
        <label>Your password <small>you sign as Approved By</small><input type="password" autoComplete="current-password" value={f.password} onChange={(e) => setF({ ...f, password: e.target.value })} /></label>
      </div>
      <p className="muted">Records already filled keep the revision they were started on. This revision letter belongs to the form only; it never changes any drawing.</p>
    </Modal>
  );
}
