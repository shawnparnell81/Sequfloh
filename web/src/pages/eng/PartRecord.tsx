import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import type { Line, PartDetail } from "../../lib/eng";
import { statusTone } from "../../lib/eng";
import { RecordBar } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";
import { PickDrawing } from "./LinkDialogs";

type Form = { productLineId: string; partNumber: string; description: string; drawingNumber: string; customer: string; notes: string };

export function PartRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [p, setP] = useState<PartDetail | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState<Form | null>(null);
  const [saving, setSaving] = useState(false);
  const [picking, setPicking] = useState(false);
  const [error, setError] = useState("");
  useTabTitle(p?.partNumber);

  const load = useCallback(() => api<PartDetail>(`/api/eng/parts/${id}`).then(setP).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, [load]);

  if (!p) return <EngFrame title="Part Master">{error && <div className="error">{error}</div>}</EngFrame>;
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  const startEdit = () => {
    setForm({ productLineId: p.productLineId, partNumber: p.partNumber, description: p.description ?? "", drawingNumber: p.drawingNumber ?? "", customer: p.customer ?? "", notes: p.notes ?? "" });
    setEditing(true);
  };
  const save = async () => {
    setSaving(true);
    await act(async () => { await api(`/api/eng/parts/${p.id}`, { method: "PUT", body: form }); setEditing(false); });
    setSaving(false);
  };
  const field = (k: keyof Form, label: string, area = false) => (
    <label>{label}{area
      ? <textarea value={form![k]} onChange={(e) => setForm({ ...form!, [k]: e.target.value })} rows={3} />
      : <input value={form![k]} onChange={(e) => setForm({ ...form!, [k]: e.target.value })} />}</label>
  );

  return (
    <EngFrame title="Part Master">
      <nav className="crumbs no-print"><Link to="/engineering">Part Master</Link><span><i>/</i><Link to="/engineering">{p.lineName}</Link></span><span><i>/</i><a>{p.partNumber}</a></span></nav>
      {error && <div className="error">{error}</div>}
      <article className="record">
        <div className="record-head">
          <div><div className="record-kind">Part · {p.lineName}</div><h1 className="record-title mono">{p.partNumber}</h1></div>
          <RecordBar editing={editing} saving={saving} canEdit={can("parts.edit")} canDelete={can("parts.delete")} recordName={`part ${p.partNumber}`}
            onEdit={startEdit} onSave={save} onCancel={() => (editing ? setEditing(false) : navigate("/engineering"))}
            onDelete={async () => { try { await api(`/api/eng/parts/${p.id}`, { method: "DELETE" }); navigate("/engineering"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {editing && form ? (
          <div className="fields two">
            <label>Product line<select value={form.productLineId} onChange={(e) => setForm({ ...form, productLineId: e.target.value })}>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
            {field("partNumber", "Part number")}
            {field("description", "Description")}
            {field("drawingNumber", "Drawing number")}
            {field("customer", "Customer")}
            {field("notes", "Notes", true)}
          </div>
        ) : (
          <dl className="props">
            <dt>Description</dt><dd>{p.description ?? "—"}</dd>
            <dt>Drawing number</dt><dd className="mono">{p.drawingNumber ?? "—"}</dd>
            <dt>Customer</dt><dd>{p.customer ?? "—"}</dd>
            <dt>Notes</dt><dd className="pre">{p.notes ?? "—"}</dd>
            <dt>Added</dt><dd>{fmtDate(p.createdAt)}{p.createdByName && ` · ${p.createdByName}`}</dd>
            <dt>Last change</dt><dd>{fmtDate(p.updatedAt)}{p.updatedByName && ` · ${p.updatedByName}`}</dd>
          </dl>
        )}
        <div className="section-label inset">Linked drawing</div>
        <div className="linked-box">
          {p.drawing ? (
            <>
              <Link to={`/engineering/drawings/${p.drawing.id}`} className={`dchip big t-${statusTone(p.drawing.status)}`}>{p.drawing.drawingNumber}{p.drawing.revision ? <i>Rev {p.drawing.revision}</i> : null}</Link>
              <div className="muted">{p.drawing.title} · {p.drawing.status} · linked {fmtDate(p.drawing.linkedAt)}{p.drawing.linkedByName && ` by ${p.drawing.linkedByName}`}{p.drawing.method === "drawing-number" ? " with Link drawings" : " by hand"}</div>
              <div className="panel-acts no-print">
                {p.drawing.revisionId && <a className="btn" href={`/api/eng/drawings/revisions/${p.drawing.revisionId}/file`}>Download {p.drawing.fileName}</a>}
                {can("parts.link") && <button className="btn" onClick={() => setPicking(true)}>Change link</button>}
                {can("parts.link") && <button className="btn ghost" onClick={() => act(() => api(`/api/eng/parts/${p.id}/link`, { method: "DELETE" }))}>Unlink</button>}
              </div>
            </>
          ) : (
            <>
              <span className="nodwg">No drawing linked</span>
              {can("parts.link") && <button className="btn no-print" onClick={() => setPicking(true)}>Link a drawing</button>}
            </>
          )}
        </div>
      </article>
      {picking && <PickDrawing partNumber={p.partNumber} onClose={() => setPicking(false)}
        onPick={async (d) => { await act(() => api(`/api/eng/parts/${p.id}/link`, { method: "PUT", body: { drawingId: d.id } })); setPicking(false); }} />}
    </EngFrame>
  );
}
