import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { Modal } from "../../components/Modal";
import { PrintButton } from "../../components/RecordBar";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";
import { SubStrip } from "../../components/Hero";
import { PartPicker } from "../wo/Pickers";
import type { PartPick } from "../../lib/wo";
import { body, day, FieldsForm, Moves, Pill, Props, QmsList, type Field } from "./kit";

const strip = [
  { path: "/m/apqp", label: "APQP" }, { path: "/m/ppap", label: "PPAP" },
  { path: "/m/pfmea", label: "PFMEA" }, { path: "/m/control-plans", label: "Control Plans" },
];
const DOC_STATUSES = ["Draft", "In review", "Released", "Obsolete"];

function useRecord<T>(url: string) {
  const [d, setD] = useState<T | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => api<T>(url).then(setD).catch((e) => setError(e.message)), [url]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  return { d, error, setError, act };
}

function NewDoc({ title, url, fields, onClose, onSaved }: { title: string; url: string; fields: Field[]; onClose: () => void; onSaved: (id: string) => void }) {
  const [v, setV] = useState<Record<string, unknown>>({ phase: "Production" });
  const [part, setPart] = useState<PartPick | null>(null);
  const [error, setError] = useState("");
  return (
    <Modal wide title={title} onClose={onClose} actions={<button className="rb primary" onClick={async () => {
      try { const r = await api<{ id: string }>(url, { method: "POST", body: { ...body(v), partId: part?.id ?? null, partNumber: part?.partNumber ?? null } }); onSaved(r.id); }
      catch (e) { setError((e as Error).message); }
    }}>Create</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields"><label>Part<PartPicker value={part} onPick={setPart} /></label></div>
      <FieldsForm fields={fields} value={v} onChange={setV} />
    </Modal>
  );
}

// ================= PFMEA =================
type PfRow = { id: string; number: string; title: string; partNumber: string | null; revision: string; status: string; nextReview: string | null; lines: number; high: number; maxRpn: number };
type PfLine = { id: string; seq: number; processStep: string; function: string | null; failureMode: string; effect: string; severity: number; classification: string; cause: string; preventionControls: string | null; occurrence: number; detectionControls: string | null; detection: number; rpn: number; actionPriority: string; recommendedAction: string | null; responsible: string | null; targetDate: string | null; actionTaken: string | null };
const pfFields: Field[] = [{ key: "number", label: "Number", hint: "blank for the next PFMEA-year-xxxx", mono: true }, { key: "title", label: "Title" }, { key: "team", label: "Team" }, { key: "nextReview", label: "Next review", kind: "date" }];
const rating = Array.from({ length: 10 }, (_, i) => String(i + 1));
const lineFields: Field[] = [
  { key: "processStep", label: "Process step" }, { key: "function", label: "Function / requirement" }, { key: "failureMode", label: "Failure mode" }, { key: "effect", label: "Effect" },
  { key: "severity", label: "Severity (S)", kind: "select", options: rating }, { key: "classification", label: "Class", kind: "select", options: ["none", "SC", "CC"] },
  { key: "cause", label: "Cause" }, { key: "preventionControls", label: "Prevention controls" }, { key: "occurrence", label: "Occurrence (O)", kind: "select", options: rating },
  { key: "detectionControls", label: "Detection controls" }, { key: "detection", label: "Detection (D)", kind: "select", options: rating },
  { key: "responsible", label: "Responsible" }, { key: "targetDate", label: "Target date", kind: "date" },
  { key: "recommendedAction", label: "Recommended action", kind: "long" }, { key: "actionTaken", label: "Action taken", kind: "long" },
];
const apTone = (ap: string) => ap === "H" ? "t-bad" : ap === "M" ? "t-warn" : "t-ok";

export function PfmeaHome() {
  const navigate = useNavigate(); const { can } = useAuth(); const [open, setOpen] = useState(false);
  return (<>
    <QmsList<PfRow> title="Product Planning" kicker="Process FMEA" endpoint="/api/pfmea" extra={<SubStrip items={strip} active="/m/pfmea" />} statuses={DOC_STATUSES}
      canNew={can("planning.edit")} onNew={() => setOpen(true)} newLabel="+ New PFMEA" rowPath={(r) => `/m/pfmea/${r.id}`}
      columns={[{ label: "Number", cell: (r) => <b>{r.number}</b>, mono: true }, { label: "Title", cell: (r) => r.title }, { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
        { label: "Rev", cell: (r) => r.revision }, { label: "Lines", cell: (r) => r.lines, num: true }, { label: "High AP", cell: (r) => r.high ? <b className="t-bad">{r.high}</b> : "—", num: true },
        { label: "Max RPN", cell: (r) => r.maxRpn || "—", num: true }, { label: "Next review", cell: (r) => day(r.nextReview) }, { label: "Status", cell: (r) => <Pill status={r.status} /> }]} />
    {open && <NewDoc title="New PFMEA" url="/api/pfmea" fields={pfFields} onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/pfmea/${id}`)} />}
  </>);
}

export function PfmeaRecord() {
  const { id = "" } = useParams(); const navigate = useNavigate(); const { can } = useAuth();
  const { d, error, setError, act } = useRecord<{ pfmea: PfRow & Record<string, unknown>; lines: PfLine[]; plans: { id: string; number: string; phase: string; status: string }[]; next: string[] }>(`/api/pfmea/${id}`);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  const [line, setLine] = useState<Record<string, unknown> | null>(null);
  useTabTitle(d?.pfmea.number);
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading />}</section>;
  const f = d.pfmea; const draft = f.status === "Draft" && can("planning.edit");
  const saveLine = () => act(async () => {
    const b = { ...body(line!), severity: Number(line!.severity), occurrence: Number(line!.occurrence), detection: Number(line!.detection) };
    if (line!.id) await api(`/api/pfmea/${id}/lines/${line!.id}`, { method: "PUT", body: b }); else await api(`/api/pfmea/${id}/lines`, { method: "POST", body: b });
    setLine(null);
  });
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/pfmea">PFMEA</Link><span><i>/</i><a>{f.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head"><div><div className="record-kind"><Pill status={f.status} /> Rev {f.revision}</div><h1 className="record-title"><span className="mono">{f.number}</span> {f.title}</h1></div>
          <div className="wo-actions no-print">
            {draft && !edit && <button className="btn" onClick={() => setEdit({ ...f })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={() => act(async () => { await api(`/api/pfmea/${id}`, { method: "PUT", body: { ...body(edit), partId: f.partId ?? null } }); setEdit(null); })}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            <a className="btn" href={`/api/pfmea/${id}/workbook`}>Download workbook</a><PrintButton />
            {can("planning.delete") && f.status === "Draft" && !f.releasedAt && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${f.number}?`) && act(async () => { await api(`/api/pfmea/${id}`, { method: "DELETE" }); navigate("/m/pfmea"); })}>Delete</button>}
          </div></div>
        {edit ? <FieldsForm fields={pfFields} value={edit} onChange={setEdit} /> : <Props fields={[{ key: "partNumber", label: "Part", mono: true }, ...pfFields.slice(2), { key: "releasedByName", label: "Released by" }]} value={f} />}
      </article>
      {(can("planning.edit") || can("planning.approve")) && <Moves next={d.next} needsReason={f.status === "Released" ? ["Draft", "Obsolete"] : ["Obsolete"]} disabled={!!edit}
        onMove={(to, reason) => act(() => api(`/api/pfmea/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      <div className="section-label">Failure chains {draft && <button className="mini no-print" onClick={() => setLine({ severity: "5", occurrence: "3", detection: "5", classification: "none" })}>+ Add line</button>}</div>
      <p className="muted">RPN = S × O × D. Action priority follows the AIAG-VDA order (severity, then occurrence, then detection). Severity 9–10 is always a critical characteristic. High-priority lines need a recommended action before release.</p>
      <div style={{ overflowX: "auto" }}><table className="grid-table"><thead><tr><th>#</th><th>Step</th><th>Failure mode</th><th>Effect</th><th className="num">S</th><th>Class</th><th>Cause</th><th className="num">O</th><th className="num">D</th><th className="num">RPN</th><th>AP</th><th>Recommended action</th></tr></thead>
        <tbody>{d.lines.map((l) => (
          <tr key={l.id} className={draft ? undefined : "static"} onClick={() => draft && setLine({ ...l, severity: String(l.severity), occurrence: String(l.occurrence), detection: String(l.detection) })}>
            <td>{l.seq}</td><td>{l.processStep}</td><td>{l.failureMode}</td><td>{l.effect}</td><td className="num">{l.severity}</td><td>{l.classification === "none" ? "" : <b>{l.classification}</b>}</td>
            <td>{l.cause}</td><td className="num">{l.occurrence}</td><td className="num">{l.detection}</td><td className="num"><b>{l.rpn}</b></td><td><span className={`qms-pill ${apTone(l.actionPriority)}`}>{l.actionPriority}</span></td><td>{l.recommendedAction ?? ""}</td></tr>
        ))}{d.lines.length === 0 && <tr className="static"><td colSpan={12} className="muted">No lines yet.</td></tr>}</tbody></table></div>
      {d.plans.length > 0 && <p>Control plans using this PFMEA: {d.plans.map((c) => <Link key={c.id} to={`/m/control-plans/${c.id}`} className="mini">{c.number} ({c.phase}) <Pill status={c.status} /></Link>)}</p>}
      <ChangeHistory type="pfmea" id={id} />
      {line && <Modal wide title={line.id ? "Edit line" : "Add line"} onClose={() => setLine(null)} actions={<>
        {line.id ? <button className="rb danger" onClick={() => confirm("Delete this line?") && act(async () => { await api(`/api/pfmea/${id}/lines/${line.id}`, { method: "DELETE" }); setLine(null); })}>Delete</button> : null}
        <button className="rb primary" onClick={saveLine}>Save</button></>}>
        <FieldsForm fields={lineFields} value={line} onChange={setLine} />
      </Modal>}
    </section>
  );
}

// ================= Control plans =================
type CpRow = { id: string; number: string; title: string; partNumber: string | null; phase: string; revision: string; status: string; lines: number };
type CpLine = { id: string; seq: number; operationNo: string; processStep: string; machineTooling: string | null; characteristic: string; characteristicType: string; specialCharacteristic: string; specification: string; lsl: number | null; usl: number | null; measurementMethod: string; sampleSize: string; frequency: string; controlMethod: string | null; reactionPlan: string; responsible: string | null; pfmeaLineId: string | null };
const cpFields: Field[] = [{ key: "number", label: "Number", hint: "blank for the next CP-year-xxxx", mono: true }, { key: "title", label: "Title" },
  { key: "phase", label: "Phase", kind: "select", options: ["Prototype", "Pre-launch", "Production"] }, { key: "keyContact", label: "Key contact" }, { key: "processFlowReference", label: "Process flow reference" }];

export function ControlPlansHome() {
  const navigate = useNavigate(); const { can } = useAuth(); const [open, setOpen] = useState(false);
  return (<>
    <QmsList<CpRow> title="Product Planning" kicker="Control plans" endpoint="/api/control-plans" extra={<SubStrip items={strip} active="/m/control-plans" />} statuses={DOC_STATUSES}
      canNew={can("planning.edit")} onNew={() => setOpen(true)} newLabel="+ New control plan" rowPath={(r) => `/m/control-plans/${r.id}`}
      columns={[{ label: "Number", cell: (r) => <b>{r.number}</b>, mono: true }, { label: "Title", cell: (r) => r.title }, { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
        { label: "Phase", cell: (r) => r.phase }, { label: "Rev", cell: (r) => r.revision }, { label: "Characteristics", cell: (r) => r.lines, num: true }, { label: "Status", cell: (r) => <Pill status={r.status} /> }]} />
    {open && <NewDoc title="New control plan" url="/api/control-plans" fields={cpFields} onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/control-plans/${id}`)} />}
  </>);
}

type CpDetail = { plan: CpRow & Record<string, unknown>; lines: CpLine[]; pfmea: { id: string; number: string; revision: string; status: string } | null;
  pfmeaLines: { id: string; processStep: string; failureMode: string; classification: string; actionPriority: string }[]; gaps: { id: string; processStep: string; failureMode: string; classification: string; actionPriority: string }[]; next: string[] };

export function ControlPlanRecord() {
  const { id = "" } = useParams(); const navigate = useNavigate(); const { can } = useAuth();
  const { d, error, setError, act } = useRecord<CpDetail>(`/api/control-plans/${id}`);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  const [line, setLine] = useState<Record<string, unknown> | null>(null);
  const [pfmeas, setPfmeas] = useState<{ id: string; number: string; title: string; partNumber: string | null }[]>([]);
  useEffect(() => { api<{ id: string; number: string; title: string; partNumber: string | null }[]>("/api/pfmea?status=").then(setPfmeas).catch(() => undefined); }, []);
  useTabTitle(d?.plan.number);
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading />}</section>;
  const c = d.plan; const draft = c.status === "Draft" && can("planning.edit");
  const lineFields: Field[] = [
    { key: "operationNo", label: "Operation no." }, { key: "processStep", label: "Process step" }, { key: "machineTooling", label: "Machine / tooling" },
    { key: "characteristic", label: "Characteristic" }, { key: "characteristicType", label: "Type", kind: "select", options: ["Product", "Process"] },
    { key: "specialCharacteristic", label: "Special characteristic", kind: "select", options: ["none", "SC", "CC"] },
    { key: "specification", label: "Specification / tolerance" }, { key: "lsl", label: "LSL", kind: "number" }, { key: "usl", label: "USL", kind: "number" },
    { key: "measurementMethod", label: "Measurement method" }, { key: "sampleSize", label: "Sample size" }, { key: "frequency", label: "Frequency" },
    { key: "controlMethod", label: "Control method" }, { key: "responsible", label: "Responsible" },
    { key: "pfmeaLineId", label: "PFMEA line", kind: "select", options: d.pfmeaLines.map((p) => p.id), labels: Object.fromEntries(d.pfmeaLines.map((p) => [p.id, `${p.processStep}: ${p.failureMode}${p.classification !== "none" ? ` (${p.classification})` : ""} AP ${p.actionPriority}`])), hint: d.pfmeaLines.length ? "pick the failure chain this controls" : "link a PFMEA first" },
    { key: "reactionPlan", label: "Reaction plan", kind: "long" },
  ];
  const pfLabel = (pid: string | null) => { const p = d.pfmeaLines.find((x) => x.id === pid); return p ? `${p.processStep}: ${p.failureMode}` : ""; };
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/control-plans">Control plans</Link><span><i>/</i><a>{c.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head"><div><div className="record-kind"><Pill status={c.status} /> {c.phase} · Rev {c.revision}</div><h1 className="record-title"><span className="mono">{c.number}</span> {c.title}</h1></div>
          <div className="wo-actions no-print">
            {draft && !edit && <button className="btn" onClick={() => setEdit({ ...c })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={() => act(async () => { await api(`/api/control-plans/${id}`, { method: "PUT", body: { ...body(edit), partId: c.partId ?? null } }); setEdit(null); })}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            <a className="btn" href={`/api/control-plans/${id}/workbook`}>Download workbook</a><PrintButton />
            {can("planning.delete") && c.status === "Draft" && !c.releasedAt && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${c.number}?`) && act(async () => { await api(`/api/control-plans/${id}`, { method: "DELETE" }); navigate("/m/control-plans"); })}>Delete</button>}
          </div></div>
        {edit ? <>
          <FieldsForm fields={cpFields} value={edit} onChange={setEdit} />
          <div className="fields"><label>Linked PFMEA<select value={(edit.pfmeaId as string) ?? ""} onChange={(e) => setEdit({ ...edit, pfmeaId: e.target.value || null })}>
            <option value="">None</option>{pfmeas.filter((p) => !c.partNumber || p.partNumber === c.partNumber).map((p) => <option key={p.id} value={p.id}>{p.number} {p.title}</option>)}</select></label></div>
        </> : <Props fields={[{ key: "partNumber", label: "Part", mono: true }, ...cpFields.slice(2)]} value={c} />}
        <dl className="props"><dt>PFMEA</dt><dd>{d.pfmea ? <Link to={`/m/pfmea/${d.pfmea.id}`}>{d.pfmea.number} rev {d.pfmea.revision}</Link> : "Not linked"}</dd></dl>
      </article>
      {(can("planning.edit") || can("planning.approve")) && <Moves next={d.next} needsReason={c.status === "Released" ? ["Draft", "Obsolete"] : ["Obsolete"]} disabled={!!edit}
        onMove={(to, reason) => act(() => api(`/api/control-plans/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      {d.gaps.length > 0 && <div className="error">Not yet covered (high priority or SC/CC on the PFMEA): {d.gaps.map((g) => `${g.processStep}: ${g.failureMode}`).join("; ")}</div>}
      <div className="section-label">Characteristics {draft && <button className="mini no-print" onClick={() => setLine({ characteristicType: "Product", specialCharacteristic: "none" })}>+ Add characteristic</button>}</div>
      <div style={{ overflowX: "auto" }}><table className="grid-table"><thead><tr><th>Op</th><th>Process step</th><th>Characteristic</th><th>Class</th><th>Specification</th><th>Method</th><th>Sample</th><th>Frequency</th><th>Control method</th><th>Reaction plan</th><th>PFMEA line</th></tr></thead>
        <tbody>{d.lines.map((l) => (
          <tr key={l.id} className={draft ? undefined : "static"} onClick={() => draft && setLine({ ...l })}>
            <td className="mono">{l.operationNo}</td><td>{l.processStep}</td><td>{l.characteristic} <small className="muted">{l.characteristicType}</small></td><td>{l.specialCharacteristic === "none" ? "" : <b>{l.specialCharacteristic}</b>}</td>
            <td>{l.specification}</td><td>{l.measurementMethod}</td><td>{l.sampleSize}</td><td>{l.frequency}</td><td>{l.controlMethod ?? ""}</td><td className="pre">{l.reactionPlan}</td><td>{pfLabel(l.pfmeaLineId)}</td></tr>
        ))}{d.lines.length === 0 && <tr className="static"><td colSpan={11} className="muted">No characteristics yet.</td></tr>}</tbody></table></div>
      <ChangeHistory type="control-plan" id={id} />
      {line && <Modal wide title={line.id ? "Edit characteristic" : "Add characteristic"} onClose={() => setLine(null)} actions={<>
        {line.id ? <button className="rb danger" onClick={() => confirm("Delete this characteristic?") && act(async () => { await api(`/api/control-plans/${id}/lines/${line.id}`, { method: "DELETE" }); setLine(null); })}>Delete</button> : null}
        <button className="rb primary" onClick={() => act(async () => { const b = body(line); if (line.id) await api(`/api/control-plans/${id}/lines/${line.id}`, { method: "PUT", body: b }); else await api(`/api/control-plans/${id}/lines`, { method: "POST", body: b }); setLine(null); })}>Save</button></>}>
        <FieldsForm fields={lineFields} value={line} onChange={setLine} />
      </Modal>}
    </section>
  );
}
