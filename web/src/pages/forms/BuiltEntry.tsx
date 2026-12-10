import { useCallback, useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, ApiError, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { fmtDateTime } from "../../lib/dates";
import { COMPLETED_BLOCK, COMPLETED_KEY, statusTone, type EntryDetail } from "../../lib/builtForms";
import { FormsFrame } from "./FormsFrame";
import { FormSheet } from "./FormSheet";
import { Modal } from "../../components/Modal";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";

type Values = Record<string, string | null>;

/** Filling a record from a built form: the controlled sheet with inputs, calculated values worked out as you type, drafts, submit and reopen. */
export function BuiltEntry() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<EntryDetail | null>(null);
  const [values, setValues] = useState<Values>({});
  const [reference, setReference] = useState("");
  const [dirty, setDirty] = useState(false);
  const [problem, setProblem] = useState("");
  const [error, setError] = useState("");
  const [stale, setStale] = useState(false);
  const [note, setNote] = useState("");
  const [files, setFiles] = useState<{ id: string; name: string }[]>([]);
  const [signing, setSigning] = useState<string | null>(null);
  const seq = useRef(0);
  useTabTitle(d?.entry.recordNo);
  const take = (x: EntryDetail & { files?: { id: string; name: string }[] }) => { setD(x); setValues(x.values); setReference(x.entry.reference ?? ""); setFiles(x.files ?? []); setDirty(false); setProblem(""); setStale(false); };
  const load = useCallback(() => api<EntryDetail>(`/api/forms/built/entries/${id}`).then(take).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  const draft = d?.entry.status === "Draft";
  const editable = !!draft && can("forms.fill");

  // Work out calculated values on the server (the same rules as saving), a moment after typing stops.
  useEffect(() => {
    if (!dirty || !d) return;
    const n = ++seq.current;
    const t = setTimeout(async () => {
      try {
        const r = await api<{ values: Values | null; error: string | null }>(`/api/forms/built/entries/${id}/compute`, { method: "POST", body: { values, reference } });
        if (n !== seq.current) return;
        setProblem(r.error ?? "");
        if (r.values) setValues((cur) => mergeCalcs(d, cur, r.values!));
      } catch { /* shown on save */ }
    }, 400);
    return () => clearTimeout(t);
  }, [values, dirty, d, id, reference]);
  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => { e.preventDefault(); };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  if (!d) return <FormsFrame title="Records">{error ? <div className="error">{error}</div> : <Loading label="Opening…" />}</FormsFrame>;
  const e = d.entry;
  const run = async (path: string, body?: unknown, method = "POST") => {
    try { const r = await api<EntryDetail>(`/api/forms/built/entries/${e.id}${path}`, { method, body }); take(r); setError(""); return true; }
    catch (x) {
      if (x instanceof ApiError && x.status === 409 && x.message === "Someone saved this form since you opened it. Reload to see their changes.") {
        setStale(true);
        setError(x.message);
        return false;
      }
      setError((x as Error).message);
      return false;
    }
  };
  const saveBody = { values, reference: reference || null, updatedAt: d.entry.updatedAt };
  const save = async () => { if (await run("", saveBody, "PUT")) setNote("Saved."); };
  const submit = async () => {
    if (dirty && !(await run("", saveBody, "PUT"))) return;
    if (await run("/submit")) setNote("Submitted.");
  };
  const attach = async (key: string, file: File) => {
    try {
      const fd = new FormData(); fd.append("file", file);
      const r = await upload<{ id: string; name: string }>(`/api/forms/built/entries/${e.id}/files`, fd);
      setFiles((f) => [...f, r]);
      let ids: string[] = []; try { ids = values[key] ? JSON.parse(values[key]!) : []; } catch { ids = []; }
      setValues({ ...values, [key]: JSON.stringify([...ids, r.id]) }); setDirty(true);
    } catch (x) { setError((x as Error).message); }
  };

  return (
    <FormsFrame title="Records">
      <nav className="crumbs no-print"><Link to="/forms/records">Records</Link><span><i>/</i><a>{e.recordNo}</a></span></nav>
      {error && <div className="error">{error}{stale && <button type="button" className="btn" style={{ marginLeft: "0.75rem" }} onClick={() => { setError(""); load(); }}>Reload</button>}</div>}
      {note && <div className="note-ok no-print" onClick={() => setNote("")}>{note}</div>}
      <div className="doc-bar no-print">
        <div className="crumbs-line"><b className="mono">{e.recordNo}</b> <span className={`tag t-${statusTone(e.status)}`}>{e.status}</span>
          {d.workOrder && <> · Work order <Link to={`/work-orders/${d.workOrder.id}`} className="mono">{d.workOrder.number}</Link></>}
          {d.part && <> · Part <span className="mono">{d.part.number}</span></>}
          {d.drawing && <> · Drawing <span className="mono">{d.drawing.number}</span></>}
          {dirty && <span className="muted small"> · Unsaved changes</span>}</div>
        {editable && <label className="ref">Reference <input value={reference} placeholder="optional" onChange={(x) => { setReference(x.target.value); setDirty(true); }} /></label>}
        {editable && <button className="btn" disabled={!dirty} onClick={save}>Save draft</button>}
        {editable && can("forms.fill") && <button className="btn primary" onClick={submit}>Submit</button>}
        {!draft && can("forms.signoff") && <button className="btn" onClick={() => confirm("Reopen this record? Its signatures are cleared and it goes back to Draft.") && run("/reopen")}>Reopen</button>}
        <button className="btn" onClick={() => window.print()} title="Prints with the controlled header and Page X of Y; choose Save as PDF to keep a PDF">Print / PDF</button>
        <a className="btn" href={`/api/forms/built/entries/${e.id}/xlsx`}>Excel</a>
        {draft && can("forms.delete") && <button className="btn danger" onClick={async () => { if (!confirm(`Delete ${e.recordNo}?`)) return; try { await api(`/api/forms/built/entries/${e.id}`, { method: "DELETE" }); navigate("/forms/records"); } catch (x) { setError((x as Error).message); } }}>Delete</button>}
      </div>
      {problem && editable && <div className="warn-line no-print">{problem}</div>}
      <FormSheet def={d.definition} header={d.header} values={values} editable={editable} recordNo={e.recordNo} status={e.status}
        meta={<span>Started {fmtDateTime(e.createdAt)}{e.createdByName && ` · ${e.createdByName}`}</span>}
        signatures={d.signatures} revisionHistory={d.revisionHistory}
        signSlot={e.status === "Submitted" && (can("forms.fill") || can("forms.signoff")) ? (key) => <button className="mini no-print sign-btn" onClick={() => setSigning(key)}>{key === COMPLETED_KEY ? "Sign off as completed" : "Sign"}</button> : undefined}
        onChange={(k, v) => { setValues((cur) => ({ ...cur, [k]: v })); setDirty(true); }}
        onAttach={editable ? attach : undefined} fileName={(fid) => files.find((f) => f.id === fid)?.name} fileHref={(fid) => `/api/forms/built/entries/${e.id}/files/${fid}`} />
      {signing && <SignDialog block={signing === COMPLETED_KEY ? COMPLETED_BLOCK : d.definition.signatures.find((g) => g.key === signing)!} onClose={() => setSigning(null)}
        onSign={async (password, signature) => { if (await run("/sign", { blockKey: signing, password, signature })) { setSigning(null); setNote("Signed."); } }} />}
      <div className="section-label no-print">History</div>
      <table className="grid-table no-print"><thead><tr><th>When</th><th>Who</th><th>What</th></tr></thead>
        <tbody>{d.events.map((x, i) => <tr key={i} className="static"><td>{fmtDateTime(x.at)}</td><td>{x.userName ?? "—"}</td><td>{x.action}{x.detail && ` · ${x.detail}`}</td></tr>)}</tbody></table>
      <ChangeHistory type="form-entry" id={id} />
    </FormsFrame>
  );
}

function SignDialog({ block, onClose, onSign }: { block: { label: string; meaning: string }; onClose: () => void; onSign: (password: string, signature: string) => Promise<void> }) {
  const { state } = useAuth();
  const me = state.status === "signedIn" ? state.me : null;
  const [password, setPassword] = useState("");
  const [signature, setSignature] = useState("");
  return (
    <Modal title={`Sign: ${block.label}`} onClose={onClose}
      actions={<button className="rb primary" disabled={!password || !signature.trim()} onClick={() => onSign(password, signature)}>Sign</button>}>
      <p>Meaning of this signature: <b>{block.meaning}</b></p>
      <div className="fields">
        <label>Type your name <small>exactly as it is in TORQ'D{me ? ` (${me.displayName})` : ""}</small><input value={signature} onChange={(e) => setSignature(e.target.value)} autoFocus /></label>
        <label>Your password<input type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} /></label>
      </div>
      <p className="muted">Your name, the date and time and this meaning are recorded with the record. The record can't be changed once signing starts; reopening it clears the signatures.</p>
    </Modal>
  );
}

/** Keeps what the person typed and takes only calculated values (fields and table columns) from the server. */
function mergeCalcs(d: EntryDetail, cur: Values, server: Values): Values {
  const out = { ...cur };
  d.definition.fields.filter((f) => f.type === "calc").forEach((f) => { out[f.key] = server[f.key] ?? null; });
  d.definition.tables.forEach((t) => {
    const calcCols = t.columns.filter((c) => c.type === "calc").map((c) => c.key);
    if (!calcCols.length || !server[t.key]) return;
    try {
      const mine = JSON.parse(cur[t.key] ?? "[]") as Record<string, string | null>[];
      const theirs = JSON.parse(server[t.key]!) as Record<string, string | null>[];
      out[t.key] = JSON.stringify(mine.map((r, i) => { const n = { ...r }; calcCols.forEach((c) => { n[c] = theirs[i]?.[c] ?? null; }); return n; }));
    } catch { /* leave as typed */ }
  });
  return out;
}
