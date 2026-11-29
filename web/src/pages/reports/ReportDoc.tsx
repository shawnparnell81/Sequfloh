import type { ReactNode } from "react";
import { dayText, fmtKv, hours, sumGroups, type GroupRow, type OrderRow, type Report } from "../../lib/reports";
import { fmtDate } from "../admin/AdminFrame";

function Sec({ title, children }: { title: string; children: ReactNode }) {
  return <section className="cb-sec"><h3>{title}</h3>{children}</section>;
}
const d = (s: string | null) => (s ? fmtDate(s) : "—");
const none = (cols: number, text: string) => <tr><td colSpan={cols} className="muted">{text}</td></tr>;

function Groups({ rows, label }: { rows: GroupRow[]; label: string }) {
  const t = sumGroups(rows);
  return (
    <table className="cb-table">
      <thead><tr><th>{label}</th><th className="num">Orders</th><th className="num">Opened</th><th className="num">Closed</th><th className="num">Cancelled</th><th className="num">People h</th><th className="num">Crew h</th><th className="num">Total h</th></tr></thead>
      <tbody>{rows.length === 0 ? none(8, "No work orders in the period.") : rows.map((r) => (
        <tr key={r.label}><td>{r.label}</td><td className="num">{r.orders}</td><td className="num">{r.opened}</td><td className="num">{r.closed}</td><td className="num">{r.cancelled}</td><td className="num">{hours(r.people)}</td><td className="num">{hours(r.crew)}</td><td className="num strong">{hours(r.total)}</td></tr>))}</tbody>
      {rows.length > 1 && <tfoot><tr className="grand"><td>Total</td><td className="num">{t.orders}</td><td className="num">{t.opened}</td><td className="num">{t.closed}</td><td className="num">{t.cancelled}</td><td className="num">{hours(t.people)}</td><td className="num">{hours(t.crew)}</td><td className="num">{hours(t.total)}</td></tr></tfoot>}
    </table>
  );
}

function Orders({ rows, empty }: { rows: OrderRow[]; empty: string }) {
  return (
    <table className="cb-table">
      <thead><tr><th>Number</th><th>Type</th><th>Description</th><th>Line</th><th>Project</th><th>Status now</th><th>Created</th><th>Closed</th><th className="num">Hours</th></tr></thead>
      <tbody>{rows.length === 0 ? none(9, empty) : rows.map((o) => (
        <tr key={o.id}>
          <td className="mono strong">{o.number}</td><td>{o.type}</td><td>{o.title}{o.part && <small className="muted"> · {o.part}</small>}</td><td>{o.line ?? "—"}</td><td>{o.project ?? "—"}</td>
          <td>{o.status}{o.cancelledIn && <small> (cancelled in period)</small>}</td>
          <td>{d(o.createdAt)}{o.openedIn && <small className="tag-in">in period</small>}</td>
          <td>{o.closedAt ? <>{d(o.closedAt)}{o.closedBy && <small> · {o.closedBy}</small>}{o.closedIn && <small className="tag-in">in period</small>}</> : "—"}</td>
          <td className="num mono">{hours(o.total)}{o.crew > 0 && <small className="muted"> ({hours(o.crew)} crew)</small>}</td>
        </tr>))}</tbody>
    </table>
  );
}

/** A monthly, time or work order report as a document: the same ticked sections on screen, on paper (PDF) and in Excel. */
export function ReportDoc({ r }: { r: Report }) {
  const on = new Set(r.sections);
  const x = r.data;
  return (
    <div className="cb-doc rep-doc">
      <header className="cb-top">
        <div><small>{r.kindLabel} {r.seq}</small><h2>{r.title}</h2><span className="rep-period">{r.periodLabel}{r.filterText && ` · ${r.filterText}`}</span></div>
        <div className="cb-total"><small>Figures as of</small><b className="asof">{fmtDate(x.asOf)}</b><span>from TORQ'D's own records</span></div>
      </header>
      {r.status === "Cancelled" && <div className="cb-void">CANCELLED · {r.cancelledByName} · {r.cancelReason}</div>}
      {x.running > 0 && <p className="hint">{x.running} clock{x.running > 1 ? "s were" : " was"} still running. Running time counts once it stops.</p>}

      {on.has("summary") && <Sec title={r.kind === "monthly" ? "Month at a glance" : "Totals"}>
        <div className="rep-kpis">{x.summary.map((k) => <div key={k.label}><small>{k.label}</small><b>{fmtKv(k, fmtDate)}</b></div>)}</div>
      </Sec>}
      {on.has("bystatus") && <Sec title="By status now">
        <table className="cb-table narrow"><thead><tr><th>Status</th><th className="num">Orders</th></tr></thead>
          <tbody>{x.byStatus.length === 0 ? none(2, "No work orders in the period.") : x.byStatus.map((s) => <tr key={s.label}><td>{s.label}</td><td className="num">{s.count}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("bytype") && <Sec title="By work order type"><Groups rows={x.byType} label="Type" />{r.kind === "monthly" && <p className="hint">Hours here are time on work orders. Time on a project itself or on general work isn't on an order, so it's only in the month's totals.</p>}</Sec>}
      {on.has("byline") && <Sec title="By product line"><Groups rows={x.byLine} label="Product line" /></Sec>}
      {on.has("projects") && <Sec title="Projects">
        <table className="cb-table"><thead><tr><th>Project</th><th>Status now</th><th className="num">Orders worked</th><th className="num">People h</th><th className="num">Crew h</th><th className="num">Total h</th><th>This month</th></tr></thead>
          <tbody>{x.projects.length === 0 ? none(7, "No project activity.") : x.projects.map((p) => <tr key={p.id}><td className="strong">{p.name}</td><td>{p.status}</td><td className="num">{p.orders}</td><td className="num">{hours(p.people)}</td><td className="num">{hours(p.crew)}</td><td className="num strong">{hours(p.total)}</td><td>{[p.openedIn && "Opened", p.closedIn && "Closed"].filter(Boolean).join(", ") || "—"}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("people") && <Sec title="Hours by person">
        <table className="cb-table"><thead><tr><th>Person</th><th className="num">Entries</th><th>First</th><th>Last</th><th className="num">Hours</th></tr></thead>
          <tbody>{x.people.length === 0 ? none(5, "No registered time.") : x.people.map((p) => <tr key={p.person}><td>{p.person}</td><td className="num">{p.entries}</td><td>{d(p.first)}</td><td>{d(p.last)}</td><td className="num strong">{hours(p.hours)}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("days") && <Sec title="Hours by day">
        <table className="cb-table"><thead><tr><th>Day</th><th className="num">Entries</th><th className="num">People h</th><th className="num">Crew h</th><th className="num">Total h</th></tr></thead>
          <tbody>{x.days.length === 0 ? none(5, "No time in the period.") : x.days.map((r) => <tr key={r.label}><td>{r.sub?.slice(0, 3)} {dayText(r.label)}</td><td className="num">{r.entries}</td><td className="num">{hours(r.people)}</td><td className="num">{hours(r.crew)}</td><td className="num strong">{hours(r.total)}</td></tr>)}</tbody></table>
        <p className="hint">Days are counted in {r.timeZone}. Time that runs past midnight is split between the two days; crew sessions count on the day they start.</p>
      </Sec>}
      {on.has("orders") && r.kind === "time" && <Sec title="Hours by work order or project">
        <table className="cb-table"><thead><tr><th>On</th><th>Type</th><th className="num">Entries</th><th className="num">People h</th><th className="num">Crew h</th><th className="num">Total h</th></tr></thead>
          <tbody>{x.orderHours.length === 0 ? none(6, "No time in the period.") : x.orderHours.map((o) => <tr key={o.label}><td>{o.label}</td><td>{o.sub ?? "—"}</td><td className="num">{o.entries}</td><td className="num">{hours(o.people)}</td><td className="num">{hours(o.crew)}</td><td className="num strong">{hours(o.total)}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("orders") && r.kind === "wo" && <Sec title={`Work orders (${x.orders.length})`}><Orders rows={x.orders} empty="No work orders were opened, closed, cancelled or worked in the period." /></Sec>}
      {on.has("toporders") && <Sec title="Most hours by work order"><Orders rows={x.topOrders} empty="No time on work orders this month." /></Sec>}
      {on.has("crew") && <Sec title="Crew and day-worker sessions">
        <table className="cb-table"><thead><tr><th>On</th><th>Started</th><th>Stopped</th><th className="num">Paused</th><th className="num">Crew</th><th>Lead</th><th className="num">Labor h</th></tr></thead>
          <tbody>{x.crew.length === 0 ? none(7, r.filterUserId ? "Crew sessions aren't tied to one person, so a person filter leaves them out." : "No crew sessions in the period.") : x.crew.map((c, i) => <tr key={i}><td>{c.on}</td><td>{d(c.start)}</td><td>{d(c.end)}</td><td className="num">{c.paused} min</td><td className="num">{c.crewSize}</td><td>{c.lead ?? "—"}</td><td className="num strong">{hours(c.hours)}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("entries") && <Sec title="Every time entry">
        <table className="cb-table"><thead><tr><th>Person</th><th>On</th><th>Start</th><th>End</th><th className="num">Hours</th></tr></thead>
          <tbody>{x.entries.length === 0 ? none(5, "No time in the period.") : x.entries.map((e, i) => <tr key={i}><td>{e.person}{e.source === "manual" && <small> (added)</small>}</td><td>{e.on}</td><td>{d(e.start)}</td><td>{d(e.end)}</td><td className="num mono">{hours(e.hours)}</td></tr>)}</tbody></table>
        <p className="hint">Times are cut to the period.</p>
      </Sec>}
      {on.has("chargebacks") && <Sec title="Chargebacks made">
        <table className="cb-table"><thead><tr><th>Report</th><th>Title</th><th>Supplier</th><th className="num">Hours</th><th className="num">Total</th></tr></thead>
          <tbody>{x.chargebacks.length === 0 ? none(5, "No chargebacks this month.") : x.chargebacks.map((c) => <tr key={c.id}><td className="mono">Chargeback {c.seq}</td><td>{c.title}</td><td>{c.supplier ?? "—"}</td><td className="num">{hours(c.totalHours)}</td><td className="num strong">{c.total === null ? "—" : c.total.toLocaleString("en-US", { style: "currency", currency: "USD" })}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("forms") && <Sec title="Forms submitted and signed off">
        <table className="cb-table"><thead><tr><th>Form</th><th>Reference</th><th>Status now</th><th>Submitted</th><th>Signed off</th></tr></thead>
          <tbody>{x.forms.length === 0 ? none(5, "No forms submitted or signed off this month.") : x.forms.map((f) => <tr key={f.id}><td>{f.form}</td><td>{f.reference ?? "—"}</td><td>{f.status}</td><td>{d(f.submittedAt)}</td><td>{d(f.signedOffAt)}</td></tr>)}</tbody></table>
      </Sec>}
      {on.has("notes") && <Sec title="Notes"><p className="pre">{r.notes ?? "—"}</p></Sec>}
      <footer className="cb-foot"><span>{r.kindLabel} {r.seq} · made by {r.createdByName ?? "—"} {fmtDate(r.createdAt)}</span><span>Figures worked out {fmtDate(x.asOf)}</span></footer>
    </div>
  );
}
