import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import type { AssemblyValues, BrandRec, CustomerRec, Line, LinkedDrawing, PartDetail } from "../../lib/eng";
import { assemblyFields, componentFields, crossRefFields, statusTone } from "../../lib/eng";
import { SourceBadge } from "../../components/SourceBadge";
import { RecordBar } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";
import { PickDrawing } from "./LinkDialogs";
import { ChangeHistory } from "../../components/ChangeHistory";
import { PartHistory } from "../../components/PartHistory";
import { Copy } from "../../components/Copy";
import { DrawingViewer } from "../../components/DrawingViewer";

type Form = { productLineId: string; partNumber: string; description: string; drawingNumber: string; customerIds: string[]; brandIds: string[]; upc: string; notes: string; numbers: Record<string, string> };

export function PartRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [p, setP] = useState<PartDetail | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [customers, setCustomers] = useState<CustomerRec[]>([]);
  const [brands, setBrands] = useState<BrandRec[]>([]);
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState<Form | null>(null);
  const [saving, setSaving] = useState(false);
  const [picking, setPicking] = useState<null | "add" | "replace">(null);
  const [error, setError] = useState("");
  const [asm, setAsm] = useState<AssemblyValues | null>(null);
  useTabTitle(p?.partNumber);

  const load = useCallback(() => api<PartDetail>(`/api/eng/parts/${id}`).then(setP).catch((e) => setError(e.message)), [id]);
  useEffect(() => {
    load(); api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined);
    api<CustomerRec[]>("/api/eng/customers").then(setCustomers).catch(() => undefined);
    api<BrandRec[]>("/api/eng/brands").then(setBrands).catch(() => undefined);
  }, [load]);

  if (!p) return <EngFrame title="Part Master">{error && <div className="error">{error}</div>}</EngFrame>;
  const all: LinkedDrawing[] = p.drawings ?? (p.drawing ? [p.drawing] : []);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  const startEdit = () => {
    setForm({ productLineId: p.productLineId, partNumber: p.partNumber, description: p.description ?? "", drawingNumber: p.drawingNumber ?? "", customerIds: (p.customers ?? []).map((c) => c.id), brandIds: (p.brands ?? []).map((b) => b.id), upc: p.upc ?? "", notes: p.notes ?? "", numbers: Object.fromEntries((p.numberFields ?? []).map((d) => [d.key, p.numbers?.find((n) => n.key === d.key)?.value ?? ""])) });
    setEditing(true);
  };
  const save = async () => {
    setSaving(true);
    await act(async () => { await api(`/api/eng/parts/${p.id}`, { method: "PUT", body: form }); setEditing(false); });
    setSaving(false);
  };
  const field = (k: Exclude<keyof Form, "numbers" | "customerIds" | "brandIds">, label: string, area = false) => (
    <label>{label}{area
      ? <textarea value={form![k]} onChange={(e) => setForm({ ...form!, [k]: e.target.value })} rows={3} />
      : <input value={form![k]} onChange={(e) => setForm({ ...form!, [k]: e.target.value })} />}</label>
  );

  return (
    <EngFrame title="Part Master" bare>
      <nav className="crumbs no-print"><Link to="/engineering">Part Master</Link><span><i>/</i><Link to="/engineering">{p.lineName}</Link></span><span><i>/</i><a>{p.partNumber}</a></span></nav>
      {error && <div className="error">{error}</div>}
      <article className="record part">
        <div className="record-head">
          <div><div className="record-kind">Part · {p.lineName}</div><h1 className="record-title mono">{p.partNumber}<Copy value={p.partNumber} label="part number" /></h1>{p.description && <div className="record-sub">{p.description}</div>}</div>
          <RecordBar editing={editing} saving={saving} canEdit={can("parts.edit")} canDelete={can("parts.delete")} recordName={`part ${p.partNumber}`}
            onEdit={startEdit} onSave={save} onCancel={() => (editing ? setEditing(false) : navigate("/engineering"))}
            onDelete={async () => { try { await api(`/api/eng/parts/${p.id}`, { method: "DELETE" }); navigate("/engineering"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        <div className="part-grid">
        <div className="part-info">
        {editing && form ? (
          <div className="fields two">
            <label>Product line<select value={form.productLineId} onChange={(e) => setForm({ ...form, productLineId: e.target.value })}>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
            {field("partNumber", "Part number")}
            {field("description", "Description")}
            {field("drawingNumber", "Drawing number")}
            <fieldset className="checks"><legend>Customers <small>a part can be for more than one; Admin keeps the list</small></legend>
              {customers.filter((c) => !c.isHidden || form.customerIds.includes(c.id)).map((c) => (
                <label key={c.id} className="check"><input type="checkbox" checked={form.customerIds.includes(c.id)}
                  onChange={(e) => setForm({ ...form, customerIds: e.target.checked ? [...form.customerIds, c.id] : form.customerIds.filter((x) => x !== c.id) })} />{c.name}</label>
              ))}
              {customers.length === 0 && <span className="muted">No customers on the list yet.</span>}
            </fieldset>
            <fieldset className="checks"><legend>Brands <small>a part can be under more than one; Admin keeps the list</small></legend>
              {brands.filter((b) => !b.isHidden || form.brandIds.includes(b.id)).map((b) => (
                <label key={b.id} className="check"><input type="checkbox" checked={form.brandIds.includes(b.id)}
                  onChange={(e) => setForm({ ...form, brandIds: e.target.checked ? [...form.brandIds, b.id] : form.brandIds.filter((x) => x !== b.id) })} />{b.name}</label>
              ))}
              {brands.length === 0 && <span className="muted">No brands on the list yet.</span>}
            </fieldset>
            <label>UPC <small>as the company has it</small><input className="mono" value={form.upc} maxLength={14} onChange={(e) => setForm({ ...form, upc: e.target.value })} /></label>
            {p.numberFields?.map((d) => (
              <label key={d.key}>{d.label}<input className="mono" value={form.numbers[d.key] ?? ""} maxLength={d.max} onChange={(e) => setForm({ ...form, numbers: { ...form.numbers, [d.key]: e.target.value } })} /></label>
            ))}
            {field("notes", "Notes", true)}
          </div>
        ) : (
          <PartFacts p={p} />
        )}
        </div>
        <div className="part-drawings">
        <div className="section-label inset">{all.length > 1 ? `Linked drawings · ${all.length}` : "Linked drawing"}
          {can("parts.link") && all.length > 0 && <button className="mini" onClick={() => setPicking("add")}>Link another drawing</button>}
        </div>
        {all.length > 0 ? all.map((d, i) => (
          <div className="linked-box" key={d.id}>
            <div className="dwg-title-row">
              <SourceBadge source={d.source ?? d.vendor} />
              <Link to={`/engineering/drawings/${d.id}`} className={`dchip big t-${statusTone(d.status)}`}>{d.drawingNumber}{d.revision ? <i>Rev {d.revision}</i> : null}</Link>
            </div>
            {i === 0 && d.revisionId && <Preview revisionId={d.revisionId} fileName={d.fileName ?? ""} open={() => navigate(`/engineering/drawings/${d.id}`)} number={d.drawingNumber} />}
            <div className="muted">{[d.folderPath, d.title].filter(Boolean).join(" · ")}{(d.folderPath || d.title) && " · "}{d.status && `${d.status} · `}linked {fmtDate(d.linkedAt)}{d.linkedByName && ` by ${d.linkedByName}`}{d.method === "drawing-number" ? " with Link drawings" : d.method === "sensen" ? " by Sensen #" : d.method === "jinbo" ? " by Jinbo part #" : d.method === "import" ? " in the source data (carried over by the import)" : " by hand"}</div>
            <div className="panel-acts no-print">
              {d.revisionId && <a className="btn" href={`/api/eng/drawings/revisions/${d.revisionId}/file`}>Download {d.fileName}</a>}
              {can("parts.link") && all.length === 1 && <button className="btn" onClick={() => setPicking("replace")}>Change link</button>}
              {can("parts.link") && <button className="btn ghost" onClick={() => act(() => api(`/api/eng/parts/${p.id}/link?drawingId=${d.id}`, { method: "DELETE" }))}>Unlink</button>}
            </div>
          </div>
        )) : (
          <div className="linked-box">
            <span className="nodwg">No drawing linked</span>
            {can("parts.link") && <button className="btn no-print" onClick={() => setPicking("add")}>Link a drawing</button>}
          </div>
        )}
        </div>
        </div>
        {(p.lineName.trim().toLowerCase() === "csa" || p.assembly) && (
          <>
            <div className="section-label inset">Cross-reference</div>
            {asm ? (
              <div className="xref">
                <div className="fields row xref-edit">
                  {crossRefFields.map(([k, label]) => <label key={k}>{label}<input className="mono" maxLength={k === "jinboPn" ? 500 : 100} value={asm[k] ?? ""} onChange={(e) => setAsm({ ...asm, [k]: e.target.value })} /></label>)}
                </div>
                <h3>Components</h3>
                <div className="fields row xref-edit">
                  {componentFields.map(([k, label]) => <label key={k}>{label}<input className="mono" maxLength={100} value={asm[k] ?? ""} onChange={(e) => setAsm({ ...asm, [k]: e.target.value })} /></label>)}
                </div>
                <div className="panel-acts no-print">
                  <button className="btn primary" onClick={() => act(async () => { await api(`/api/eng/parts/${p.id}/assembly`, { method: "PUT", body: { values: asm } }); setAsm(null); })}>Save cross-reference</button>
                  <button className="btn ghost" onClick={() => setAsm(null)}>Cancel</button>
                </div>
              </div>
            ) : p.assembly ? (
              <>
                <div className="xref">
                  <div className="xref-grid">
                    {crossRefFields.filter(([k]) => k !== "napaPn" || p.assembly!.values.napaPn).map(([k, label]) => (
                      <div className="xref-item" key={k}><span className="k">{label}</span><span className="v">{k === "sensenNumber" && p.assembly!.sensenDrawing
                        ? <Link to={`/engineering/drawings/${p.assembly!.sensenDrawing.id}`} className="dchip">{p.assembly!.values[k]}</Link>
                        : (p.assembly!.values[k] ?? "—")}</span></div>
                    ))}
                  </div>
                  <h3>Components</h3>
                  <div className="xref-grid">
                    {componentFields.map(([k, label]) => (
                      <div className="xref-item" key={k}><span className="k">{label}</span><span className="v">{p.assembly!.values[k] ?? "—"}</span></div>
                    ))}
                  </div>
                  <div className="muted xref-meta">Last change {fmtDate(p.assembly.updatedAt)}{p.assembly.updatedByName && ` · ${p.assembly.updatedByName}`}</div>
                </div>
                {can("parts.edit") && <div className="panel-acts no-print inset"><button className="btn" onClick={() => setAsm({ ...p.assembly!.values })}>Edit cross-reference</button>
                  <button className="btn ghost danger-text" onClick={() => { if (window.confirm(`Remove all cross-reference numbers from ${p.partNumber}? The part itself stays.`)) act(() => api(`/api/eng/parts/${p.id}/assembly`, { method: "PUT", body: { values: Object.fromEntries(assemblyFields.map(([k]) => [k, null])) } })); }}>Remove cross-reference</button></div>}
              </>
            ) : (
              <div className="linked-box">
                <span className="nodwg">No cross-reference numbers</span>
                {can("parts.edit") && <button className="btn no-print" onClick={() => setAsm(Object.fromEntries(assemblyFields.map(([k]) => [k, null])) as AssemblyValues)}>Add cross-reference</button>}
              </div>
            )}
          </>
        )}
        <div className="section-label inset">Past issues</div>
        <PartHistory partId={p.id} />
      </article>
      {picking && <PickDrawing partNumber={p.partNumber} onClose={() => setPicking(null)}
        onPick={async (d) => { await act(() => api(`/api/eng/parts/${p.id}/link`, { method: "PUT", body: { drawingId: d.id, add: picking === "add" } })); setPicking(null); }} />}
      <ChangeHistory type="part" id={p.id} />
    </EngFrame>
  );
}

/** The part's details in short groups. A field with nothing in it is left out. */
function PartFacts({ p }: { p: PartDetail }) {
  const customers = p.customers?.length ? p.customers.map((c) => c.name).join(", ") : p.customer;
  const brands = p.brands?.length ? p.brands.map((b) => b.name).join(", ") : null;
  const numbers = (p.numbers ?? []).filter((n) => n.value);
  // "OR #", "NAPA US #", "LINYI PN" are numbers people copy; the rest describe where the part goes.
  const isNumber = (label: string) => /#|\bPN\b|number/i.test(label);
  const fact = (label: string, value: string | null | undefined, copy = false) => value
    ? <div className="fact" key={label}><span className="k">{label}</span><span className={`v${copy ? " mono" : ""}`}>{value}{copy && <Copy value={value} label={label} />}</span></div>
    : null;
  return (
    <div className="part-facts">
      <section>
        <h3>Identity</h3>
        <div className="facts">
          {fact("Drawing number", p.drawingNumber, true)}
          {fact("Customers", customers)}
          {fact("Brands", brands)}
        </div>
      </section>
      {(p.upc || numbers.some((n) => isNumber(n.label))) && (
        <section>
          <h3>Part numbers</h3>
          <div className="facts">
            {fact("UPC", p.upc, true)}
            {numbers.filter((n) => isNumber(n.label)).map((n) => fact(n.label, n.value, true))}
          </div>
        </section>
      )}
      {numbers.some((n) => !isNumber(n.label)) && (
        <section>
          <h3>Application</h3>
          <div className="facts">{numbers.filter((n) => !isNumber(n.label)).map((n) => fact(n.label, n.value))}</div>
        </section>
      )}
      {p.notes && <section><h3>Notes</h3><p className="pre">{p.notes}</p></section>}
      <p className="muted small">Added {fmtDate(p.createdAt)}{p.createdByName && ` by ${p.createdByName}`} · Last change {fmtDate(p.updatedAt)}{p.updatedByName && ` by ${p.updatedByName}`}</p>
    </div>
  );
}

/** The first page of the linked drawing, so the part can be checked at a glance. Click to open it. */
function Preview({ revisionId, fileName, number, open }: { revisionId: string; fileName: string; number: string; open: () => void }) {
  const ext = fileName.split(".").pop()?.toLowerCase() ?? "";
  const kind = ext === "pdf" ? "pdf" : ["png", "jpg", "jpeg", "gif", "webp"].includes(ext) ? "image" : null;
  if (!kind) return null;
  return (
    <div className="dwg-preview no-print">
      <DrawingViewer src={`/api/eng/drawings/revisions/${revisionId}/file`} kind={kind} marks={[]} tool="none" selectedId={null} onSelect={() => undefined} onAdd={() => undefined} />
      <button type="button" className="dwg-preview-open" aria-label={`Open drawing ${number}`} onClick={open}><span>Open drawing</span></button>
    </div>
  );
}
