import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fmtYmd } from "../../lib/dates";
import { useImportsOn } from "../../lib/imports";
import { Modal } from "../../components/Modal";
import { NewInspectionButton } from "../../lib/floor";
import { filterInspectionRows, inspectionBoardRows, type InspectionBoardRow, type OpenInspectionRequest } from "../../lib/inspectionBoard";
import { typeIdsNamed, type WoCard, type WoPartLine, type WoType } from "../../lib/wo";
import { PartPicker, WiSelect } from "../wo/Pickers";
import { PartsListEditor, PartsListView, cleanLines } from "../wo/PartsList";
import { fmtDate } from "../admin/AdminFrame";
import { ModuleFrame } from "./Frame";
import { Loading } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

type WiFolder = { id: string; name: string; instructions: { id: string; number: string; title: string; status: string; instructionType: string | null }[] };

export function InspectionHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const seeOrders = can("wo.view");
  const [lineId, setLineId] = useState("");
  const [view, setView] = useState<"requests" | "instructions">("requests");
  const [rows, setRows] = useState<InspectionBoardRow[] | null>(null);
  const [type, setType] = useState("");
  const [folders, setFolders] = useState<{ lines: WiFolder[]; unfiled: WiFolder["instructions"] } | null>(null);
  const [openLine, setOpenLine] = useState<string | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let live = true;
    (async () => {
      try {
        const reqs = await api<OpenInspectionRequest[]>("/api/inspections?status=open");
        let orders: WoCard[] = [];
        if (seeOrders) {
          try {
            const types = await api<WoType[]>("/api/wo-types");
            const ids = typeIdsNamed(types, "Inspection request");
            orders = (await Promise.all(ids.map((id) => api<WoCard[]>(`/api/wo?status=open&typeId=${id}`)))).flat();
          } catch (e) { if (live) setError((e as Error).message); }
        }
        if (live) setRows(inspectionBoardRows(reqs, orders));
      } catch (e) { if (live) setError((e as Error).message); }
    })();
    return () => { live = false; };
  }, [seeOrders]);
  useEffect(() => { if (view === "instructions") api<{ lines: WiFolder[]; unfiled: WiFolder["instructions"] }>("/api/inspections/instructions").then(setFolders).catch((e) => setError(e.message)); }, [view]);
  const shown = filterInspectionRows(rows ?? [], lineId, type);
  const types = ["Incoming", "AQL sampling", "Customer complaint", "Supplier request"];
  return (
    <ModuleFrame title="Inspection" kicker="Requests keep their existing numbers" lineId={lineId} onLine={setLineId} fill
      actions={<><NewInspectionButton /><NewInspectionButton type="AQL sampling" label="+ AQL inspection" /></>}>
      {error && <div className="error">{error}</div>}
      <div className="chips-filter no-print">
        <button className={view === "requests" ? "on" : ""} onClick={() => setView("requests")}>Requests</button>
        <button className={view === "instructions" ? "on" : ""} onClick={() => setView("instructions")}>Work instructions</button>
      </div>
      {view === "requests" && <>
        <div className="chips-filter">{[["", "All"], ...types.map((t) => [t, t] as [string, string])].map(([k, l]) => <button key={l} className={type === k ? "on" : ""} onClick={() => setType(k)}>{l}</button>)}</div>
        {rows === null && !error && <p className="muted">Loading…</p>}
        {rows && shown.length === 0 && <EmptyState icon="check" title={`No open inspection requests${type ? ` for ${type}` : ""}`} hint="All caught up." />}
        {rows && shown.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Number</th><th>Title</th><th>Type</th><th>Part</th><th>Line</th><th>Site</th><th>Result</th><th>Status</th></tr></thead>
            <tbody>{shown.map((r) => (
              <tr key={r.href} onClick={() => navigate(r.href)}>
                <td className="strong mono">{r.number}</td><td>{r.title ?? "—"}</td><td>{r.inspectionType ?? "—"}</td><td className="mono">{r.partNumber ?? "—"}</td>
                <td>{r.lineName ?? "—"}</td><td>{r.siteName ?? ""}</td><td>{r.inspectionResult ?? "—"}</td><td>{r.status}</td>
              </tr>
            ))}</tbody>
          </table>
        )}
        <p className="muted"><Link to="/inspections">All inspection requests</Link></p>
      </>}
      {view === "instructions" && folders && (
        <>
          <p className="muted">One folder per product line. These are the work instructions already in Engineering, except FAI instructions. Nothing here is renamed or retyped.</p>
          <table className="grid-table">
            <thead><tr><th>Folder</th><th>Instructions</th></tr></thead>
            <tbody>
              {folders.lines.map((l) => (
                <tr key={l.id} onClick={() => setOpenLine(openLine === l.id ? null : l.id)}>
                  <td className="strong"><span className="fname"><span className="ftype folder">DIR</span>{l.name}</span></td>
                  <td>{l.instructions.length}</td>
                </tr>
              ))}
              <tr onClick={() => setOpenLine(openLine === "none" ? null : "none")}>
                <td className="strong"><span className="fname"><span className="ftype folder">DIR</span>No product line</span></td>
                <td>{folders.unfiled.length}</td>
              </tr>
            </tbody>
          </table>
          {openLine && (
            <ul>{(openLine === "none" ? folders.unfiled : folders.lines.find((l) => l.id === openLine)?.instructions ?? []).map((w) =>
              <li key={w.id}><Link to={`/engineering/wi/${w.id}`}>{w.number}</Link> · {w.title}{w.instructionType ? ` · ${w.instructionType}` : ""}</li>)}
              {(openLine === "none" ? folders.unfiled : folders.lines.find((l) => l.id === openLine)?.instructions ?? []).length === 0 && <li className="muted">None in this folder.</li>}
            </ul>
          )}
        </>
      )}
    </ModuleFrame>
  );
}

export function RepairHome() {
  const navigate = useNavigate();
  const [lineId, setLineId] = useState("");
  const [rows, setRows] = useState<WoCard[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<WoCard[]>("/api/wo?kind=repair&status=open").then(setRows).catch((e) => setError(e.message)); }, []);
  const shown = (rows ?? []).filter((r) => !lineId || r.productLineId === lineId);
  return (
    <ModuleFrame title="Repair" kicker="Open repair work, oldest first" lineId={lineId} onLine={setLineId}
      actions={<Link className="btn primary" to="/work-orders/new?kind=repair">+ New repair order</Link>}>
      {error && <div className="error">{error}</div>}
      {shown.length === 0 && <EmptyState icon="check" title="No open repair orders" hint="All caught up." />}
      {shown.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Number</th><th>Title</th><th>Part</th><th>Line</th><th>Site</th><th>Status</th><th>Opened</th></tr></thead>
          <tbody>{shown.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/work-orders/${r.id}`)}>
              <td className="strong mono">{r.number}</td><td>{r.title}</td><td className="mono">{r.partNumber ?? "—"}</td><td>{r.lineName ?? "—"}</td><td>{r.siteName ?? ""}</td><td>{r.status}</td><td>{fmtDate(r.createdAt)}</td>
            </tr>
          ))}</tbody>
        </table>
      )}
      <ProfileJump />
    </ModuleFrame>
  );
}

function ProfileJump() {
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  return (
    <div className="no-print" style={{ marginTop: 16 }}>
      <button className="btn" onClick={() => setOpen(!open)}>Repair profile for a part</button>
      {open && <div style={{ marginTop: 8 }}><PartPicker value={null} onPick={(p) => p && navigate(`/m/repair/${p.id}`)} /></div>}
      <p className="muted">A profile is optional. Saving one does not change repair orders that already exist, and it does not add required tests.</p>
    </div>
  );
}

type Profile = {
  part: { id: string; partNumber: string; description: string | null; lineName: string };
  drawings: { id: string; drawingNumber: string; title: string | null }[];
  profile: { workInstructionId: string | null; drawingId: string | null; parts: WoPartLine[] } | null;
};

export function RepairProfilePage() {
  const { partId = "" } = useParams();
  const { can } = useAuth();
  const [data, setData] = useState<Profile | null>(null);
  const [wi, setWi] = useState("");
  const [drawingId, setDrawingId] = useState("");
  const [lines, setLines] = useState<WoPartLine[]>([]);
  const [error, setError] = useState("");
  const [msg, setMsg] = useState("");
  useEffect(() => {
    api<Profile>(`/api/repair/profiles/${partId}`).then((d) => {
      setData(d); setWi(d.profile?.workInstructionId ?? ""); setDrawingId(d.profile?.drawingId ?? ""); setLines(d.profile?.parts ?? []);
    }).catch((e) => setError(e.message));
  }, [partId]);
  const save = async () => {
    try {
      await api(`/api/repair/profiles/${partId}`, { method: "PUT", body: { workInstructionId: wi || null, drawingId: drawingId || null, parts: cleanLines(lines) } });
      setMsg("Saved."); setError("");
    } catch (e) { setError((e as Error).message); setMsg(""); }
  };
  if (!data) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening profile…" />}</section>;
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/repair">Repair</Link><span><i>/</i><a>{data.part.partNumber}</a></span></nav>
      {error && <div className="error">{error}</div>}
      <h1 className="record-title mono">{data.part.partNumber}</h1>
      <p className="muted">{data.part.description} · {data.part.lineName}. The drawing choices are the ones already linked on the part.</p>
      {can("wo.edit") ? (
        <div className="fields">
          <label>Repair work instruction <small>optional · not an FAI instruction</small><WiSelect value={wi} onChange={setWi} /></label>
          <label>Drawing <small>already linked to this part</small>
            <select value={drawingId} onChange={(e) => setDrawingId(e.target.value)}>
              <option value="">None</option>
              {data.drawings.map((d) => <option key={d.id} value={d.id}>{d.drawingNumber}{d.title ? ` · ${d.title}` : ""}</option>)}
            </select>
          </label>
          {data.drawings.length === 0 && <p className="muted">This part has no linked drawing, so the profile leaves the drawing blank.</p>}
          <PartsListEditor lines={lines} onChange={setLines} />
          <button className="btn primary" onClick={save}>Save profile</button>{msg && <span className="muted">{msg}</span>}
        </div>
      ) : <PartsListView lines={lines} />}
    </section>
  );
}

const FAI_PART_STATUSES = ["To Be Shipped", "In Transit", "Received", "Awaiting Order", "In Work", "Completed"];

type FaiPartRow = {
  id: string; partNumber: string; productLine: string | null; estimatedArrival: string | null; faiDueDate: string | null;
  status: string; workOrderId: string | null; workOrderNumber: string | null;
};

const blankPart = { partNumber: "", productLine: "", estimatedArrival: "", faiDueDate: "", status: "" };

function dayText(value: string | null) {
  return value ? fmtYmd(value) : "";
}

export function FaiHome() {
  const navigate = useNavigate();
  const importsOn = useImportsOn();
  const fileInput = useRef<HTMLInputElement>(null);
  const [lineId, setLineId] = useState("");
  const [rows, setRows] = useState<WoCard[] | null>(null);
  const [review, setReview] = useState<{ id: string; number: string; title: string; status: string; partNumber: string | null }[]>([]);
  const [parts, setParts] = useState<FaiPartRow[] | null>(null);
  const [error, setError] = useState("");
  const [summary, setSummary] = useState("");
  const [adding, setAdding] = useState(false);
  const [busy, setBusy] = useState(false);
  const [draft, setDraft] = useState(blankPart);
  const loadParts = () => api<FaiPartRow[]>("/api/fai/parts").then(setParts).catch((e) => setError((e as Error).message));
  useEffect(() => {
    api<WoCard[]>("/api/wo?kind=fai").then(setRows).catch((e) => setError(e.message));
    api<{ id: string; number: string; title: string; status: string; partNumber: string | null }[]>("/api/wo/fai-review").then(setReview).catch(() => setReview([]));
    loadParts();
  }, []);
  const shown = (rows ?? []).filter((r) => !lineId || r.productLineId === lineId);
  const saveRow = async (row: FaiPartRow, status: string, faiDueDate: string | null) => {
    const prev = parts;
    setParts((list) => (list ?? []).map((p) => p.id === row.id ? { ...p, status, faiDueDate } : p).filter((p) => p.status !== "Completed"));
    try {
      await api(`/api/fai/parts/${row.id}`, { method: "PUT", body: { status, faiDueDate } });
      setError("");
    } catch (e) { setParts(prev); setError((e as Error).message); }
  };
  const addPart = async () => {
    setBusy(true);
    try {
      await api("/api/fai/parts", { method: "POST", body: {
        partNumber: draft.partNumber, productLine: draft.productLine || null,
        estimatedArrival: draft.estimatedArrival || null, faiDueDate: draft.faiDueDate || null, status: draft.status,
      } });
      setDraft(blankPart); setAdding(false); setError(""); setSummary("");
      await loadParts();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  const importReport = async (file: File) => {
    setBusy(true); setSummary(""); setError("");
    try {
      const fd = new FormData();
      fd.append("file", file);
      const r = await upload<{ added: number; updated: number; skipped: number }>("/api/fai/parts/import", fd);
      setSummary(`Added ${r.added}, updated ${r.updated}, skipped ${r.skipped}.`);
      await loadParts();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <ModuleFrame title="FAI" kicker="Existing FAI work orders" lineId={lineId} onLine={setLineId}
      actions={<>
        <button type="button" className="btn primary" onClick={() => { setDraft(blankPart); setAdding(true); }}>+ New part for FAI</button>
        {importsOn && <button type="button" className="btn" disabled={busy} onClick={() => { if (fileInput.current) { fileInput.current.value = ""; fileInput.current.click(); } }}>Import On the Water report</button>}
        <input ref={fileInput} type="file" accept=".xlsx" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) void importReport(f); }} />
      </>}>
      {error && <div className="error">{error}</div>}
      {adding && (
        <Modal title="New part for FAI" onClose={() => { if (!busy) setAdding(false); }}
          actions={<button type="button" className="rb primary" disabled={busy} onClick={() => void addPart()}>{busy ? "Saving…" : "Add part"}</button>}>
          <div className="fields">
            <label>Part number<input value={draft.partNumber} onChange={(e) => setDraft({ ...draft, partNumber: e.target.value })} /></label>
            <label>Product line <small>optional</small><input value={draft.productLine} onChange={(e) => setDraft({ ...draft, productLine: e.target.value })} /></label>
            <label>Estimated arrival date <small>optional</small><input type="date" value={draft.estimatedArrival} onChange={(e) => setDraft({ ...draft, estimatedArrival: e.target.value })} /></label>
            <label>FAI Due date <small>optional</small><input type="date" value={draft.faiDueDate} onChange={(e) => setDraft({ ...draft, faiDueDate: e.target.value })} /></label>
            <label>Status
              <select value={draft.status} onChange={(e) => setDraft({ ...draft, status: e.target.value })}>
                <option value="">Select a status</option>
                {FAI_PART_STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
              </select>
            </label>
          </div>
        </Modal>
      )}
      <div className="section-label">FAI parts list</div>
      {summary && <p className="save-note">{summary}</p>}
      {/* The side filter matches FAI orders by product line id. This list keeps the report's product line as text, so that filter is not applied here. */}
      {parts !== null && parts.length === 0 && <p className="muted">No parts on the list.</p>}
      {parts !== null && parts.length > 0 && (
        <table className="grid-table fai-parts">
          <thead><tr><th>Part number</th><th>Product line</th><th>Estimated arrival date</th><th>FAI Due date</th><th>Status</th><th>Work order #</th></tr></thead>
          <tbody>{parts.map((p) => (
            <tr key={p.id} className="static">
              <td className="mono strong">{p.partNumber}</td>
              <td>{p.productLine ?? ""}</td>
              <td>{dayText(p.estimatedArrival)}</td>
              <td><input type="date" aria-label={`FAI due date for ${p.partNumber}`} value={p.faiDueDate?.slice(0, 10) ?? ""} onChange={(e) => void saveRow(p, p.status, e.target.value || null)} /></td>
              <td><select aria-label={`Status for ${p.partNumber}`} value={p.status} onChange={(e) => void saveRow(p, e.target.value, p.faiDueDate)}>
                {FAI_PART_STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
              </select></td>
              <td className="mono">{p.workOrderId && p.workOrderNumber ? <Link to={`/work-orders/${p.workOrderId}`}>{p.workOrderNumber}</Link> : ""}</td>
            </tr>
          ))}</tbody>
        </table>
      )}
      <div className="section-label">Waiting for engineering review <span className="count">{review.length}</span></div>
      {review.length === 0 && <p className="muted">Nothing failed and waiting. The close rules are unchanged: a fail other than paint thickness or hardware code comes here.</p>}
      {review.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Number</th><th>Title</th><th>Part</th><th>Status</th></tr></thead>
          <tbody>{review.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/work-orders/${r.id}`)}><td className="mono strong">{r.number}</td><td>{r.title}</td><td className="mono">{r.partNumber ?? "—"}</td><td>{r.status}</td></tr>
          ))}</tbody>
        </table>
      )}
      <div className="section-label">FAI orders</div>
      {shown.length === 0 && <EmptyState icon="clipboard" title="No FAI orders" />}
      {shown.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Number</th><th>Title</th><th>Part</th><th>Line</th><th>Site</th><th>Status</th></tr></thead>
          <tbody>{shown.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/work-orders/${r.id}`)}>
              <td className="mono strong">{r.number}</td><td>{r.title}</td><td className="mono">{r.partNumber ?? "—"}</td><td>{r.lineName ?? "—"}</td><td>{r.siteName ?? ""}</td><td>{r.status}</td>
            </tr>
          ))}</tbody>
        </table>
      )}
    </ModuleFrame>
  );
}
