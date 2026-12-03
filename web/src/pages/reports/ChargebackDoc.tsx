import type { ReactNode } from "react";
import { hrs, money, type CbFileRef, type CbOrder, type Chargeback } from "../../lib/projects";
import { fmtDate } from "../admin/AdminFrame";
import { useCompany } from "../../lib/company";
import { fmtYmd } from "../../lib/dates";

const SCOPE: Record<string, (r: Chargeback) => string> = {
  wo: () => "One work order",
  wos: (r) => `${r.orders.filter((o) => !o.excluded).length} linked work orders`,
  project: (r) => `Project ${r.projectName ?? ""}${r.includeProjectTime ? " (with time on the project itself)" : ""}`,
  period: (r) => `Period ${r.periodLabel ?? ""}${[r.typeName, r.lineName].filter(Boolean).length ? ` · ${[r.typeName, r.lineName].filter(Boolean).join(" · ")}` : ""}${r.projectName ? ` · project ${r.projectName}` : ""}`,
};

function Sec({ title, children }: { title: string; children: ReactNode }) {
  return <section className="cb-sec"><h3>{title}</h3>{children}</section>;
}
function Kv({ rows }: { rows: [string, ReactNode][] }) {
  return <dl className="cb-kv">{rows.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v === null || v === undefined || v === "" ? "—" : v}</dd></div>)}</dl>;
}
function detailRows(o: CbOrder): [string, ReactNode][] {
  const f = o.found; if (!f) return [];
  const rows: [string, ReactNode][] = [["Date discovered", f.dateDiscovered ? fmtYmd(f.dateDiscovered) : null], ["Discovered by", f.discoveredBy], ["PO", f.purchaseOrder], ["Qty affected", f.qtyAffected], ["Warranty claim #", f.warrantyClaim], ["Recall #", f.recallNumber], ["Repair method", f.repairMethod ? <span className="pre">{f.repairMethod}</span> : null]];
  return rows.filter(([, v]) => v !== null && v !== undefined && v !== "").map(([k, v]) => [`${o.number}: ${k}`, v]);
}
function Files({ rows, url, none }: { rows: CbFileRef[]; url: (f: { fileId: string }, inline?: boolean) => string; none: string }) {
  return <table className="cb-table"><thead><tr><th>File</th><th>On</th><th>Added</th><th>By</th></tr></thead>
    <tbody>{rows.length === 0 ? <tr><td colSpan={4}>{none}</td></tr> : rows.map((f) => <tr key={f.fileId}><td><a href={url(f)}>{f.name}</a></td><td className="mono">{f.on}</td><td>{fmtDate(f.at)}</td><td>{f.by ?? ""}</td></tr>)}</tbody></table>;
}
function Text({ v }: { v: string | null }) { return <p className="pre">{v ?? "—"}</p>; }

/** The chargeback as a document: the same sections, in the same order, on screen, on paper (PDF) and in Excel. */
export function ChargebackDoc({ r }: { r: Chargeback }) {
  const company = useCompany();
  const on = new Set(r.sections);
  const included = r.orders.filter((o) => !o.excluded);
  const d = (s: string | null) => (s ? fmtDate(s) : "—");
  const qtys = included.filter((o) => o.quantity !== null).map((o) => o.quantity as number);
  const jobQty = qtys.length ? qtys.reduce((a, b) => a + b, 0) : null;
  const good = r.quantityInspected !== null && r.quantityBad !== null ? r.quantityInspected - r.quantityBad : null;
  const badRate = r.quantityInspected && r.quantityBad !== null ? `${((r.quantityBad * 100) / r.quantityInspected).toFixed(1)}%` : null;
  const techs = Object.values(r.byTech.reduce<Record<string, { userName: string; on: string[]; hours: number }>>((a, t) => {
    const x = (a[t.userName] ??= { userName: t.userName, on: [], hours: 0 }); if (!x.on.includes(t.on)) x.on.push(t.on); x.hours += t.hours; return a;
  }, {}));
  const found = included.filter((o) => o.findings && o.findings.trim());
  const detail = included.filter((o) => o.found);
  const eightD = r.eightD ?? [];
  const fileUrl = (f: { fileId: string }, inline = false) => `/api/chargebacks/${r.id}/files/${f.fileId}${inline ? "?inline=true" : ""}`;
  return (
    <div className="cb-doc">
      <header className="cb-top">
        <div><small>Chargeback {r.seq}</small><h2>{r.title}</h2></div>
        <div className="cb-total"><small>Total</small><b>{money(r.total)}</b><span>{hrs(r.totalHours)} man hours</span></div>
      </header>
      {r.status === "Cancelled" && <div className="cb-void">CANCELLED · {r.cancelledByName} · {r.cancelReason}</div>}

      {on.has("details") && <Sec title="Chargeback details"><Kv rows={[["Report", `Chargeback ${r.seq}`], ["Covers", SCOPE[r.scope](r)], ["Supplier", r.supplier], ...(company.name ? [["Our company", company.name] as [string, ReactNode]] : []), ["Supplier reference", r.supplierReference], ["Created by", r.createdByName], ["Created", d(r.createdAt)]]} /></Sec>}
      {on.has("job") && <Sec title="Job"><Kv rows={[["Work order number", r.workOrderNumber ?? included[0]?.number ?? null], ["Type", included[0]?.typeName ?? null], ["Job quantity", jobQty]]} /></Sec>}
      {on.has("part") && <Sec title="Part details"><Kv rows={[["Part number", r.partNumber], ["Description", r.partDescription]]} /></Sec>}
      {on.has("task") && <Sec title="Task description"><Text v={r.taskDescription} /></Sec>}
      {on.has("result") && <Sec title="Result and quantities"><Kv rows={[["Result", r.result], ["Quantity inspected", r.quantityInspected], ["Quantity bad", r.quantityBad], ["Quantity good", good], ["Bad rate", badRate]]} /></Sec>}
      {on.has("hours") && <Sec title="Total personnel and man hours"><Kv rows={[["Total personnel", r.personnel], ["Total man hours", hrs(r.totalHours)], ["Crew and day-worker hours", hrs(r.crewHours)], ["Registered people hours", hrs(r.peopleHours)], ["Date from", d(r.dateFrom)], ["Date to", d(r.dateTo)]]} /></Sec>}
      {on.has("linked") && <Sec title="Linked work orders">
        <table className="cb-table"><thead><tr><th>Number</th><th>Type</th><th>Description</th><th>Status</th><th className="num">Hours</th></tr></thead>
          <tbody>{r.orders.length === 0 ? <tr><td colSpan={5}>None linked{r.workOrderNumber ? ` (typed number ${r.workOrderNumber})` : ""}.</td></tr> : r.orders.map((o) => (
            <tr key={o.id} className={o.excluded ? "left-out" : ""}><td className="mono">{o.number}</td><td>{o.typeName}</td><td>{o.title}</td><td>{o.status}</td><td className="num mono">{o.excluded ? "left out" : hrs(o.hours)}</td></tr>))}</tbody>
          {r.orders.length > 0 && <tfoot><tr className="grand"><td>Total</td><td colSpan={3}>{included.length} work order{included.length === 1 ? "" : "s"}</td><td className="num mono">{hrs(included.reduce((a, o) => a + o.hours, 0))}</td></tr></tfoot>}</table>
      </Sec>}
      {on.has("parts") && <Sec title="Parts replaced">
        <table className="cb-table"><thead><tr><th>Part number</th><th>Description</th><th className="num">Qty</th><th className="num">Unit cost</th><th className="num">Line cost</th></tr></thead>
          <tbody>{r.parts.length === 0 ? <tr><td colSpan={5}>None.</td></tr> : r.parts.map((p, i) => <tr key={i}><td className="mono">{p.partNumber}</td><td>{p.description ?? ""}</td><td className="num mono">{p.quantity}</td><td className="num mono">{money(p.unitCost)}</td><td className="num mono">{money(p.lineCost ?? null)}</td></tr>)}</tbody>
          {r.parts.length > 0 && <tfoot><tr className="grand"><td>Total</td><td /><td className="num mono">{r.parts.reduce((a, p) => a + p.quantity, 0)}</td><td /><td /></tr></tfoot>}</table>
      </Sec>}
      {on.has("findings") && <Sec title="Findings"><Kv rows={[["Discovery method", r.discoveryMethod], ["Supplier part number", r.supplierPartNumber], ["Lot or date codes", r.lotCodes], ...found.map((o): [string, ReactNode] => [`Found on ${o.number}`, <span className="pre">{o.findings}</span>]), ...detail.flatMap(detailRows)]} /></Sec>}
      {on.has("rootcause") && <Sec title="Supplier root cause"><Text v={r.rootCause} /></Sec>}
      {on.has("corrective") && <Sec title="Corrective action requested"><Text v={r.correctiveAction} /></Sec>}
      {on.has("workers") && <Sec title="Worker time summary">
        <table className="cb-table"><thead><tr><th>Person</th><th className="num">Entries</th><th>First</th><th>Last</th><th className="num">Hours</th></tr></thead>
          <tbody>{r.workers.length === 0 ? <tr><td colSpan={5}>No registered time.</td></tr> : r.workers.map((w) => <tr key={w.userName}><td>{w.userName}</td><td className="num mono">{w.entries}</td><td>{d(w.first)}</td><td>{d(w.last)}</td><td className="num mono">{hrs(w.hours)}</td></tr>)}</tbody>
          {r.workers.length > 0 && <tfoot><tr className="grand"><td>Total</td><td className="num mono">{r.workers.reduce((a, w) => a + w.entries, 0)}</td><td /><td /><td className="num mono">{hrs(r.workers.reduce((a, w) => a + w.hours, 0))}</td></tr></tfoot>}</table>
      </Sec>}
      {on.has("crew") && <Sec title="Crew time sessions">
        <table className="cb-table"><thead><tr><th>On</th><th>Started</th><th>Stopped</th><th className="num">Paused</th><th className="num">Crew</th><th>Lead</th><th className="num">Labor h</th></tr></thead>
          <tbody>{r.sessions.length === 0 ? <tr><td colSpan={7}>No crew sessions.</td></tr> : r.sessions.map((s, i) => <tr key={i}><td className="mono">{s.on}</td><td>{d(s.startedAt)}</td><td>{d(s.endedAt)}</td><td className="num mono">{s.pausedMinutes} min</td><td className="num mono">{s.crewSize}</td><td>{s.lead ?? ""}</td><td className="num mono">{hrs(s.laborHours)}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("bytech") && <Sec title="Man hours by technician">
        <table className="cb-table"><thead><tr><th>Technician</th><th>On</th><th className="num">Hours</th></tr></thead>
          <tbody>{techs.length === 0 ? <tr><td colSpan={3}>No registered time.</td></tr> : techs.map((t) => <tr key={t.userName}><td>{t.userName}</td><td className="mono">{t.on.join(", ")}</td><td className="num mono">{hrs(t.hours)}</td></tr>)}</tbody>
          {techs.length > 0 && <tfoot><tr className="grand"><td>Job total</td><td /><td className="num mono">{hrs(techs.reduce((a, t) => a + t.hours, 0))}</td></tr></tfoot>}</table>
      </Sec>}
      {eightD.length > 0 && <Sec title="8D Report"><Files rows={eightD} url={fileUrl} none="None." /></Sec>}
      {on.has("notes") && <Sec title="Notes"><Text v={r.notes} /></Sec>}
      {on.has("summary") && <Sec title="Chargeback summary">
        <table className="cb-table cb-money"><tbody>
          <tr><td>Hourly rate</td><td className="num mono">{r.hourlyRate === null ? "— (labor stays blank)" : money(r.hourlyRate)}</td></tr>
          <tr><td>Total hours</td><td className="num mono">{hrs(r.totalHours)}</td></tr>
          <tr><td>Labor cost</td><td className="num mono">{money(r.laborCost)}</td></tr>
          <tr><td>Parts cost</td><td className="num mono">{money(r.partsCost)}</td></tr>
          {r.costs.map((c, i) => <tr key={i} className="sub"><td>{c.description}</td><td className="num mono">{money(c.amount)}</td></tr>)}
          <tr><td>Other cost</td><td className="num mono">{money(r.otherCost)}</td></tr>
          <tr className="grand"><td>Total</td><td className="num mono">{money(r.total)}</td></tr>
        </tbody></table>
      </Sec>}
      {on.has("signoff") && <Sec title="Sign-off and signatures"><div className="cb-sign">{["Prepared by", "Approved by", "Supplier acknowledgement"].map((x) => <div key={x}><span>{x}</span><i /><small>Signature · Date</small></div>)}</div></Sec>}
      {on.has("timelog") && <Sec title="Detailed time log">
        <table className="cb-table"><thead><tr><th>When</th><th>Technician</th><th>On</th><th>Event</th></tr></thead>
          <tbody>{(r.timeEvents ?? []).length === 0 ? <tr><td colSpan={4}>No registered time.</td></tr> : r.timeEvents.map((t, i) => <tr key={i}><td>{fmtDate(t.at)}</td><td>{t.who}</td><td className="mono">{t.on}</td><td>{t.event}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("tests") && <Sec title="Test results">
        <Kv rows={[["Tested", r.tests.tested], ["Pass", r.tests.passed], ["Fail", r.tests.failed]]} />
        <table className="cb-table"><thead><tr><th>On</th><th>Batch / test date</th><th className="num">Tested</th><th className="num">Pass</th><th className="num">Fail</th><th>Key values</th><th>Source file</th></tr></thead>
          <tbody>{r.tests.files.length === 0 ? <tr><td colSpan={7}>No tester files.</td></tr> : r.tests.files.map((t) => (
            <tr key={t.fileId}><td className="mono">{t.on}</td><td>{[t.batch, t.testDate && fmtYmd(t.testDate)].filter(Boolean).join(" / ")}</td><td className="num mono">{t.tested ?? ""}</td><td className="num mono">{t.passed ?? ""}</td><td className="num mono">{t.failed ?? ""}</td>
              <td>{t.keyValues.map((k) => `${k.column}: min ${k.min}, avg ${k.average}, max ${k.max} (${k.count})`).join("; ")}</td><td><a href={fileUrl(t)}>{t.name}</a></td></tr>))}</tbody></table>
      </Sec>}
      {on.has("attachments") && <Sec title="Attachments"><Files rows={r.attachments} url={fileUrl} none="No attachments." /></Sec>}
      {on.has("photos") && <Sec title="Photos and evidence">
        {r.photos.length === 0 ? <p>No photos.</p> : <div className="cb-photos">{r.photos.map((f) => <figure key={f.fileId}><img src={fileUrl(f, true)} alt={f.name} loading="eager" /><figcaption>{f.on} · {f.name}</figcaption></figure>)}</div>}
      </Sec>}
      {on.has("p_hours") && <Sec title="Total hours"><Kv rows={[["Total hours", hrs(r.totalHours)], ["Registered people", hrs(r.peopleHours)], ["Crew and day-worker", hrs(r.crewHours)]]} /></Sec>}
      {on.has("p_type") && <Sec title="Hours by work order type"><Group rows={r.summaries.byType} /></Sec>}
      {on.has("p_line") && <Sec title="Hours by product line"><Group rows={r.summaries.byLine} /></Sec>}
      {on.has("p_person") && <Sec title="Hours by person"><table className="cb-table"><tbody>{r.workers.map((w) => <tr key={w.userName}><td>{w.userName}</td><td className="num mono">{hrs(w.hours)}</td></tr>)}</tbody></table></Sec>}
      {on.has("p_counts") && <Sec title="Work order counts"><table className="cb-table"><tbody>{r.summaries.byStatus.map((s) => <tr key={s.name}><td>{s.name}</td><td className="num mono">{s.orders}</td></tr>)}<tr className="grand"><td>All</td><td className="num mono">{included.length}</td></tr></tbody></table></Sec>}
      {on.has("p_detail") && <Sec title="Detail of every work order">
        <table className="cb-table"><thead><tr><th>Number</th><th>Type</th><th>Line</th><th>Part</th><th className="num">Qty</th><th className="num">People</th><th className="num">Reg. h</th><th className="num">Crew h</th><th className="num">Total h</th><th>Closed by</th></tr></thead>
          <tbody>{included.map((o) => <tr key={o.id}><td className="mono">{o.number}</td><td>{o.typeName}</td><td>{o.lineName ?? ""}</td><td className="mono">{o.partNumber ?? ""}</td><td className="num mono">{o.quantity ?? ""}</td><td className="num mono">{o.people}</td><td className="num mono">{hrs(o.peopleHours)}</td><td className="num mono">{hrs(o.crewHours)}</td><td className="num mono">{hrs(o.hours)}</td><td>{o.closedByName ?? ""}</td></tr>)}</tbody></table>
      </Sec>}
      <footer className="cb-foot">Totals worked out {r.totalledAt ? fmtDate(r.totalledAt) : "—"} from the linked work orders.</footer>
    </div>
  );
}

function Group({ rows }: { rows: { name: string; orders: number; hours: number }[] }) {
  return <table className="cb-table"><thead><tr><th>Name</th><th className="num">Orders</th><th className="num">Hours</th></tr></thead><tbody>{rows.map((x) => <tr key={x.name}><td>{x.name}</td><td className="num mono">{x.orders}</td><td className="num mono">{hrs(x.hours)}</td></tr>)}</tbody></table>;
}
