import { useCallback, useEffect, useState, type ReactNode } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { api, upload as send } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { REPORT_TABS } from "../../lib/reports";
import { Hero, OwnedStrip } from "../../components/Hero";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { PrintButton } from "../../components/RecordBar";
import { Loading, SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

/** Monthly quality report (TMP-ENG-001): one per month, filled from the uploaded trackers and typed in where no file covers it. */
const R = "/api/reports/quality";
const PATH = "/reports/quality";

interface Origin { fileType: string; fileName: string; tab: string; computed: string; overridden: boolean }
interface PartRow { partNumber: string; description: string; totalClaims: number }
interface VehicleRow { name: string; count: number }
interface Note { label: string; text: string }
interface Fai { category: string; totalCompleted: number; passed: number; failed: number; passedWithDeviation: number }
interface Ncr { number: string; partNumber: string; defect: string; disposition: string; status: string }
interface Pair { problem: string; response: string }
interface Body {
  documentId: string; documentRevision: string; documentTitle: string; documentDate?: string | null; approvedById?: string | null; approvedByName: string;
  departmentStatus: string; primaryAchievement: string; criticalRisks: string[];
  totalClaimsRaw: number | null; totalClaimsProcessed: number | null; dmaParts: number | null; carterParts: number | null;
  totalAmountRequested: number | null; partsAmountRequested: number | null; laborAmountRequested: number | null;
  claimsApproved: number | null; claimsDenied: number | null; claimsPending: number | null; claimsPendingNote: string;
  mttfDays: number | null; medianTtfDays: number | null; topParts: PartRow[]; vehicleModels: VehicleRow[];
  rootCause: Note[]; recommendations: Note[];
  alertsTotal: number | null; alertsOpen: number | null; hoursInvestigating: number | null; avgDaysToClose: number | null; alertNotes: string;
  quarantine: string; firstArticle: Fai[];
  ncrCount: number | null; ncrOpen: number | null; ncrClosed: number | null; carCount: number | null; pirCount: number | null; rpnCount: number | null; ncrs: Ncr[];
  recalls: string; collabtic: string; fieldQuestion: string; fitmentIntro: string; fitment: Pair[]; productInfo: Pair[]; blackLabelPallets: string;
  trendImageKey?: string | null; highReturnImageKey?: string | null; vehicleImageKey?: string | null; emailImageKey?: string | null;
  origin: Record<string, Origin>;
}
interface FileRow { id: string; fileType: string; fileName: string; uploadedAt: string; uploadedByName: string; result?: { applied?: boolean; note?: string; warnings?: string[]; skipped?: { tab: string; row: number; reason: string }[]; includedRows?: number; distinctCount?: number | null } }
interface Trend { label: string; current: boolean; hasReport: boolean; totalClaims: number | null; productAlerts: number | null; totalAmount: number | null; partsAmount: number | null; laborAmount: number | null; ratio: string; mttf: string; median: string }
interface Outline { kind: string; text?: string; items?: string[]; headers?: string[]; rows?: string[][]; slot?: string }
interface Detail {
  id: string; year: number; month: number; title: string; status: string; flatRate: number;
  finalizedAt?: string | null; finalizedByName?: string | null; reopenReason?: string | null;
  body: Body; trend: Trend[]; outline: Outline[]; files: FileRow[];
  calculated: { potentialLiability: number | null; approvedLiability: number | null; deniedSavings: number | null; ratio: string; faiTotal: Fai };
}
interface SourceKind { type: string; label: string; hint: string; ready: boolean; extensions: string[]; fills: string[] }
interface ListRow { id: string; year: number; month: number; title: string; status: string; updatedAt: string; createdByName: string }

const empty = "no new data for this month";
const money = (n?: number | null) => (n === null || n === undefined ? empty : n.toLocaleString("en-US", { style: "currency", currency: "USD" }));
const num = (v: string) => (v.trim() === "" ? null : Number(v));
const pictures: SourceKind[] = [
  { type: "email-issues", label: "OR/NAPA email issues picture", hint: "The picture for section 6.9.", ready: true, extensions: [".png", ".jpg", ".jpeg", ".webp"], fills: ["6.9 OR/NAPA Email Issues"] },
  { type: "chart-trend", label: "Trend chart picture", hint: "Replaces the chart drawn from the six-month tables.", ready: true, extensions: [".png", ".jpg", ".jpeg", ".webp"], fills: ["6.2 Labor Claims chart"] },
  { type: "chart-high-return", label: "High-return chart picture", hint: "Replaces the chart drawn from top returning parts.", ready: true, extensions: [".png", ".jpg", ".jpeg", ".webp"], fills: ["6.2.2 Analysis of High-Return Items"] },
  { type: "chart-vehicles", label: "Vehicle model chart picture", hint: "Replaces the chart drawn from vehicle counts.", ready: true, extensions: [".png", ".jpg", ".jpeg", ".webp"], fills: ["Top Vehicle Models"] },
];

function useTabs() {
  const { can } = useAuth();
  return REPORT_TABS.filter((t) => (t.path === "/reports" ? can("chargebacks.view") : can("reports.view"))).map((t) => ({ ...t, on: t.path === PATH }));
}

function FromFile({ origin, field }: { origin: Record<string, Origin>; field: string }) {
  const o = origin?.[field];
  if (!o) return null;
  const where = `${o.fileName}${o.tab ? ` (${o.tab})` : ""}`;
  return <small className={o.overridden ? "mq-from over" : "mq-from"}>{o.overridden ? `Overridden. ${where} had ${o.computed || "blank"}.` : `From ${where}.`}</small>;
}

export function MonthlyQualityList() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const tabs = useTabs();
  const [rows, setRows] = useState<ListRow[] | null>(null);
  const [sources, setSources] = useState<SourceKind[]>([]);
  const [open, setOpen] = useState(false);
  const now = new Date();
  const last = new Date(now.getFullYear(), now.getMonth() - 1, 1);
  const [month, setMonth] = useState(`${last.getFullYear()}-${String(last.getMonth() + 1).padStart(2, "0")}`);
  const [copy, setCopy] = useState(true);
  const [error, setError] = useState("");
  useEffect(() => {
    api<ListRow[]>(R).then(setRows).catch((e) => setError(e.message));
    api<SourceKind[]>(`${R}/sources`).then(setSources).catch(() => {});
  }, []);
  const create = async () => {
    setError("");
    const [y, m] = month.split("-").map(Number);
    try {
      const made = await api<Detail>(R, { method: "POST", body: { year: y, month: m, copyText: copy } });
      navigate(`${PATH}/${made.id}`);
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <>
      <Hero compact title="Monthly Quality Reports" kicker="One quality report per month in the TMP-ENG-001 layout, filled from the trackers you upload. Word and PDF exports."
        actions={<><PrintButton />{can("reports.edit") && <button className="btn primary" onClick={() => setOpen(true)}>+ New monthly quality report</button>}</>} />
      <OwnedStrip active={PATH} items={tabs} />
      <section className="content">
        {error && !open && <div className="error">{error}</div>}
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="chart" title="No monthly quality reports yet" hint={can("reports.edit") ? "Make one with the button above." : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Report</th><th>Status</th><th>Updated</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} onClick={() => navigate(`${PATH}/${r.id}`)}>
                <td className="strong">{r.title}</td>
                <td><span className={`pstat s-${r.status.toLowerCase()}`}>{r.status}</span></td>
                <td>{fmtDate(r.updatedAt)}{r.createdByName && ` · ${r.createdByName}`}</td>
              </tr>))}</tbody>
          </table>
        )}
        <div className="section-label">Source files</div>
        <ul className="mq-sources">{sources.concat(pictures).map((s) => <li key={s.type}><b>{s.label}.</b> {s.ready ? `Fills ${s.fills.join("; ")}.` : s.hint}</li>)}</ul>
      </section>
      {open && (
        <Modal title="New monthly quality report" onClose={() => setOpen(false)} actions={<button className="btn primary" onClick={create}>Create</button>}>
          {error && <div className="error">{error}</div>}
          <div className="fields two">
            <label>Month<input type="month" value={month} onChange={(e) => setMonth(e.target.value)} /></label>
            <label>Starting text<select value={copy ? "copy" : "blank"} onChange={(e) => setCopy(e.target.value === "copy")}>
              <option value="copy">Copy last month's document header</option><option value="blank">Start with the standard header</option>
            </select></label>
          </div>
        </Modal>
      )}
    </>
  );
}

export function MonthlyQualityRecord() {
  const { id = "" } = useParams();
  const { can } = useAuth();
  const [detail, setDetail] = useState<Detail | null>(null);
  const [error, setError] = useState("");
  const [v, setV] = useState(0);
  const load = useCallback(() => api<Detail>(`${R}/${id}`).then((d) => { setDetail(d); setV((x) => x + 1); }).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  if (!detail) return <><Hero compact title="Monthly quality report" /><section className="content">{error ? <div className="error">{error}</div> : <Loading label="Loading…" />}</section></>;
  return detail.status !== "Final" && can("reports.edit") ? <Editor detail={detail} v={v} reload={load} /> : <Reader detail={detail} v={v} reload={load} canReopen={can("reports.edit")} />;
}

function Downloads({ id }: { id: string }) {
  return <><a className="btn ghost" href={`${R}/${id}/pdf`} target="_blank" rel="noreferrer">PDF</a><a className="btn ghost" href={`${R}/${id}/docx`}>Word</a></>;
}

function DeleteDraft({ detail, onError }: { detail: Detail; onError: (m: string) => void }) {
  const navigate = useNavigate();
  const [ask, setAsk] = useState(false);
  return (
    <>
      <button className="btn ghost danger-text" onClick={() => setAsk(true)}>Delete</button>
      {ask && (
        <Modal title={`Delete ${detail.title}?`} onClose={() => setAsk(false)}
          actions={<button className="rb danger solid" onClick={async () => { try { await api(`${R}/${detail.id}`, { method: "DELETE" }); navigate(PATH); } catch (e) { onError((e as Error).message); setAsk(false); } }}>Delete</button>}>
          <p className="muted">The draft and its uploaded trackers are removed. This can't be undone.</p>
        </Modal>
      )}
    </>
  );
}

function Reader({ detail, v, reload, canReopen }: { detail: Detail; v: number; reload: () => void; canReopen: boolean }) {
  const { can } = useAuth();
  const tabs = useTabs();
  const [ask, setAsk] = useState(false);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const reopen = async () => {
    try { await api(`${R}/${detail.id}/reopen`, { method: "POST", body: { reason } }); setAsk(false); reload(); }
    catch (e) { setError((e as Error).message); }
  };
  return (
    <>
      <Hero compact title={detail.title} kicker={detail.status === "Final" ? `Final${detail.finalizedByName ? ` · finalized by ${detail.finalizedByName}` : ""}` : "Draft"}
        actions={<><PrintButton /><Downloads id={detail.id} />{detail.status === "Final" && canReopen && <button className="btn" onClick={() => setAsk(true)}>Reopen</button>}{detail.status !== "Final" && can("reports.delete") && <DeleteDraft detail={detail} onError={setError} />}</>} />
      <OwnedStrip active={PATH} items={tabs} />
      <section className="content mq-view">
        {error && <div className="error">{error}</div>}
        {detail.reopenReason && <p className="hint">Last reopen reason: {detail.reopenReason}</p>}
        <HeaderLines body={detail.body} />
        {detail.outline.map((b, i) => <BlockView key={i} block={b} id={detail.id} v={v} />)}
      </section>
      {ask && (
        <Modal title="Reopen this report" onClose={() => setAsk(false)} actions={<button className="btn primary" disabled={!reason.trim()} onClick={reopen}>Reopen</button>}>
          <label className="mq-wide">Reason<textarea rows={3} value={reason} onChange={(e) => setReason(e.target.value)} /></label>
        </Modal>
      )}
    </>
  );
}

function BlockView({ block, id, v }: { block: Outline; id: string; v: number }) {
  if (block.kind === "status") {
    const color = block.text === "Green" ? "#00FF00" : block.text === "Red" ? "#FF5050" : block.text === "Yellow" ? "#FFFF00" : "transparent";
    return <p>Status of Department: {block.text ? <span style={{ background: color, padding: "0 4px" }}>{block.text}</span> : null}</p>;
  }
  if (block.kind === "title") return <h1 className="mq-title">{block.text}</h1>;
  if (block.kind === "h2") return <h2 className="mq-h2">{block.text}</h2>;
  if (block.kind === "h3") return <h3 className="mq-h3">{block.text}</h3>;
  if (block.kind === "line") return <p>{block.text}</p>;
  if (block.kind === "bullets") return (block.items ?? []).length === 0 ? <p>{empty}</p> : <ul>{(block.items ?? []).map((item, i) => <li key={i}>{item}</li>)}</ul>;
  if (block.kind === "image") return <img className="mq-img" alt={block.slot} src={`${R}/${id}/images/${block.slot}?v=${v}`} />;
  return <table className="grid-table mq-table"><thead><tr>{(block.headers ?? []).map((h) => <th key={h}>{h}</th>)}</tr></thead>
    <tbody>{(block.rows ?? []).map((r, i) => <tr key={i}>{r.map((c, j) => <td key={j}>{c}</td>)}</tr>)}</tbody></table>;
}

function Editor({ detail, v, reload }: { detail: Detail; v: number; reload: () => void }) {
  const tabs = useTabs();
  const { can } = useAuth();
  const [sources, setSources] = useState<SourceKind[]>([]);
  const [people, setPeople] = useState<{ id: string; displayName: string }[]>([]);
  const [body, setBody] = useState<Body>(detail.body);
  const [rate, setRate] = useState(String(detail.flatRate));
  const [error, setError] = useState("");
  const [saved, setSaved] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    api<SourceKind[]>(`${R}/sources`).then(setSources).catch(() => {});
    api<{ id: string; displayName: string }[]>(`${R}/people`).then(setPeople).catch(() => {});
  }, []);
  useEffect(() => { setBody(detail.body); setRate(String(detail.flatRate)); }, [detail]);
  const save = async () => {
    setBusy(true); setError(""); setSaved("");
    try { await api(`${R}/${detail.id}`, { method: "PUT", body: { body, flatRate: Number(rate) } }); setSaved("Saved."); reload(); }
    catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const upload = async (type: string, file: File) => {
    setError(""); setSaved("");
    const fd = new FormData();
    fd.set("type", type);
    fd.set("file", file);
    try { await send(`${R}/${detail.id}/sources`, fd); setSaved(`Uploaded ${file.name}.`); reload(); }
    catch (e) { setError((e as Error).message); }
  };
  const finalize = async () => {
    if (!window.confirm("Finalize this report? It stays locked until someone reopens it with a reason. Save your changes first.")) return;
    try { await api(`${R}/${detail.id}/finalize`, { method: "POST" }); reload(); } catch (e) { setError((e as Error).message); }
  };
  const set = (patch: Partial<Body>) => setBody({ ...body, ...patch });
  const n = (field: keyof Body) => (value: string) => set({ [field]: num(value) } as Partial<Body>);
  const fo = (field: string) => <FromFile origin={body.origin} field={field} />;
  return (
    <>
      <Hero compact title={detail.title} kicker="Draft. Upload the trackers, check every section, Save, then export or Finalize."
        actions={<><PrintButton /><Downloads id={detail.id} />{can("reports.delete") && <DeleteDraft detail={detail} onError={setError} />}<button className="btn" onClick={finalize}>Finalize</button><button className="btn primary" disabled={busy} onClick={save}>Save</button></>} />
      <OwnedStrip active={PATH} items={tabs} />
      <section className="content mq-edit">
        {error && <div className="error">{error}</div>}
        {saved && <p className="hint">{saved}</p>}

        <Section title="Document header">
          <p><b>{body.documentId || "TMP-ENG-001"}: {body.documentTitle || "Monthly Engineering Development Report"}</b></p>
          <div className="fields two">
            <label>Document ID<input value={body.documentId ?? ""} onChange={(e) => set({ documentId: e.target.value })} /></label>
            <label>Rev<input value={body.documentRevision ?? ""} onChange={(e) => set({ documentRevision: e.target.value })} /></label>
            <label>Header title<input value={body.documentTitle ?? ""} onChange={(e) => set({ documentTitle: e.target.value })} /></label>
            <label>Date<input type="date" value={body.documentDate ?? ""} onChange={(e) => set({ documentDate: e.target.value })} /></label>
            <label>Approved By<select value={body.approvedById ?? ""} onChange={(e) => set({ approvedById: e.target.value || null, approvedByName: people.find((p) => p.id === e.target.value)?.displayName ?? "" })}>
              <option value=""></option>{people.map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}
            </select></label>
          </div>
        </Section>

        <Section title="Source files">
          <p className="hint">Upload a workbook to fill the fields it owns. Every filled value stays editable. A value you change is kept if the same file is uploaded again.</p>
          {sources.concat(pictures).map((s) => (
            <div key={s.type} className="mq-source">
              <label className="btn ghost mq-pick">{s.label}<input hidden type="file" accept={s.extensions.join(",")} onChange={(e) => { const f = e.target.files?.[0]; if (f) upload(s.type, f); e.target.value = ""; }} /></label>
              <span className="hint">{s.ready ? `Fills ${s.fills.join("; ")}.` : s.hint}</span>
              {detail.files.filter((f) => f.fileType === s.type).slice(0, 1).map((f) => (
                <div key={f.id} className="mq-file">
                  <small>{f.fileName} · {fmtDate(f.uploadedAt)} · {f.uploadedByName}{f.result?.includedRows != null ? ` · ${f.result.includedRows} rows` : ""}{f.result?.distinctCount != null ? ` · ${f.result.distinctCount} distinct` : ""}</small>
                  {f.result?.note && <small>{f.result.note}</small>}
                  {(f.result?.warnings ?? []).slice(0, 8).map((w, i) => <small key={i}>{w}</small>)}
                  {(f.result?.skipped ?? []).slice(0, 8).map((w, i) => <small key={i} className="mq-from over">{w.tab} row {w.row}: {w.reason}</small>)}
                </div>
              ))}
            </div>
          ))}
        </Section>

        <Section title="6.1 Executive Summary">
          <div className="fields two">
            <label>Status of Department<select value={body.departmentStatus} onChange={(e) => set({ departmentStatus: e.target.value })}><option value=""></option><option>Green</option><option>Yellow</option><option>Red</option></select></label>
          </div>
          <label className="mq-wide">Primary Achievement<textarea rows={2} placeholder={empty} value={body.primaryAchievement} onChange={(e) => set({ primaryAchievement: e.target.value })} /></label>
          <Lines label="Critical Risk/Blocker" rows={body.criticalRisks} onChange={(criticalRisks) => set({ criticalRisks })} />
          <div className="mq-nums">
            <Num label="Total Claims (raw export)" value={body.totalClaimsRaw} onChange={n("totalClaimsRaw")} note={fo("totalClaimsRaw")} />
            <Num label="Total Claims (tracker processed)" value={body.totalClaimsProcessed} onChange={n("totalClaimsProcessed")} note={fo("totalClaimsProcessed")} />
            <Num label="DMA Parts" value={body.dmaParts} onChange={n("dmaParts")} note={fo("dmaParts")} />
            <Num label="Carter / Non-DMA Pumps" value={body.carterParts} onChange={n("carterParts")} note={fo("carterParts")} />
          </div>
          <div className="section-label">Financials</div>
          <div className="mq-nums">
            <Num label="Total Amount Requested" value={body.totalAmountRequested} onChange={n("totalAmountRequested")} money note={fo("totalAmountRequested")} />
            <Num label="Parts Amount Requested" value={body.partsAmountRequested} onChange={n("partsAmountRequested")} money note={fo("partsAmountRequested")} />
            <Num label="Labor Amount Requested" value={body.laborAmountRequested} onChange={n("laborAmountRequested")} money note={fo("laborAmountRequested")} />
          </div>
          <div className="section-label">Financials (payout policy)</div>
          <div className="mq-nums">
            <label>Flat rate<input value={rate} onChange={(e) => setRate(e.target.value)} /></label>
            <Num label="Approved claims" value={body.claimsApproved} onChange={n("claimsApproved")} note={fo("claimsApproved")} />
            <Num label="Denied claims" value={body.claimsDenied} onChange={n("claimsDenied")} note={fo("claimsDenied")} />
            <Num label="Pending / unentered" value={body.claimsPending} onChange={n("claimsPending")} note={fo("claimsPending")} />
            <label>Pending / unentered note<input value={body.claimsPendingNote ?? ""} onChange={(e) => set({ claimsPendingNote: e.target.value })} /></label>
          </div>
          <p className="hint">Saved figures: potential liability {money(detail.calculated.potentialLiability)} · approved liability {money(detail.calculated.approvedLiability)} · denied savings {money(detail.calculated.deniedSavings)} · labor-to-parts ratio {detail.calculated.ratio || empty}.</p>
        </Section>

        <Section title="6.2 Labor Claims">
          <div className="mq-nums">
            <Num label="Mean time to failure (days)" value={body.mttfDays} onChange={n("mttfDays")} note={fo("mttfDays")} />
            <Num label="Median time to failure (days)" value={body.medianTtfDays} onChange={n("medianTtfDays")} note={fo("medianTtfDays")} />
          </div>
          <TrendTable trend={detail.trend} />
          <Chart src={`${R}/${detail.id}/images/trend?v=${v}`} show={Boolean(body.trendImageKey) || detail.trend.some((t) => t.totalClaims != null || t.productAlerts != null)} alt="Six-month trend" />
          <div className="section-label">Top Returning Parts</div>
          <table className="grid-table mq-table"><thead><tr><th>Part Number</th><th>Description / Application</th><th>Total Claims</th><th /></tr></thead>
            <tbody>{body.topParts.map((p, i) => <tr key={i}>
              <td><input value={p.partNumber} onChange={(e) => set({ topParts: body.topParts.map((x, j) => j === i ? { ...x, partNumber: e.target.value } : x) })} /></td>
              <td><input value={p.description} onChange={(e) => set({ topParts: body.topParts.map((x, j) => j === i ? { ...x, description: e.target.value } : x) })} /></td>
              <td><input value={p.totalClaims} onChange={(e) => set({ topParts: body.topParts.map((x, j) => j === i ? { ...x, totalClaims: Number(e.target.value || 0) } : x) })} /></td>
              <td><button className="btn ghost danger-text" onClick={() => set({ topParts: body.topParts.filter((_, j) => j !== i) })}>Remove</button></td>
            </tr>)}</tbody></table>
          {body.topParts.length === 0 && <p>{empty}</p>}
          {body.topParts.length < 10 && <button className="btn ghost" onClick={() => set({ topParts: [...body.topParts, { partNumber: "", description: "", totalClaims: 0 }] })}>+ Add part</button>}
        </Section>

        <Section title="6.2.2 Analysis of High-Return Items">
          <Chart src={`${R}/${detail.id}/images/high-return?v=${v}`} show={Boolean(body.highReturnImageKey) || body.topParts.some((p) => p.totalClaims > 0)} alt="High-return items" />
          <div className="section-label">Top Vehicle Models</div>
          <table className="grid-table mq-table"><thead><tr><th>Vehicle model</th><th>Count</th><th /></tr></thead>
            <tbody>{body.vehicleModels.map((m, i) => <tr key={i}>
              <td><input value={m.name} onChange={(e) => set({ vehicleModels: body.vehicleModels.map((x, j) => j === i ? { ...x, name: e.target.value } : x) })} /></td>
              <td><input value={m.count} onChange={(e) => set({ vehicleModels: body.vehicleModels.map((x, j) => j === i ? { ...x, count: Number(e.target.value || 0) } : x) })} /></td>
              <td><button className="btn ghost danger-text" onClick={() => set({ vehicleModels: body.vehicleModels.filter((_, j) => j !== i) })}>Remove</button></td>
            </tr>)}</tbody></table>
          <button className="btn ghost" onClick={() => set({ vehicleModels: [...body.vehicleModels, { name: "", count: 0 }] })}>+ Add vehicle model</button>
          <Chart src={`${R}/${detail.id}/images/vehicles?v=${v}`} show={Boolean(body.vehicleImageKey) || body.vehicleModels.some((m) => m.name && m.count > 0)} alt="Vehicle models" />
        </Section>

        <Section title="6.2.3 Root Cause Analysis (RCA)"><Notes rows={body.rootCause} onChange={(rootCause) => set({ rootCause })} /></Section>
        <Section title="6.2.4 Recommendation"><Notes rows={body.recommendations} onChange={(recommendations) => set({ recommendations })} /></Section>

        <Section title="6.3 Product Alerts">
          <div className="mq-nums">
            <Num label="Total Product Alerts" value={body.alertsTotal} onChange={n("alertsTotal")} note={fo("alertsTotal")} />
            <Num label="Open" value={body.alertsOpen} onChange={n("alertsOpen")} note={fo("alertsOpen")} />
            <Num label="Hours Spent Investigating" value={body.hoursInvestigating} onChange={n("hoursInvestigating")} note={fo("hoursInvestigating")} />
            <Num label="Avg time to close (days)" value={body.avgDaysToClose} onChange={n("avgDaysToClose")} note={fo("avgDaysToClose")} />
          </div>
          <label className="mq-wide">Notes<textarea rows={2} placeholder={empty} value={body.alertNotes} onChange={(e) => set({ alertNotes: e.target.value })} /></label>
        </Section>

        <Section title="6.4 Quarantine"><label className="mq-wide">Quarantine<textarea rows={3} placeholder={empty} value={body.quarantine} onChange={(e) => set({ quarantine: e.target.value })} /></label></Section>

        <Section title="6.5 First Article Verifications">
          {fo("firstArticle")}
          <table className="grid-table mq-table"><thead><tr><th>Product Category</th><th>Total Completed</th><th>Passed</th><th>Failed</th><th>Passed w/ Deviation</th><th /></tr></thead>
            <tbody>
              {body.firstArticle.map((r, i) => <tr key={i}>
                {(["category", "totalCompleted", "passed", "failed", "passedWithDeviation"] as const).map((k) => <td key={k}><input value={r[k]} onChange={(e) => set({ firstArticle: body.firstArticle.map((x, j) => j === i ? { ...x, [k]: k === "category" ? e.target.value : Number(e.target.value || 0) } : x) })} /></td>)}
                <td><button className="btn ghost danger-text" onClick={() => set({ firstArticle: body.firstArticle.filter((_, j) => j !== i) })}>Remove</button></td>
              </tr>)}
              {body.firstArticle.length === 0 && <tr><td colSpan={6}>{empty}</td></tr>}
              {body.firstArticle.length > 0 && <tr className="strong"><td>Total</td><td>{detail.calculated.faiTotal.totalCompleted}</td><td>{detail.calculated.faiTotal.passed}</td><td>{detail.calculated.faiTotal.failed}</td><td>{detail.calculated.faiTotal.passedWithDeviation}</td><td /></tr>}
            </tbody></table>
          <button className="btn ghost" onClick={() => set({ firstArticle: [...body.firstArticle, { category: "", totalCompleted: 0, passed: 0, failed: 0, passedWithDeviation: 0 }] })}>+ Add category</button>
        </Section>

        <Section title="6.6 NCRs, CARs, PIRs, & RPNs">
          <p className="hint">Typed in by hand. An uploaded NCR log is stored only; it doesn't fill this section yet.</p>
          <div className="mq-nums">
            <Num label="NCRs" value={body.ncrCount} onChange={n("ncrCount")} />
            <Num label="NCR open" value={body.ncrOpen} onChange={n("ncrOpen")} />
            <Num label="NCR closed" value={body.ncrClosed} onChange={n("ncrClosed")} />
            <Num label="CARs" value={body.carCount} onChange={n("carCount")} />
            <Num label="PIRs" value={body.pirCount} onChange={n("pirCount")} />
            <Num label="RPNs" value={body.rpnCount} onChange={n("rpnCount")} />
          </div>
          <table className="grid-table mq-table"><thead><tr><th>NCR Number</th><th>Part Number</th><th>Description of Defect</th><th>Disposition</th><th>Status</th><th /></tr></thead>
            <tbody>{body.ncrs.map((r, i) => <tr key={i}>
              {(["number", "partNumber", "defect", "disposition", "status"] as const).map((k) => <td key={k}><input value={r[k]} onChange={(e) => set({ ncrs: body.ncrs.map((x, j) => j === i ? { ...x, [k]: e.target.value } : x) })} /></td>)}
              <td><button className="btn ghost danger-text" onClick={() => set({ ncrs: body.ncrs.filter((_, j) => j !== i) })}>Remove</button></td>
            </tr>)}</tbody></table>
          {body.ncrs.length === 0 && <p>{empty}</p>}
          <button className="btn ghost" onClick={() => set({ ncrs: [...body.ncrs, { number: "", partNumber: "", defect: "", disposition: "", status: "" }] })}>+ Add NCR</button>
        </Section>

        <Section title="6.7 - Recalls"><label className="mq-wide">Recalls<textarea rows={2} placeholder={empty} value={body.recalls} onChange={(e) => set({ recalls: e.target.value })} /></label></Section>
        <Section title="6.8 - NAPA Tech Line: Collabtic"><label className="mq-wide">Collabtic<textarea rows={2} placeholder={empty} value={body.collabtic} onChange={(e) => set({ collabtic: e.target.value })} /></label></Section>
        <Section title="6.9 - OR/NAPA Email Issues"><Chart src={`${R}/${detail.id}/images/email-issues?v=${v}`} show={Boolean(body.emailImageKey)} alt="Email issues" /></Section>
        <Section title="6.10 - Field question regarding fuel pumps"><label className="mq-wide">Field question<textarea rows={2} placeholder={empty} value={body.fieldQuestion} onChange={(e) => set({ fieldQuestion: e.target.value })} /></label></Section>
        <Section title="6.11 - Fitment Verification - O'Reilly Auto Parts">
          <label className="mq-wide">Intro<input value={body.fitmentIntro ?? ""} onChange={(e) => set({ fitmentIntro: e.target.value })} /></label>
          <Pairs rows={body.fitment} onChange={(fitment) => set({ fitment })} />
          {!body.fitmentIntro && body.fitment.length === 0 && <p>{empty}</p>}
        </Section>
        <Section title="6.12 - Product Information"><Pairs rows={body.productInfo} onChange={(productInfo) => set({ productInfo })} /></Section>
        <Section title="6.13 – NAPA black label defective fuel pump pallets"><label className="mq-wide">Pallets<textarea rows={2} placeholder={empty} value={body.blackLabelPallets} onChange={(e) => set({ blackLabelPallets: e.target.value })} /></label></Section>
        <div className="form-actions no-print"><button className="btn primary" disabled={busy} onClick={save}>Save</button></div>
      </section>
    </>
  );
}

function HeaderLines({ body }: { body: Body }) {
  const date = body.documentDate ? new Date(`${body.documentDate}T00:00:00`).toLocaleDateString("en-US") : "";
  const id = body.documentId || "TMP-ENG-001";
  const title = body.documentTitle || "Monthly Engineering Development Report";
  return <div><p><b>{id}: {title}</b></p><p>Document ID: {id} | Rev: {body.documentRevision || "C"} | Title: {title} | Date: {date} | Approved By: {body.approvedByName || ""} |</p></div>;
}
function Section({ title, children }: { title: string; children: ReactNode }) {
  return <div className="mq-section"><h2 className="mq-h2">{title}</h2>{children}</div>;
}
function Num({ label, value, onChange, note, money: isMoney }: { label: string; value: number | null; onChange: (v: string) => void; note?: ReactNode; money?: boolean }) {
  return <label>{label}<input inputMode="decimal" value={value ?? ""} onChange={(e) => onChange(e.target.value)} />{note}{isMoney && value != null && <small>{money(value)}</small>}</label>;
}
function Lines({ label, rows, onChange }: { label: string; rows: string[]; onChange: (rows: string[]) => void }) {
  return <div><div className="section-label">{label}</div>
    {rows.map((r, i) => <div key={i} className="mq-row"><input value={r} onChange={(e) => onChange(rows.map((x, j) => j === i ? e.target.value : x))} /><button className="btn ghost danger-text" onClick={() => onChange(rows.filter((_, j) => j !== i))}>Remove</button></div>)}
    <button className="btn ghost" onClick={() => onChange([...rows, ""])}>+ Add</button></div>;
}
function Notes({ rows, onChange }: { rows: Note[]; onChange: (rows: Note[]) => void }) {
  return <div>{rows.map((r, i) => <div key={i} className="mq-row">
    <input placeholder="Label" value={r.label} onChange={(e) => onChange(rows.map((x, j) => j === i ? { ...x, label: e.target.value } : x))} />
    <input placeholder="Text" className="grow" value={r.text} onChange={(e) => onChange(rows.map((x, j) => j === i ? { ...x, text: e.target.value } : x))} />
    <button className="btn ghost danger-text" onClick={() => onChange(rows.filter((_, j) => j !== i))}>Remove</button>
  </div>)}<button className="btn ghost" onClick={() => onChange([...rows, { label: "", text: "" }])}>+ Add</button></div>;
}
function Pairs({ rows, onChange }: { rows: Pair[]; onChange: (rows: Pair[]) => void }) {
  return <div>{rows.map((r, i) => <div key={i} className="mq-pair">
    <label className="mq-wide">Problem<textarea rows={2} value={r.problem} onChange={(e) => onChange(rows.map((x, j) => j === i ? { ...x, problem: e.target.value } : x))} /></label>
    <label className="mq-wide">Response<textarea rows={2} value={r.response} onChange={(e) => onChange(rows.map((x, j) => j === i ? { ...x, response: e.target.value } : x))} /></label>
    <button className="btn ghost danger-text" onClick={() => onChange(rows.filter((_, j) => j !== i))}>Remove</button>
  </div>)}<button className="btn ghost" onClick={() => onChange([...rows, { problem: "", response: "" }])}>+ Add pair</button></div>;
}
function Chart({ src, show, alt }: { src: string; show: boolean; alt: string }) {
  return show ? <img className="mq-img" alt={alt} src={src} /> : <p>{empty}</p>;
}
function TrendTable({ trend }: { trend: Trend[] }) {
  const head = trend.map((t) => t.label);
  return <>
    <Mini headers={["Metric", ...head]} rows={[["Total Claims", ...trend.map((t) => t.totalClaims == null ? empty : String(t.totalClaims))], ["Total Product Alerts", ...trend.map((t) => t.productAlerts == null ? empty : String(t.productAlerts))]]} />
    <Mini headers={["Financial Category", ...head]} rows={[["Total Amount Requested", ...trend.map((t) => money(t.totalAmount))], ["Parts Amount Requested", ...trend.map((t) => money(t.partsAmount))], ["Labor Amount Requested", ...trend.map((t) => money(t.laborAmount))]]} />
    <Mini headers={["Warranty Metric", ...head]} rows={[["Labor-to-Parts Ratio", ...trend.map((t) => t.ratio)], ["Mean Time to Failure", ...trend.map((t) => t.mttf)], ["Median Time to Failure", ...trend.map((t) => t.median)]]} />
  </>;
}
function Mini({ headers, rows }: { headers: string[]; rows: string[][] }) {
  return <table className="grid-table mq-table"><thead><tr>{headers.map((h, i) => <th key={i}>{h}</th>)}</tr></thead><tbody>{rows.map((r) => <tr key={r[0]}>{r.map((c, i) => <td key={i}>{c}</td>)}</tr>)}</tbody></table>;
}
