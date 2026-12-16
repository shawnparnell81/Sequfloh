import { useCallback, useEffect, useRef, useState, type DragEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { BrandRec, CustomerRec, DrawingRow, Line, PartList, PartRow } from "../../lib/eng";
import { statusTone } from "../../lib/eng";
import { Menu } from "../../components/Menu";
import { ColumnMenu } from "../../components/ColumnMenu";
import { Copy } from "../../components/Copy";
import { useColumns, type Column } from "../../lib/columns";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";
import { LinkByNumber, PickDrawing } from "./LinkDialogs";
import { PartsImport } from "./PartsImport";
import { AssemblyImport } from "./AssemblyImport";
import { useImportsOn } from "../../lib/imports";
import { SkeletonRows } from "../../components/Skeleton";

type Draft = { partNumber: string; description: string; drawingNumber: string; customer: string; upc: string };
const blank: Draft = { partNumber: "", description: "", drawingNumber: "", customer: "", upc: "" };
/** Rows fetched at a time; Show more fetches the next lot. The filter counts always cover every part. */
const PAGE = 2000;
const FILTERS = [["all", "All"], ["noDrawing", "No drawing"], ["linked", "Linked"], ["recent", "Changed this week"]] as const;

const COLUMNS: Column[] = [
  { key: "part", label: "Part number", fixed: true }, { key: "description", label: "Description" }, { key: "drawingNumber", label: "Drawing number" },
  { key: "linked", label: "Linked drawing" }, { key: "customer", label: "Customer" }, { key: "upc", label: "UPC" },
];

export function PartMaster() {
  const { can } = useAuth();
  const importsOn = useImportsOn();
  const navigate = useNavigate();
  const { shown, save: saveColumns } = useColumns("parts", COLUMNS);
  const [lines, setLines] = useState<Line[] | null>(null);
  const [lineId, setLineId] = useState<string>(() => localStorage.getItem("torqd.pm.line") ?? "");
  const [showHidden, setShowHidden] = useState(false);
  const [filter, setFilter] = useState<string>("all");
  const [q, setQ] = useState("");
  const [customerId, setCustomerId] = useState("");
  const [customers, setCustomers] = useState<CustomerRec[]>([]);
  const [brandId, setBrandId] = useState("");
  const [brands, setBrands] = useState<BrandRec[]>([]);
  const [data, setData] = useState<PartList | null>(null);
  const [take, setTake] = useState(PAGE);
  const [error, setError] = useState("");
  const [editId, setEditId] = useState<string | null>(null); // a part id, or "new"
  const [draft, setDraft] = useState<Draft>(blank);
  const [selected, setSelected] = useState<string | null>(null);
  const [picking, setPicking] = useState<PartRow | null>(null);
  const [linking, setLinking] = useState(false);
  const [importFile, setImportFile] = useState<File | null>(null);
  const [asmFile, setAsmFile] = useState<File | null>(null);
  const asmInput = useRef<HTMLInputElement>(null);
  const [deleteAll, setDeleteAll] = useState<string | null>(null);
  const [dropping, setDropping] = useState(false);
  const [tray, setTray] = useState(false);
  const [dropRow, setDropRow] = useState<string | null>(null);
  const [relink, setRelink] = useState<{ part: PartRow; drawing: { id: string; drawingNumber: string } } | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  const loadLines = useCallback(() => api<Line[]>("/api/eng/lines").then((l) => {
    setLines(l);
    setLineId((cur) => (cur && l.some((x) => x.id === cur) ? cur : l.find((x) => !x.isHidden)?.id ?? l[0]?.id ?? ""));
  }).catch((e) => setError(e.message)), []);
  const load = useCallback(() => {
    if (!lineId) { setData(null); return Promise.resolve(); }
    return api<PartList>(`/api/eng/parts?lineId=${lineId}&filter=${filter}&q=${encodeURIComponent(q)}${customerId ? `&customerId=${customerId}` : ""}${brandId ? `&brandId=${brandId}` : ""}&take=${take}`).then(setData).catch((e) => setError(e.message));
  }, [lineId, filter, q, customerId, brandId, take]);
  useEffect(() => setTake(PAGE), [lineId, filter, q, customerId, brandId]);
  useEffect(() => { loadLines(); }, [loadLines]);
  const loadCustomers = useCallback(() => api<CustomerRec[]>("/api/eng/customers").then(setCustomers).catch(() => undefined), []);
  useEffect(() => { loadCustomers(); }, [loadCustomers]);
  const loadBrands = useCallback(() => api<BrandRec[]>("/api/eng/brands").then(setBrands).catch(() => undefined), []);
  useEffect(() => { loadBrands(); }, [loadBrands]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  useEffect(() => { if (lineId) localStorage.setItem("torqd.pm.line", lineId); setSelected(null); setEditId(null); }, [lineId]);
  const refresh = async () => { await Promise.all([load(), loadLines(), loadCustomers(), loadBrands()]); };

  const line = lines?.find((l) => l.id === lineId);
  const sel = data?.rows.find((r) => r.id === selected) ?? null;

  const startEdit = (r: PartRow | null) => {
    setEditId(r?.id ?? "new");
    setDraft(r ? { partNumber: r.partNumber, description: r.description ?? "", drawingNumber: r.drawingNumber ?? "", customer: r.customer ?? "", upc: r.upc ?? "" } : blank);
  };
  const save = async () => {
    const existing = data?.rows.find((r) => r.id === editId);
    const body = { productLineId: lineId, ...draft, notes: existing?.notes ?? null };
    try {
      if (editId === "new") await api("/api/eng/parts", { method: "POST", body });
      else await api(`/api/eng/parts/${editId}`, { method: "PUT", body });
      setEditId(null); setError("");
      await refresh();
    } catch (e) { setError((e as Error).message); }
  };
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await refresh(); } catch (e) { setError((e as Error).message); } };

  const onDrop = (e: DragEvent) => {
    e.preventDefault(); setDropping(false);
    const f = e.dataTransfer.files[0];
    if (f && can("parts.edit") && line) setImportFile(f);
  };

  // Drag a drawing from the tray onto a part row to link it. Changing an existing link asks first.
  const linkTo = (part: PartRow, drawing: { id: string; drawingNumber: string }) =>
    act(() => api(`/api/eng/parts/${part.id}/link`, { method: "PUT", body: { drawingId: drawing.id } }));
  const dropDrawing = (e: DragEvent, part: PartRow) => {
    e.preventDefault(); e.stopPropagation(); setDropRow(null);
    const raw = e.dataTransfer.getData(DWG_TYPE);
    if (!raw || !can("parts.link")) return;
    const d = JSON.parse(raw) as { id: string; drawingNumber: string };
    if (part.drawing?.id === d.id) return;
    if (part.drawing) setRelink({ part, drawing: d }); else linkTo(part, d);
  };

  const visibleLines = lines?.filter((l) => !l.isHidden) ?? [];
  const hiddenLines = lines?.filter((l) => l.isHidden) ?? [];

  const cell = (key: string, r: PartRow) => {
    switch (key) {
      case "part": return <td key={key} className="strong mono"><Link to={`/engineering/parts/${r.id}`} onClick={(e) => e.stopPropagation()}>{r.partNumber}</Link><Copy value={r.partNumber} label="part number" /></td>;
      case "description": return <td key={key}>{r.description}</td>;
      case "drawingNumber": return <td key={key} className="mono">{r.drawingNumber}</td>;
      case "linked": return (
        <td key={key}>
          {r.drawing ? (
            <Link className={`dchip t-${statusTone(r.drawing.status)}`} to={`/engineering/drawings/${r.drawing.id}`} onClick={(e) => e.stopPropagation()}>
              {r.drawing.drawingNumber}{r.drawing.revision ? <i>Rev {r.drawing.revision}</i> : null}
            </Link>
          ) : <span className="nodwg">No drawing{can("parts.link") && <button className="mini" onClick={(e) => { e.stopPropagation(); setPicking(r); }}>Link</button>}</span>}
          {r.drawing && (r.drawings ?? 1) > 1 ? <small className="muted"> +{(r.drawings ?? 1) - 1} more</small> : null}
        </td>
      );
      case "customer": return <td key={key}>{r.customer}</td>;
      default: return <td key={key} className="mono small">{r.upc}</td>;
    }
  };

  return (
    <EngFrame title="Part Master" wide
      actions={can("parts.link") && line && <button className="btn primary" onClick={() => setLinking(true)}>Link drawings</button>}>
      {error && <div className="error">{error}</div>}
      {lines && lines.length === 0 && (
        <div className="phase-note"><span className="phase-stamp">Start here</span>
          <p>No product lines yet. {can("lines.manage") ? <Link to="/engineering/lines">Add a product line</Link> : "Ask an Admin to add product lines."} and then add or import parts into it.</p>
          {can("parts.edit") && importsOn && <p><button className="btn primary" onClick={() => fileInput.current?.click()}>Import a Part Master workbook</button> <small className="muted">Each tab goes into the product line with the same name{can("lines.manage") ? "; missing lines are added after you check the preview" : ""}.</small>
            <input ref={fileInput} type="file" accept=".xlsx,.xlsm" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) setImportFile(f); e.target.value = ""; }} /></p>}</div>
      )}
      {lines && lines.length > 0 && (
        <div className="pm">
          <nav className="pm-rail no-print" aria-label="Product lines">
            <div className="rail-head">Product lines</div>
            {visibleLines.map((l) => (
              <button key={l.id} className={l.id === lineId ? "on" : ""} onClick={() => setLineId(l.id)}>
                <span>{l.name}</span><b>{l.parts}</b>
              </button>
            ))}
            {hiddenLines.length > 0 && (
              <>
                <button className="rail-more" onClick={() => setShowHidden(!showHidden)}>{showHidden ? "Hide" : "Show"} {hiddenLines.length} left out</button>
                {showHidden && hiddenLines.map((l) => (
                  <button key={l.id} className={`left-out ${l.id === lineId ? "on" : ""}`} onClick={() => setLineId(l.id)}><span>{l.name}</span><b>{l.parts}</b></button>
                ))}
              </>
            )}
          </nav>

          <div className={`pm-main ${dropping ? "drop" : ""}`}
            onDragOver={(e) => { if (can("parts.edit") && Array.from(e.dataTransfer.types).includes("Files")) { e.preventDefault(); setDropping(true); } }}
            onDragLeave={() => setDropping(false)} onDrop={onDrop}>
            <div className="pm-title">
              <h2>{line?.name}</h2>
              {line && <span className="count">{line.parts} parts · {line.noDrawing} without a drawing</span>}
            </div>
            <div className="pm-tools no-print">
              <input type="search" className="pm-search" placeholder="Search part, description, drawing or customer" value={q} onChange={(e) => setQ(e.target.value)} />
              <select value={customerId} onChange={(e) => setCustomerId(e.target.value)} aria-label="Customer">
                <option value="">All customers</option>
                {customers.filter((c) => !c.isHidden || c.id === customerId).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              </select>
              <select value={brandId} onChange={(e) => setBrandId(e.target.value)} aria-label="Brand">
                <option value="">All brands</option>
                {brands.filter((b) => !b.isHidden || b.id === brandId).map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
              </select>
              <div className="chips-filter">
                {FILTERS.map(([k, label]) => (
                  <button key={k} className={filter === k ? "on" : ""} onClick={() => setFilter(k)}>{label} <b>{data?.counts[k as keyof PartList["counts"]] ?? "–"}</b></button>
                ))}
              </div>
            </div>
            <div className="pm-tools no-print">
              {can("parts.edit") && <button className="btn" onClick={() => startEdit(null)} disabled={editId !== null}>+ Add part</button>}
              {can("parts.link") && <button className={`btn${tray ? " dark" : ""}`} onClick={() => setTray(!tray)}>{tray ? "Close drawing tray" : "Drag drawings onto parts"}</button>}
              <span className="spacer" />
              <ColumnMenu all={COLUMNS} shown={shown} save={saveColumns} />
              <Menu label="Import / export" className="btn ghost">
                {can("parts.edit") && importsOn && <button type="button" onClick={() => fileInput.current?.click()}>Import parts</button>}
                {can("parts.edit") && importsOn && line && <button type="button" onClick={() => asmInput.current?.click()}>Import assembly components</button>}
                <a href={`/api/eng/parts/export?lineId=${lineId}`}>Export CSV</a>
                <a href={`/api/eng/parts/export?lineId=${lineId}&format=xlsx`}>Export Excel</a>
                <button type="button" onClick={() => window.print()}>Print</button>
                {can("parts.delete") && line && line.parts > 0 && <button type="button" className="danger-text" onClick={() => setDeleteAll("")}>Delete all in line</button>}
              </Menu>
              <input ref={asmInput} type="file" accept=".xlsx,.xlsm,.csv" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) setAsmFile(f); e.target.value = ""; }} />
              <input ref={fileInput} type="file" accept=".xlsx,.xlsm,.csv" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) setImportFile(f); e.target.value = ""; }} />
            </div>

            <div className="pm-body">
              <table className="grid-table pm-table">
                <thead><tr>{shown.map((k) => <th key={k}>{k === "drawingNumber" ? <>Drawing number <small>(from file)</small></> : COLUMNS.find((c) => c.key === k)!.label}</th>)}<th className="no-print" /></tr></thead>
                <tbody>
                  {editId === "new" && <EditRow draft={draft} setDraft={setDraft} onSave={save} onCancel={() => setEditId(null)} />}
                  {data?.rows.map((r) => editId === r.id ? (
                    <EditRow key={r.id} draft={draft} setDraft={setDraft} onSave={save} onCancel={() => setEditId(null)} />
                  ) : (
                    <tr key={r.id} className={`${selected === r.id ? "sel" : ""}${dropRow === r.id ? " dwg-drop" : ""}`} onClick={() => setSelected(r.id)} onDoubleClick={() => can("parts.edit") && startEdit(r)}
                      onDragOver={(e) => { if (can("parts.link") && Array.from(e.dataTransfer.types).includes(DWG_TYPE)) { e.preventDefault(); e.stopPropagation(); e.dataTransfer.dropEffect = "link"; setDropRow(r.id); } }}
                      onDragLeave={() => setDropRow((x) => (x === r.id ? null : x))} onDrop={(e) => dropDrawing(e, r)}>
                      {shown.map((k) => cell(k, r))}
                      <td className="no-print row-acts">{can("parts.edit") && <button className="mini ghost" onClick={(e) => { e.stopPropagation(); startEdit(r); }}>Edit</button>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              {!data && <SkeletonRows rows={8} label="Loading parts…" />}
              {data && data.rows.length === 0 && editId !== "new" && (
                <div className="drop-empty"><b>{q || filter !== "all" ? "Nothing matches" : "No parts in this line yet"}</b>
                  {can("parts.edit") && !q && filter === "all" && <span>Drop an Excel or CSV parts file here, or use Add part.</span>}</div>
              )}
              {data && data.rows.length < (data.counts[filter as keyof PartList["counts"]] ?? 0) && (
                <div className="no-print"><button className="btn" onClick={() => setTake(take + PAGE)}>Show {Math.min(PAGE, data.counts[filter as keyof PartList["counts"]] - data.rows.length).toLocaleString()} more</button> <span className="muted small">Showing {data.rows.length.toLocaleString()} of {data.counts[filter as keyof PartList["counts"]].toLocaleString()}</span></div>
              )}
              {can("parts.edit") && <div className="drop-hint no-print">Double-click a row to edit it in place · drop an Excel or CSV file anywhere here to import into {line?.name}</div>}
            </div>
          </div>

          {tray && <DrawingTray lineId={lineId} />}
          {!tray && sel && (
            <aside className="pm-panel no-print">
              <div className="panel-kind">Part<button type="button" className="panel-x" aria-label="Close" onClick={() => setSelected(null)}>×</button></div>
              <h3 className="mono">{sel.partNumber}</h3>
              <p>{sel.description}</p>
              <RecordBar editing={false} canEdit={can("parts.edit")} canDelete={can("parts.delete")} recordName={`part ${sel.partNumber}`}
                onEdit={() => startEdit(sel)} onSave={() => undefined} onCancel={() => setSelected(null)}
                onDelete={() => act(async () => { await api(`/api/eng/parts/${sel.id}`, { method: "DELETE" }); setSelected(null); })} />
              <div className="panel-sec">
                <div className="panel-label">Drawing</div>
                {sel.drawing ? (
                  <>
                    <div className={`dchip big t-${statusTone(sel.drawing.status)}`}>{sel.drawing.drawingNumber}{sel.drawing.revision ? <i>Rev {sel.drawing.revision}</i> : null}</div>
                    <small className="muted">{sel.drawing.title} · {sel.drawing.status}</small>
                    <div className="panel-acts">
                      <button className="btn" onClick={() => navigate(`/engineering/drawings/${sel.drawing!.id}`)}>Open drawing</button>
                      {can("parts.link") && <button className="btn" onClick={() => setPicking(sel)}>Change link</button>}
                      {can("parts.link") && <button className="btn ghost" onClick={() => act(() => api(`/api/eng/parts/${sel.id}/link`, { method: "DELETE" }))}>Unlink</button>}
                    </div>
                  </>
                ) : (
                  <>
                    <div className="nodwg">No drawing linked</div>
                    {can("parts.link") && <div className="panel-acts"><button className="btn" onClick={() => setPicking(sel)}>Link a drawing</button></div>}
                  </>
                )}
              </div>
              <dl className="props tight">
                <dt>Drawing number</dt><dd className="mono">{sel.drawingNumber ?? "—"}</dd>
                <dt>Customer</dt><dd>{sel.customer ?? "—"}</dd>
                <dt>Brands</dt><dd>{sel.brands?.length ? sel.brands.join(", ") : "—"}</dd>
                <dt>UPC</dt><dd className="mono">{sel.upc ?? "—"}</dd>
                {(sel.drawings ?? 0) > 1 && <><dt>Drawings</dt><dd>{sel.drawings} linked · open the full record to see them all</dd></>}
                <dt>Last change</dt><dd>{fmtDate(sel.updatedAt)}{sel.updatedByName && ` · ${sel.updatedByName}`}</dd>
              </dl>
              <Link className="linkish" to={`/engineering/parts/${sel.id}`}>Open full record →</Link>
            </aside>
          )}
        </div>
      )}

      {relink && (
        <Modal title={`Change ${relink.part.partNumber}'s drawing?`} onClose={() => setRelink(null)}
          actions={<button className="rb primary" onClick={async () => { const r = relink; setRelink(null); await linkTo(r.part, r.drawing); }}>Link {relink.drawing.drawingNumber}</button>}>
          <p>It's linked to <b className="mono">{relink.part.drawing?.drawingNumber}</b> now. Linking <b className="mono">{relink.drawing.drawingNumber}</b> replaces that link. Neither drawing is changed.</p>
        </Modal>
      )}
      {picking && (
        <PickDrawing partNumber={picking.partNumber} onClose={() => setPicking(null)}
          onPick={async (d) => { await act(() => api(`/api/eng/parts/${picking.id}/link`, { method: "PUT", body: { drawingId: d.id } })); setPicking(null); }} />
      )}
      {linking && line && <LinkByNumber title={`Link drawings · ${line.name}`} scope={{ productLineId: line.id }} onClose={() => setLinking(false)} onSaved={refresh} />}
      {asmFile && line && <AssemblyImport file={asmFile} lineId={line.id} lineName={line.name} onClose={() => setAsmFile(null)} onSaved={refresh} />}
      {importFile && (line || lines?.length === 0) && <PartsImport file={importFile} lineId={line?.id ?? null} lineName={line?.name ?? null} customers={customers} startCustomerId={customerId} brands={brands} startBrandId={brandId} onClose={() => setImportFile(null)} onSaved={refresh} />}
      {deleteAll !== null && line && (
        <Modal title={`Delete all ${line.parts} parts in ${line.name}?`} onClose={() => setDeleteAll(null)}
          actions={<button className="rb danger solid" disabled={deleteAll !== line.name}
            onClick={() => act(async () => { await api(`/api/eng/lines/${line.id}/delete-parts`, { method: "POST", body: { confirm: deleteAll } }); setDeleteAll(null); })}>Delete all</button>}>
          <p>This removes every part in the line and their drawing links. Drawings stay. It can't be undone.</p>
          <label>Type <b>{line.name}</b> to confirm<input value={deleteAll} onChange={(e) => setDeleteAll(e.target.value)} autoFocus /></label>
        </Modal>
      )}
    </EngFrame>
  );
}

function EditRow({ draft, setDraft, onSave, onCancel }: { draft: Draft; setDraft: (d: Draft) => void; onSave: () => void; onCancel: () => void }) {
  const f = (k: keyof Draft, ph: string, auto = false) => (
    <input value={draft[k]} placeholder={ph} autoFocus={auto} onChange={(e) => setDraft({ ...draft, [k]: e.target.value })}
      onKeyDown={(e) => { if (e.key === "Enter") onSave(); if (e.key === "Escape") onCancel(); }} />
  );
  return (
    <tr className="editing static">
      <td>{f("partNumber", "Part number", true)}</td>
      <td>{f("description", "Description")}</td>
      <td>{f("drawingNumber", "Drawing number")}</td>
      <td className="muted">Link after saving</td>
      <td>{f("customer", "Customer")}</td>
      <td>{f("upc", "UPC")}</td>
      <td className="row-acts"><button className="mini save" onClick={onSave}>Save</button><button className="mini ghost" onClick={onCancel}>Cancel</button></td>
    </tr>
  );
}

const DWG_TYPE = "application/x-torqd-drawing";

/** Drawings to drag onto part rows. Searching covers every drawing; this line's come first. */
function DrawingTray({ lineId }: { lineId: string }) {
  const [q, setQ] = useState("");
  const [rows, setRows] = useState<DrawingRow[]>([]);
  useEffect(() => {
    const t = setTimeout(() => api<DrawingRow[]>(`/api/eng/drawings?q=${encodeURIComponent(q.trim())}`)
      .then((r) => setRows([...r.filter((d) => d.productLineId === lineId), ...r.filter((d) => d.productLineId !== lineId)].slice(0, 200))).catch(() => setRows([])), 150);
    return () => clearTimeout(t);
  }, [q, lineId]);
  return (
    <aside className="pm-panel dwg-tray no-print">
      <div className="panel-kind">Drawing tray</div>
      <p>Drag a drawing onto a part row to link it. The drawing itself is never changed.</p>
      <input type="search" className="picker-search" placeholder="Find a drawing" value={q} onChange={(e) => setQ(e.target.value)} />
      <div className="tray-list">
        {rows.length === 0 && <div className="muted">No drawings match.</div>}
        {rows.map((d) => (
          <div key={d.id} className="tray-dwg" draggable
            onDragStart={(e) => { e.dataTransfer.setData(DWG_TYPE, JSON.stringify({ id: d.id, drawingNumber: d.drawingNumber })); e.dataTransfer.effectAllowed = "link"; }}>
            <span className="grip">⋮⋮</span>
            <div><b className="mono">{d.drawingNumber}</b><small>{d.revision ? `Rev ${d.revision}` : "No file"}{d.title ? ` · ${d.title}` : ""}</small></div>
            <em>{d.parts}</em>
          </div>
        ))}
      </div>
    </aside>
  );
}
