import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useDropdown } from "../../lib/dropdowns";
import { AssignSiteFields } from "../../lib/floor";
import { useTabTitle } from "../../lib/tabsContext";
import { PartPicker } from "../wo/Pickers";
import { typeIdsNamed, type PartPick, type WoType } from "../../lib/wo";
import { Modal } from "../../components/Modal";
import { ChangeHistory } from "../../components/ChangeHistory";
import { PartHistory } from "../../components/PartHistory";
import { fmtDate } from "../admin/AdminFrame";
import { ModuleFrame, useLines } from "./Frame";
import { SubStrip } from "../../components/Hero";
import { PrintButton } from "../../components/RecordBar";
import { fmtYmd } from "../../lib/dates";
import { Loading, SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";
import { MrbPanel } from "../qms/MrbPanel";
import { NewCapa } from "../qms/Capa";
import { AddBlankButton } from "../../components/TabPageExtras";

type NcrRow = { id: string; number: string; partNumber: string | null; quantityAffected: number | null; repairable: string | null; disposition: string | null; status: string; createdAt: string; found: string | null };
type NcrSource = { type: string; id: string; label: string; href: string };
type Ncr = NcrRow & { partId: string | null; partDescription: string | null; drawingId: string | null; drawing: { id: string; drawingNumber: string; title: string | null } | null; foundByName: string | null; foundOn: string | null; dispositionReason: string | null; decidedByName: string | null; decidedAt: string | null; workOrderId: string | null; workOrderNumber: string | null; inspectionRequestId: string | null; sourceWorkOrderId: string | null; sourceWorkOrder: { id: string; number: string } | null; source: NcrSource | null; createdByName: string; updatedAt: string };

const ncrStrip = [
  { path: "/m/ncr", label: "NCRs" },
  { path: "/m/ncr/8d", label: "8D" },
];

function NcrStrip({ path }: { path: string }) {
  return <SubStrip active={path} items={ncrStrip.map((i) => ({ ...i, on: path === i.path }))} />;
}

export function NcrHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [rows, setRows] = useState<NcrRow[] | null>(null);
  const [needs, setNeeds] = useState<{ ncrs: NcrRow[]; fai: { id: string; number: string; title: string; status: string; partNumber: string | null }[] } | null>(null);
  const [open, setOpen] = useState(false);
  const [eight, setEight] = useState(false);
  const [error, setError] = useState("");
  const load = useCallback(() => {
    api<NcrRow[]>("/api/ncr").then(setRows).catch((e) => setError(e.message));
    api<{ ncrs: NcrRow[]; fai: { id: string; number: string; title: string; status: string; partNumber: string | null }[] }>("/api/ncr/needs-decision").then(setNeeds).catch(() => undefined);
  }, []);
  useEffect(() => { load(); }, [load]);
  return (
    <>
      <ModuleFrame title="NCR" kicker="Needs a decision first" lineId="" onLine={() => undefined} showLines={false}
        actions={<><PrintButton />{can("ncr.create") && <button className="btn primary" onClick={() => setOpen(true)}>+ New NCR</button>}{can("ncr.create") && <AddBlankButton tab="ncr" section="8D" label="Add 8D" onMissing={() => setEight(true)} />}</>}>
        <NcrStrip path="/m/ncr" />
        {error && <div className="error">{error}</div>}
        <div className="section-label">Needs a decision</div>
        {needs && needs.ncrs.length === 0 && needs.fai.length === 0 && <p className="muted">Nothing waiting.</p>}
        {needs && (needs.ncrs.length > 0 || needs.fai.length > 0) && (
          <table className="grid-table">
            <thead><tr><th>Record</th><th>What</th><th>Part</th></tr></thead>
            <tbody>
              {needs.ncrs.map((n) => <tr key={n.id} onClick={() => navigate(`/m/ncr/${n.id}`)}><td className="mono strong">{n.number}</td><td>NCR · {n.repairable ?? "no answer yet"}</td><td className="mono">{n.partNumber ?? "—"}</td></tr>)}
              {needs.fai.map((f) => <tr key={f.id} onClick={() => navigate(`/work-orders/${f.id}`)}><td className="mono strong">{f.number}</td><td>FAI · {f.status}</td><td className="mono">{f.partNumber ?? "—"}</td></tr>)}
            </tbody>
          </table>
        )}
        <div className="section-label">All NCRs</div>
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="check" title="No NCRs yet" hint="Nonconformances you raise show up here." action={can("ncr.create") ? <><button className="btn primary" onClick={() => setOpen(true)}>+ New NCR</button> <AddBlankButton tab="ncr" section="8D" label="Add 8D" onMissing={() => setEight(true)} /></> : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Number</th><th>Part</th><th>Can it be repaired?</th><th>Disposition</th><th>Status</th><th>Opened</th></tr></thead>
            <tbody>{rows.map((n) => (
              <tr key={n.id} onClick={() => navigate(`/m/ncr/${n.id}`)}>
                <td className="mono strong">{n.number}</td><td className="mono">{n.partNumber ?? "—"}</td><td>{n.repairable ?? "—"}</td><td>{n.disposition ?? "—"}</td><td>{n.status}</td><td>{fmtDate(n.createdAt)}</td>
              </tr>
            ))}</tbody>
          </table>
        )}
      </ModuleFrame>
      {open && <NcrForm onClose={() => setOpen(false)} onSaved={(id) => { setOpen(false); navigate(`/m/ncr/${id}`); }} />}
      {eight && <NewCapa source="Other" title="New 8D" onClose={() => setEight(false)} onSaved={(id) => navigate(`/m/capa/${id}`)} />}
    </>
  );
}

function DrawingPick({ value, onChange }: { value: string; onChange: (id: string) => void }) {
  const [q, setQ] = useState("");
  const [hits, setHits] = useState<{ id: string; drawingNumber: string; title: string | null }[]>([]);
  useEffect(() => {
    if (!q.trim()) { setHits([]); return; }
    const t = setTimeout(() => api<{ id: string; drawingNumber: string; title: string | null }[]>(`/api/ncr/drawings?q=${encodeURIComponent(q.trim())}`).then(setHits).catch(() => setHits([])), 180);
    return () => clearTimeout(t);
  }, [q]);
  return (
    <div>
      <input value={q} placeholder="Drawing number" onChange={(e) => setQ(e.target.value)} />
      {hits.map((h) => <button type="button" key={h.id} className={`mini${value === h.id ? " primary" : ""}`} onClick={() => onChange(h.id)}>{h.drawingNumber}{h.title ? ` · ${h.title}` : ""}</button>)}
      {value && <button type="button" className="mini ghost" onClick={() => onChange("")}>Clear</button>}
    </div>
  );
}

function NcrForm({ start, onClose, onSaved }: { start?: Ncr; onClose: () => void; onSaved: (id: string) => void }) {
  const [part, setPart] = useState<PartPick | null>(null);
  const [f, setF] = useState({ number: start?.number ?? "", qty: start?.quantityAffected?.toString() ?? "", found: start?.found ?? "", foundBy: start?.foundByName ?? "", foundOn: start?.foundOn?.slice(0, 10) ?? "", drawingId: start?.drawingId ?? "" });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const save = async () => {
    setBusy(true); setError("");
    try {
      const body = { partId: part?.id ?? start?.partId ?? null, partNumber: part?.partNumber ?? null, drawingId: f.drawingId || null, quantityAffected: f.qty ? Number(f.qty) : null, found: f.found.trim() || null, foundByName: f.foundBy.trim() || null, foundOn: f.foundOn || null, number: f.number.trim() || null };
      if (start) { await api(`/api/ncr/${start.id}`, { method: "PUT", body }); onSaved(start.id); }
      else { const r = await api<{ id: string }>("/api/ncr", { method: "POST", body }); onSaved(r.id); }
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  return (
    <Modal wide title={start ? `Edit ${start.number}` : "New NCR"} onClose={() => !busy && onClose()}
      actions={<button className="rb primary" disabled={busy} onClick={save}>{busy ? "Saving…" : "Save"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Number <small>leave blank for the next NCR-year-xxxx. You can edit it.</small><input className="mono" value={f.number} placeholder="NCR-2026-0001" onChange={(e) => setF({ ...f, number: e.target.value })} /></label>
        <label>Part {start?.partNumber && !part ? <b className="mono">{start.partNumber}</b> : <PartPicker value={part} onPick={setPart} />}</label>
        {!start && part && <div className="span2"><PartHistory partId={part.id} compact newTab /></div>}
        <label>Drawing <small>optional · search the number</small><DrawingPick value={f.drawingId} onChange={(id) => setF({ ...f, drawingId: id })} /></label>
        <label>Quantity affected<input type="number" min="0" value={f.qty} onChange={(e) => setF({ ...f, qty: e.target.value })} /></label>
        <label>Who found it<input value={f.foundBy} onChange={(e) => setF({ ...f, foundBy: e.target.value })} /></label>
        <label>Date found <small>optional</small><input type="date" value={f.foundOn} onChange={(e) => setF({ ...f, foundOn: e.target.value })} /></label>
        <label className="span2">What was found<textarea rows={3} value={f.found} onChange={(e) => setF({ ...f, found: e.target.value })} /></label>
      </div>
    </Modal>
  );
}

export function NcrRecord() {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { can, state } = useAuth();
  const decisions = useDropdown("ncr-decisions");
  const [r, setR] = useState<Ncr | null>(null);
  const [files, setFiles] = useState<{ id: string; name: string }[]>([]);
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const [answer, setAnswer] = useState("");
  const [disposition, setDisposition] = useState("");
  const [reason, setReason] = useState("");
  const [types, setTypes] = useState<WoType[]>([]);
  const [typeId, setTypeId] = useState("");
  const [assignTo, setAssignTo] = useState("");
  const [siteId, setSiteId] = useState("");
  useTabTitle(r?.number);
  const load = useCallback(() => {
    api<Ncr>(`/api/ncr/${id}`).then((n) => { setR(n); setAnswer(n.repairable ?? ""); setDisposition(n.disposition ?? ""); setReason(n.dispositionReason ?? ""); }).catch((e) => setError(e.message));
    api<{ id: string; name: string }[]>(`/api/ncr/${id}/files`).then(setFiles).catch(() => setFiles([]));
  }, [id]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { if (can("wo.create")) api<WoType[]>("/api/wo-types").then((t) => { const on = t.filter((x) => x.isActive && x.kind === "repair"); setTypes(on); setTypeId(on[0]?.id ?? ""); }).catch(() => undefined); }, [can]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!r) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening NCR…" />}</section>;
  const me = state.status === "signedIn" ? state.me.displayName : "";
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/ncr">NCR</Link><span><i>/</i><a>{r.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head"><div><div className="record-kind">{r.status}</div><h1 className="record-title mono">{r.number}</h1></div>
          <div className="wo-actions no-print">
            {can("ncr.edit") && <button className="btn" onClick={() => setEditing(true)}>Edit</button>}
            <PrintButton />
            {can("ncr.delete") && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${r.number}? Its photos are removed too. This can't be undone.`) && act(async () => { await api(`/api/ncr/${r.id}`, { method: "DELETE" }); navigate("/m/ncr"); })}>Delete</button>}
          </div>
        </div>
        <dl className="props">
          <dt>Part</dt><dd>{r.partNumber ? <b className="mono">{r.partNumber}</b> : "—"}{r.partDescription && ` · ${r.partDescription}`}</dd>
          <dt>Drawing</dt><dd>{r.drawing ? <Link to={`/engineering/drawings/${r.drawing.id}`}>{r.drawing.drawingNumber}</Link> : "—"}</dd>
          <dt>Quantity affected</dt><dd>{r.quantityAffected ?? "—"}</dd>
          <dt>What was found</dt><dd className="pre">{r.found ?? "—"}</dd>
          <dt>Who found it</dt><dd>{r.foundByName ?? "—"}</dd>
          <dt>Date found</dt><dd>{r.foundOn ? fmtYmd(r.foundOn) : "—"}</dd>
          <dt>Source work order</dt><dd>{r.sourceWorkOrder ? <Link to={`/work-orders/${r.sourceWorkOrder.id}`}>{r.sourceWorkOrder.number}</Link> : "—"}</dd>
          <dt>Raised from</dt><dd>{r.source ? <Link to={r.source.href}>{r.source.label}</Link> : "—"}</dd>
          <dt>Can it be repaired?</dt><dd>{r.repairable ?? "—"}{r.disposition && ` · ${r.disposition}`}{r.dispositionReason && ` · ${r.dispositionReason}`}</dd>
          <dt>Decided</dt><dd>{r.decidedByName ? `${r.decidedByName}${r.decidedAt ? ` · ${fmtDate(r.decidedAt)}` : ""}` : "—"}</dd>
          <dt>Repair order</dt><dd>{r.workOrderId ? <Link to={`/work-orders/${r.workOrderId}`}>{r.workOrderNumber}</Link> : "—"}</dd>
          <dt>Opened</dt><dd>{fmtDate(r.createdAt)} · {r.createdByName}</dd>
        </dl>
      </article>
      {can("ncr.decide") && (
        <div className="fields no-print">
          <div className="section-label">Can it be repaired?</div>
          {["Yes", "No", "Not sure"].map((a) => <label key={a} className="check"><input type="radio" name="repairable" checked={answer === a} onChange={() => setAnswer(a)} /> {a}</label>)}
          {answer === "No" && <>
            <label>Disposition<select value={disposition} onChange={(e) => setDisposition(e.target.value)}><option value="">Pick one…</option>{decisions.map((d) => <option key={d}>{d}</option>)}</select></label>
            <label>Reason<textarea rows={2} value={reason} onChange={(e) => setReason(e.target.value)} /></label>
          </>}
          <button className="btn primary" disabled={!answer || (answer === "No" && (!disposition || !reason.trim()))} onClick={() => act(() => api(`/api/ncr/${r.id}/decision`, { method: "POST", body: { repairable: answer, disposition: answer === "No" ? disposition : null, reason: answer === "No" ? reason.trim() : null } }))}>Save decision</button>
          {r.repairable === "Yes" && !r.workOrderId && can("wo.create") && types.length > 0 && (
            <>
              <label>Repair type<select value={typeId} onChange={(e) => setTypeId(e.target.value)}>{types.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}</select></label>
              <AssignSiteFields assignTo={assignTo} siteId={siteId} onAssign={setAssignTo} onSite={setSiteId} />
              <button className="btn" disabled={!typeId} onClick={() => act(async () => { const w = await api<{ id: string }>(`/api/ncr/${r.id}/repair`, { method: "POST", body: { typeId, assignedUserId: assignTo || null, siteId: siteId || null } }); navigate(`/work-orders/${w.id}`); })}>Create repair order</button>
            </>
          )}
        </div>
      )}
      <div className="section-label">Photos</div>
      {files.map((f) => <div key={f.id}><a href={`/api/ncr/${r.id}/files/${f.id}?inline=true`} target="_blank" rel="noreferrer">{f.name}</a></div>)}
      {files.length === 0 && <p className="muted">No photos.</p>}
      {(can("ncr.create") || can("ncr.edit")) && <label className="btn ghost no-print">Add photo<input type="file" hidden accept=".png,.jpg,.jpeg,.gif,.webp,.pdf" onChange={(e) => {
        const file = e.target.files?.[0]; if (!file) return;
        const fd = new FormData(); fd.append("file", file);
        act(() => upload(`/api/ncr/${r.id}/files`, fd));
        e.target.value = "";
      }} /></label>}
      {editing && <NcrForm start={{ ...r, foundByName: r.foundByName || me }} onClose={() => setEditing(false)} onSaved={() => { setEditing(false); load(); }} />}
      <MrbPanel ncrId={r.id} status={r.status} quantity={r.quantityAffected} onChanged={load} />
      <ChangeHistory type="ncr" id={r.id} />
    </section>
  );
}

type PacketRow = { id: string; partNumber: string; description: string | null; productLineId: string | null; lineName: string | null; status: string; createdAt: string };
type Packet = PacketRow & {
  releaseChoice: string | null; releasedAt: string | null; releasedByName: string | null; releasedPartId: string | null; createdByName: string; updatedAt: string;
  notes: { id: string; text: string; createdAt: string; authorName: string }[];
  drawings: { id: string; fileId: string; drawingNumber: string | null; title: string | null; revision: string | null; fileName: string }[];
  links: { id: string; kind: string; targetId: string; label: string | null; form: { id: string; reference: string | null; title: string | null; status: string } | null; workOrder: { id: string; number: string; title: string; status: string } | null; test: { id: string; name: string } | null }[];
};

export function DevelopmentHome() {
  const navigate = useNavigate();
  const lines = useLines();
  const [lineId, setLineId] = useState("");
  const [rows, setRows] = useState<PacketRow[] | null>(null);
  const [open, setOpen] = useState(false);
  const [error, setError] = useState("");
  const load = useCallback(() => api<PacketRow[]>("/api/development").then(setRows).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); }, [load]);
  const shown = (rows ?? []).filter((r) => !lineId || r.productLineId === lineId);
  return (
    <ModuleFrame title="Development" kicker="Everyone can see this. No sign-offs." lineId={lineId} onLine={setLineId}
      actions={<><PrintButton /><button className="btn primary" onClick={() => setOpen(true)}>+ New packet</button></>}>
      {error && <div className="error">{error}</div>}
      {shown.length === 0 && <EmptyState icon="folder" title="No development packets" hint="A packet collects the notes, drawings and test reports for a new part." action={<button className="btn primary" onClick={() => setOpen(true)}>+ New packet</button>} />}
      {shown.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Part number</th><th>Line</th><th>Status</th><th>Opened</th></tr></thead>
          <tbody>{shown.map((p) => (
            <tr key={p.id} onClick={() => navigate(`/m/development/${p.id}`)}>
              <td className="mono strong">{p.partNumber}</td><td>{p.lineName ?? "—"}</td><td>{p.status}</td><td>{fmtDate(p.createdAt)}</td>
            </tr>
          ))}</tbody>
        </table>
      )}
      {open && <PacketForm lines={lines} onClose={() => setOpen(false)} onSaved={(id) => { setOpen(false); navigate(`/m/development/${id}`); }} />}
    </ModuleFrame>
  );
}

function PacketForm({ lines, onClose, onSaved }: { lines: { id: string; name: string }[]; onClose: () => void; onSaved: (id: string) => void }) {
  const [partNumber, setPartNumber] = useState("");
  const [description, setDescription] = useState("");
  const [lineId, setLineId] = useState("");
  const [error, setError] = useState("");
  const save = async () => {
    try {
      const r = await api<{ id: string }>("/api/development", { method: "POST", body: { partNumber: partNumber.trim(), description: description.trim() || null, productLineId: lineId || null } });
      onSaved(r.id);
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal title="New development packet" onClose={onClose} actions={<button className="rb primary" disabled={!partNumber.trim()} onClick={save}>Create</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Part number <small>typed, not added to the Part Master</small><input className="mono" value={partNumber} onChange={(e) => setPartNumber(e.target.value)} /></label>
        <label>Description<input value={description} onChange={(e) => setDescription(e.target.value)} /></label>
        <label>Product line <small>optional until release</small><select value={lineId} onChange={(e) => setLineId(e.target.value)}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
      </div>
    </Modal>
  );
}

export function DevelopmentRecord() {
  const navigate = useNavigate();
  const { id = "" } = useParams();
  const lines = useLines();
  const [p, setP] = useState<Packet | null>(null);
  const [error, setError] = useState("");
  const [note, setNote] = useState("");
  const [choice, setChoice] = useState("production");
  const [addPart, setAddPart] = useState(false);
  const [addDrawings, setAddDrawings] = useState(false);
  const [releaseNote, setReleaseNote] = useState("");
  const [formId, setFormId] = useState("");
  const [trp, setTrp] = useState("");
  const [woId, setWoId] = useState("");
  const [forms, setForms] = useState<{ id: string; reference: string | null; templateTitle: string }[]>([]);
  const [orders, setOrders] = useState<{ id: string; number: string; title: string }[]>([]);
  useTabTitle(p?.partNumber);
  const load = useCallback(() => api<Packet>(`/api/development/${id}`).then(setP).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => {
    api<{ id: string; reference: string | null; templateTitle: string; templateKind: string }[]>("/api/forms/filled?kind=development").then((r) => setForms(r.slice(0, 200))).catch(() => undefined);
    api<WoType[]>("/api/wo-types").then((types) => {
      const ids = typeIdsNamed(types, "Development");
      if (ids.length === 0) { setOrders([]); return; }
      Promise.all(ids.map((id) => api<{ id: string; number: string; title: string }[]>(`/api/wo?typeId=${id}`)))
        .then((lists) => setOrders(lists.flat().slice(0, 200)))
        .catch(() => undefined);
    }).catch(() => undefined);
  }, []);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!p) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening packet…" />}</section>;
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/development">Development</Link><span><i>/</i><a className="mono">{p.partNumber}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head"><h1 className="record-title mono">{p.partNumber}</h1>
          <div className="wo-actions no-print">
            <PrintButton />
            {p.status === "Open" && <button className="btn ghost danger-text" onClick={() => confirm(`Delete the development packet for ${p.partNumber}? Its notes, drawings and test reports are removed. This can't be undone.`) && act(async () => { await api(`/api/development/${p.id}`, { method: "DELETE" }); navigate("/m/development"); })}>Delete</button>}
          </div>
        </div>
        <p>{p.description ?? ""} · {p.status}{p.lineName ? ` · ${p.lineName}` : ""}</p>
        {p.status === "Open" && (
          <div className="fields no-print">
            <label>Product line<select value={p.productLineId ?? ""} onChange={(e) => act(() => api(`/api/development/${p.id}`, { method: "PUT", body: { partNumber: p.partNumber, description: p.description, productLineId: e.target.value || null } }))}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
          </div>
        )}
      </article>
      <div className="section-label">Notes</div>
      {p.notes.length === 0 && <p className="muted">No notes.</p>}
      {p.notes.map((n) => <p key={n.id}><b>{n.authorName}</b> · {fmtDate(n.createdAt)}<br />{n.text}</p>)}
      <div className="fields no-print"><label>Add a note<textarea rows={2} value={note} onChange={(e) => setNote(e.target.value)} /></label>
        <button className="btn" disabled={!note.trim()} onClick={() => act(async () => { await api(`/api/development/${p.id}/notes`, { method: "POST", body: { text: note.trim() } }); setNote(""); })}>Add note</button>
      </div>
      <div className="section-label">Drawings kept in this packet</div>
      <p className="muted">These are not in the Drawings list until a release adds them. A blank revision stays blank.</p>
      {p.drawings.map((d) => (
        <div key={d.id} className="fields">
          <a href={`/api/development/${p.id}/files/${d.fileId}?inline=true`} target="_blank" rel="noreferrer">{d.fileName}</a>
          <label>Drawing number<input defaultValue={d.drawingNumber ?? ""} onBlur={(e) => { if (e.target.value !== (d.drawingNumber ?? "")) act(() => api(`/api/development/${p.id}/drawings/${d.id}`, { method: "PUT", body: { drawingNumber: e.target.value, title: d.title, revision: d.revision } })); }} /></label>
          <label>Revision<input defaultValue={d.revision ?? ""} onBlur={(e) => { if (e.target.value !== (d.revision ?? "")) act(() => api(`/api/development/${p.id}/drawings/${d.id}`, { method: "PUT", body: { drawingNumber: d.drawingNumber, title: d.title, revision: e.target.value } })); }} /></label>
        </div>
      ))}
      <label className="btn ghost no-print">Upload a drawing<input type="file" hidden accept=".pdf,.png,.jpg,.jpeg,.tif,.tiff,.dwg,.dxf" onChange={(e) => {
        const file = e.target.files?.[0]; if (!file) return;
        const fd = new FormData(); fd.append("file", file);
        act(() => upload(`/api/development/${p.id}/drawings`, fd));
        e.target.value = "";
      }} /></label>
      <div className="section-label">Development forms</div>
      <p className="muted">The form keeps the name it already has and still locks after saving. Type the TRP-year-xxxx name here if you want it on the packet.</p>
      {p.links.filter((l) => l.kind === "form").map((l) => <div key={l.id}>{l.label || l.form?.reference || l.form?.title} · {l.form?.status} <button className="mini ghost" onClick={() => act(() => api(`/api/development/${p.id}/links/${l.id}`, { method: "DELETE" }))}>Remove</button></div>)}
      <div className="fields no-print">
        <label>Form<select value={formId} onChange={(e) => setFormId(e.target.value)}><option value="">Pick a filled development form…</option>{forms.map((f) => <option key={f.id} value={f.id}>{f.templateTitle}{f.reference ? ` · ${f.reference}` : ""}</option>)}</select></label>
        <label>TRP name <small>typed</small><input value={trp} placeholder="TRP-2026-0001" onChange={(e) => setTrp(e.target.value)} /></label>
        <button className="btn" disabled={!formId} onClick={() => act(async () => { await api(`/api/development/${p.id}/links`, { method: "POST", body: { kind: "form", targetId: formId, label: trp.trim() || null } }); setFormId(""); setTrp(""); })}>Link form</button>
      </div>
      <div className="section-label">Work orders and test reports</div>
      {p.links.filter((l) => l.kind === "work-order").map((l) => <div key={l.id}>{l.workOrder ? <Link to={`/work-orders/${l.workOrder.id}`}>{l.workOrder.number}</Link> : l.targetId} <button className="mini ghost" onClick={() => act(() => api(`/api/development/${p.id}/links/${l.id}`, { method: "DELETE" }))}>Remove</button></div>)}
      {p.links.filter((l) => l.kind === "test").map((l) => <div key={l.id}><a href={`/api/development/${p.id}/files/${l.targetId}`}>{l.test?.name ?? l.label}</a></div>)}
      <div className="fields no-print">
        <label>Work order<select value={woId} onChange={(e) => setWoId(e.target.value)}><option value="">Pick one…</option>{orders.map((o) => <option key={o.id} value={o.id}>{o.number} · {o.title}</option>)}</select></label>
        <button className="btn" disabled={!woId} onClick={() => act(async () => { await api(`/api/development/${p.id}/links`, { method: "POST", body: { kind: "work-order", targetId: woId, label: null } }); setWoId(""); })}>Link work order</button>
        <label className="btn ghost">Upload a test report<input type="file" hidden onChange={(e) => {
          const file = e.target.files?.[0]; if (!file) return;
          const fd = new FormData(); fd.append("file", file);
          act(() => upload(`/api/development/${p.id}/tests`, fd));
          e.target.value = "";
        }} /></label>
      </div>
      <div className="section-label">Release</div>
      {p.releaseChoice && <p>Released to {p.releaseChoice}{p.releasedByName ? ` by ${p.releasedByName}` : ""}{p.releasedAt ? ` · ${fmtDate(p.releasedAt)}` : ""}.{p.releasedPartId && " The part is in the Part Master."} No revision was changed.</p>}
      <div className="fields no-print">
        <label className="check"><input type="radio" name="rel" checked={choice === "production"} onChange={() => setChoice("production")} /> Released to production</label>
        <label className="check"><input type="radio" name="rel" checked={choice === "sell"} onChange={() => setChoice("sell")} /> Released to sell</label>
        <label className="check"><input type="checkbox" checked={addPart} onChange={(e) => setAddPart(e.target.checked)} /> Add the part to the Part Master</label>
        <label className="check"><input type="checkbox" checked={addDrawings} onChange={(e) => setAddDrawings(e.target.checked)} /> Add drawings that have a number to Drawings</label>
        <button className="btn primary" onClick={() => act(async () => {
          const res = await api<{ partNote: string | null }>(`/api/development/${p.id}/release`, { method: "POST", body: { choice, addPart, addDrawings } });
          setReleaseNote(res.partNote ?? "Released. No revision was changed.");
        })}>Release</button>
        {releaseNote && <p className="muted">{releaseNote}</p>}
      </div>
      <ChangeHistory type="development" id={p.id} />
    </section>
  );
}
