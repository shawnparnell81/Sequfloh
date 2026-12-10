import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { NewInspectionButton } from "../../lib/floor";
import type { WoCard, WoPartLine } from "../../lib/wo";
import { PartPicker, WiSelect } from "../wo/Pickers";
import { PartsListEditor, PartsListView, cleanLines } from "../wo/PartsList";
import { fmtDate } from "../admin/AdminFrame";
import { ModuleFrame } from "./Frame";
import { Loading } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

type Insp = { id: string; number: string; partNumber: string | null; quantity: number | null; reason: string | null; priority: string; status: string; inspectionType: string | null; inspectionResult: string | null; productLineId?: string | null; lineName?: string | null; createdAt: string };
type WiFolder = { id: string; name: string; instructions: { id: string; number: string; title: string; status: string; instructionType: string | null }[] };

export function InspectionHome() {
  const navigate = useNavigate();
  const [lineId, setLineId] = useState("");
  const [view, setView] = useState<"requests" | "instructions">("requests");
  const [rows, setRows] = useState<Insp[] | null>(null);
  const [type, setType] = useState("");
  const [folders, setFolders] = useState<{ lines: WiFolder[]; unfiled: WiFolder["instructions"] } | null>(null);
  const [openLine, setOpenLine] = useState<string | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<Insp[]>("/api/inspections?status=open").then(setRows).catch((e) => setError(e.message)); }, []);
  useEffect(() => { if (view === "instructions") api<{ lines: WiFolder[]; unfiled: WiFolder["instructions"] }>("/api/inspections/instructions").then(setFolders).catch((e) => setError(e.message)); }, [view]);
  const shown = (rows ?? []).filter((r) => (!lineId || r.productLineId === lineId) && (!type || r.inspectionType === type));
  const types = ["Incoming", "AQL sampling", "Customer complaint", "Supplier request"];
  return (
    <ModuleFrame title="Inspection" kicker="Requests keep their existing numbers" lineId={lineId} onLine={setLineId}
      actions={<><NewInspectionButton /><NewInspectionButton type="AQL sampling" label="+ AQL inspection" /></>}>
      {error && <div className="error">{error}</div>}
      <div className="chips-filter no-print">
        <button className={view === "requests" ? "on" : ""} onClick={() => setView("requests")}>Requests</button>
        <button className={view === "instructions" ? "on" : ""} onClick={() => setView("instructions")}>Work instructions</button>
      </div>
      {view === "requests" && <>
        <div className="chips-filter">{[["", "All"], ...types.map((t) => [t, t] as [string, string])].map(([k, l]) => <button key={l} className={type === k ? "on" : ""} onClick={() => setType(k)}>{l}</button>)}</div>
        {shown.length === 0 && <EmptyState icon="check" title={`No open inspection requests${type ? ` for ${type}` : ""}`} hint="All caught up." />}
        {shown.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Number</th><th>Type</th><th>Part</th><th>Line</th><th>Result</th><th>Status</th></tr></thead>
            <tbody>{shown.map((r) => (
              <tr key={r.id} onClick={() => navigate(`/inspections/${r.id}`)}>
                <td className="strong mono">{r.number}</td><td>{r.inspectionType ?? "—"}</td><td className="mono">{r.partNumber ?? "—"}</td>
                <td>{r.lineName ?? "—"}</td><td>{r.inspectionResult ?? "—"}</td><td>{r.status}</td>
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
          <thead><tr><th>Number</th><th>Title</th><th>Part</th><th>Line</th><th>Status</th><th>Opened</th></tr></thead>
          <tbody>{shown.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/work-orders/${r.id}`)}>
              <td className="strong mono">{r.number}</td><td>{r.title}</td><td className="mono">{r.partNumber ?? "—"}</td><td>{r.lineName ?? "—"}</td><td>{r.status}</td><td>{fmtDate(r.createdAt)}</td>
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

export function FaiHome() {
  const navigate = useNavigate();
  const [lineId, setLineId] = useState("");
  const [rows, setRows] = useState<WoCard[] | null>(null);
  const [review, setReview] = useState<{ id: string; number: string; title: string; status: string; partNumber: string | null }[]>([]);
  const [error, setError] = useState("");
  useEffect(() => {
    api<WoCard[]>("/api/wo?kind=fai").then(setRows).catch((e) => setError(e.message));
    api<{ id: string; number: string; title: string; status: string; partNumber: string | null }[]>("/api/wo/fai-review").then(setReview).catch(() => setReview([]));
  }, []);
  const shown = (rows ?? []).filter((r) => !lineId || r.productLineId === lineId);
  return (
    <ModuleFrame title="FAI" kicker="Existing FAI work orders" lineId={lineId} onLine={setLineId}
      actions={<Link className="btn primary" to="/work-orders/new?kind=fai">+ New FAI order</Link>}>
      {error && <div className="error">{error}</div>}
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
          <thead><tr><th>Number</th><th>Title</th><th>Part</th><th>Line</th><th>Status</th></tr></thead>
          <tbody>{shown.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/work-orders/${r.id}`)}>
              <td className="mono strong">{r.number}</td><td>{r.title}</td><td className="mono">{r.partNumber ?? "—"}</td><td>{r.lineName ?? "—"}</td><td>{r.status}</td>
            </tr>
          ))}</tbody>
        </table>
      )}
    </ModuleFrame>
  );
}
