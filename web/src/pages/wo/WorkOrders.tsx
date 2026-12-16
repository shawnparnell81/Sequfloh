import { useEffect, useMemo, useState, cloneElement, type ReactElement } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { hours, isOverdue, todayYmd, totalSeconds, type WoCard, type WoType } from "../../lib/wo";
import { Face } from "../../components/Face";
import { DueTag } from "../../components/DueTag";
import { Hero } from "../../components/Hero";
import { NewInspectionButton } from "../../lib/floor";
import { fmtDate } from "../admin/AdminFrame";
import { bulkSummary, runBulk } from "../../lib/bulk";
import { toast } from "../../lib/toast";
import { SkeletonRows } from "../../components/Skeleton";
import { celebrate } from "../../lib/celebrate";
import { EmptyState } from "../../components/EmptyState";
import { Modal } from "../../components/Modal";
import { Menu } from "../../components/Menu";
import { ColumnMenu } from "../../components/ColumnMenu";
import { useColumns, type Column } from "../../lib/columns";
import { patchAccountPrefs, useAccountPrefs, type SavedView } from "../../lib/userPrefs";

const STATUSES = [["open", "Open"], ["overdue", "Overdue"], ["New", "New"], ["In work", "In work"], ["On hold", "On hold"], ["FAI review", "FAI review"], ["FAI not accepted", "FAI not accepted"], ["Closed", "Closed"], ["Cancelled", "Cancelled"], ["", "All"]] as const;

const MAX_TRAVELERS = 150;

/** Columns a person can turn off or move. Number stays on so a row can always be told apart. */
const COLUMNS: Column[] = [
  { key: "number", label: "Number", fixed: true }, { key: "type", label: "Type" }, { key: "status", label: "Status" }, { key: "description", label: "Description" },
  { key: "part", label: "Part" }, { key: "site", label: "Site" }, { key: "priority", label: "Priority" }, { key: "due", label: "Due" },
  { key: "crew", label: "Crew" }, { key: "time", label: "Time" }, { key: "created", label: "Created" }, { key: "closedBy", label: "Closed by" },
];

export function WorkOrders() {
  const { can, state } = useAuth();
  const myId = state.status === "signedIn" ? state.me.id : null;
  const navigate = useNavigate();
  const [all, setRows] = useState<WoCard[] | null>(null);
  const [mine, setMine] = useState(false);
  const [faiOnly, setFaiOnly] = useState(false);
  // "Mine" and "FAI" narrow what the other filters returned.
  const rows = useMemo(() => all?.filter((r) => (!mine || r.crew.some((c) => c.userId === myId)) && (!faiOnly || r.kind === "fai")) ?? null, [all, mine, faiOnly, myId]);
  const [types, setTypes] = useState<WoType[]>([]);
  // every type's orders under the same status and search, for the counts on the type buttons
  const [everyType, setEveryType] = useState<WoCard[]>([]);
  const [status, setStatus] = useState("open");
  const [typeId, setTypeId] = useState("");
  const [q, setQ] = useState("");
  const [sort, setSort] = useState<"newest" | "due">("newest");
  const [error, setError] = useState("");
  const [picked, setPicked] = useState<Set<string>>(new Set());
  const [people, setPeople] = useState<{ id: string; displayName: string }[]>([]);
  const [bulkBusy, setBulkBusy] = useState(false);
  const [bulkMsg, setBulkMsg] = useState("");
  const [reload, setReload] = useState(0);
  // The reason or confirmation asked for before a bulk hold, cancel or close.
  const [dlg, setDlg] = useState<{ verb: "hold" | "cancel" | "close"; text: string } | null>(null);

  useEffect(() => { api<WoType[]>("/api/wo-types").then(setTypes).catch(() => undefined); }, []);
  const canEdit = can("wo.edit");
  useEffect(() => { if (canEdit) api<{ id: string; displayName: string }[]>("/api/wo/people").then(setPeople).catch(() => undefined); }, [canEdit]);
  useEffect(() => { setPicked((prev) => new Set([...prev].filter((id) => rows?.some((r) => r.id === id)))); }, [rows]);
  useEffect(() => {
    const t = setTimeout(() => {
      const p = new URLSearchParams({ status, today: todayYmd(), sort, ...(typeId && { typeId }), ...(q.trim() && { q: q.trim() }) });
      api<WoCard[]>(`/api/wo?${p}`).then((list) => { setRows(list); if (!typeId) setEveryType(list); }).catch((e) => setError(e.message));
      if (typeId) { p.delete("typeId"); api<WoCard[]>(`/api/wo?${p}`).then(setEveryType).catch(() => undefined); }
    }, 180);
    return () => clearTimeout(t);
  }, [status, typeId, q, sort, reload]);
  const today = todayYmd();
  const has = {
    site: !!rows?.some((r) => r.siteName),
    priority: !!rows?.some((r) => (r.priority ?? "Normal") !== "Normal"),
    closedBy: !!rows?.some((r) => r.closedByName),
  };
  const prefs = useAccountPrefs();
  const views = prefs.views ?? [];
  const { shown, save: saveColumns } = useColumns("wo", COLUMNS);
  const [viewName, setViewName] = useState<string | null>(null);
  const current: Omit<SavedView, "name"> = { status, typeId, q: q.trim(), sort, mine, fai: faiOnly };
  const sameView = (v: SavedView) => v.status === current.status && v.typeId === current.typeId && v.q === current.q && v.sort === current.sort && v.mine === current.mine && v.fai === current.fai;
  const showView = (v: SavedView) => { setStatus(v.status); setTypeId(v.typeId); setQ(v.q); setSort(v.sort); setMine(v.mine); setFaiOnly(v.fai); };
  const storeView = () => {
    const name = viewName?.trim();
    if (!name) return;
    void patchAccountPrefs({ views: [...views.filter((v) => v.name !== name), { name, ...current }] });
    setViewName(null);
  };
  // A column the current orders have nothing for is left out, whatever was chosen.
  const columns = shown.filter((k) => (k !== "site" || has.site) && (k !== "priority" || has.priority) && (k !== "closedBy" || has.closedBy));
  const cell = (key: string, o: WoCard) => {
    const td = body(key, o);
    return cloneElement(td, { className: `col-${key}${td.props.className ? ` ${td.props.className}` : ""}` });
  };
  const body = (key: string, o: WoCard): ReactElement<{ className?: string }> => {
    switch (key) {
      case "number": return <td key={key} className="strong mono">{o.number}</td>;
      case "type": return <td key={key}><span className={`typetag c-${o.typeColor}`}>{o.typeName}</span></td>;
      case "status": return <td key={key}><span className={`wstat s-${o.status.replace(/ /g, "-").toLowerCase()}`}>{o.status}</span>{(o.signOffRequired || o.signedOff) && <span className={`so${o.signedOff ? " ok" : ""}`}>{o.signedOff ? "Signed" : "Sign-off"}</span>}</td>;
      case "description": return <td key={key} className="wo-desc">{o.title}{!!o.faiGaps?.length && <small className="fai-gap" title={o.faiGaps.join(". ")}>⚠ {o.faiGaps.join(" · ")}</small>}</td>;
      case "part": return <td key={key}><b className="mono part-no">{o.partNumber ?? "—"}</b>{o.lineName && <small className="cell-sub">{o.lineName}</small>}</td>;
      case "site": return <td key={key}>{o.siteName ?? ""}</td>;
      case "priority": return <td key={key}><span className={`prio p-${(o.priority ?? "Normal").toLowerCase()}`}>{o.priority}</span></td>;
      case "due": return <td key={key}>{o.dueDate ? <DueTag item={o} today={today} /> : "—"}</td>;
      case "crew": return <td key={key}><span className="avatars">{o.crew.slice(0, 4).map((c) => <i key={c.userId} title={c.userName}><Face id={c.userId} name={c.userName} /></i>)}</span></td>;
      case "time": return <td key={key} className="num mono">{hours(totalSeconds(o, Date.now()))}</td>;
      case "created": return <td key={key}>{fmtDate(o.createdAt)}</td>;
      default: return <td key={key}>{o.closedByName ?? "—"}</td>;
    }
  };
  const exportUrl = (format: string) => `/api/wo/export?${new URLSearchParams({ format, status, today, sort, ...(typeId && { typeId }), ...(q.trim() && { q: q.trim() }) })}`;

  const counts = new Map<string, number>();
  for (const r of everyType) if (!mine || r.crew.some((c) => c.userId === myId)) counts.set(r.typeId, (counts.get(r.typeId) ?? 0) + 1);
  // a type that is turned off stays listed only while it still has orders here
  const typeButtons = types.filter((t) => t.isActive || counts.has(t.id) || t.id === typeId);

  const chosen = rows?.filter((r) => picked.has(r.id)) ?? [];
  const toggle = (id: string) => setPicked((prev) => { const n = new Set(prev); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  const allOn = !!rows?.length && chosen.length === rows.length;
  const bulk = async (verb: string, list: WoCard[], act: (o: WoCard) => Promise<unknown>, undo?: (o: WoCard) => Promise<unknown>) => {
    setBulkBusy(true); setBulkMsg("");
    const ok: WoCard[] = [];
    const r = await runBulk(list, (o) => o.number, async (o) => { await act(o); ok.push(o); });
    const summary = bulkSummary(verb, list.length, r);
    if (r.failed.length) setBulkMsg(summary);
    if (ok.length) toast(r.failed.length ? `${verb} ${ok.length} of ${list.length}.` : summary, {
      // Held orders are left out: reopening would drop their hold.
      undo: !undo || !ok.some((o) => o.status !== "On hold") ? undefined : (async () => {
        const undoable = ok.filter((o) => o.status !== "On hold");
        const back = await runBulk(undoable, (o) => o.number, undo);
        setReload((n) => n + 1);
        if (back.failed.length) throw new Error(bulkSummary("Undid", undoable.length, back));
      }),
    });
    setBulkBusy(false); setReload((n) => n + 1);
    return ok.length;
  };
  const reopen = can("wo.close") ? (o: WoCard) => api(`/api/wo/${o.id}/reopen`, { method: "POST" }) : undefined;
  const closable = chosen.filter((o) => o.kind !== "fai");

  return (
    <>
      <Hero compact title="Work Orders" kicker="Every type · every status" actions={<><NewInspectionButton />{can("wo.create") && <button className="btn primary" onClick={() => navigate("/work-orders/new")}>+ New work order</button>}</>} />
      <section className="content">
        {error && <div className="error">{error}</div>}
        <div className="pm-tools wo-tools no-print">
          <input className="pm-search" type="search" placeholder="Search number, description, part or customer" value={q} onChange={(e) => setQ(e.target.value)} />
          <select value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Status">{STATUSES.map(([k, l]) => <option key={l} value={k}>{l === "All" ? "All statuses" : l}</option>)}</select>
          <div className="chips-filter">
            <button className={mine ? "on" : ""} aria-pressed={mine} onClick={() => setMine(!mine)}>Mine</button>
            <button className={faiOnly ? "on" : ""} aria-pressed={faiOnly} onClick={() => setFaiOnly(!faiOnly)}>FAI</button>
          </div>
          <select value={sort} onChange={(e) => setSort(e.target.value as "newest" | "due")} aria-label="Sort"><option value="newest">Newest first</option><option value="due">Due date</option></select>
          <span className="count">{rows?.length ?? 0} {rows?.length === 1 ? "order" : "orders"}</span>
          <span className="spacer" />
          <ColumnMenu all={COLUMNS} shown={shown} save={saveColumns} />
          <Menu label="Export" className="btn ghost">
            <a href={exportUrl("csv")}>CSV file</a>
            <a href={exportUrl("xlsx")}>Excel file</a>
            <button type="button" onClick={() => window.print()}>Print</button>
          </Menu>
        </div>
        <div className="views no-print" role="group" aria-label="Saved views">
          {views.map((v) => (
            <span key={v.name} className={`view-chip${sameView(v) ? " on" : ""}`}>
              <button type="button" aria-pressed={sameView(v)} onClick={() => showView(v)}>★ {v.name}</button>
              <button type="button" className="x" aria-label={`Delete the view ${v.name}`} onClick={() => void patchAccountPrefs({ views: views.filter((x) => x.name !== v.name) })}>×</button>
            </span>
          ))}
          {!views.some(sameView) && <button type="button" className="view-save" onClick={() => setViewName("")}>+ Save this view</button>}
        </div>
        {viewName !== null && (
          <Modal title="Save this view" onClose={() => setViewName(null)}
            actions={<button type="button" className="rb primary" disabled={!viewName.trim()} onClick={storeView}>Save view</button>}>
            <p className="muted">Keeps the search, status, type, Mine, FAI and sort you have now. Saved on your account.</p>
            <label>Name<input value={viewName} maxLength={40} autoFocus placeholder="My open FAIs" onChange={(e) => setViewName(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") storeView(); }} /></label>
          </Modal>
        )}
        <div className="type-chips type-counts no-print" role="group" aria-label="Type">
          <button className={typeId === "" ? "on" : ""} aria-pressed={typeId === ""} onClick={() => setTypeId("")}>Every type</button>
          {typeButtons.map((t) => {
            const n = counts.get(t.id) ?? 0;
            return <button key={t.id} className={`c-${t.color}${typeId === t.id ? " on" : ""}${n ? "" : " none"}`} aria-pressed={typeId === t.id} title={n ? `${n} ${n === 1 ? "order" : "orders"} in this view` : "No orders in this view"} onClick={() => setTypeId(typeId === t.id ? "" : t.id)}>{t.name}{t.isActive ? "" : " (off)"}{n > 0 && <b>{n}</b>}</button>;
          })}
        </div>
        {bulkMsg && <div className="note-box no-print">{bulkMsg}</div>}
        {chosen.length > 0 && (
          <div className="bulk-bar no-print">
            <b>{chosen.length} selected</b>
            {can("wo.edit") && people.length > 0 && (
              <select aria-label="Assign to" value="" disabled={bulkBusy} onChange={(e) => { const u = people.find((p) => p.id === e.target.value); if (u) bulk(`Assigned ${u.displayName} to`, chosen, (o) => api(`/api/wo/${o.id}/crew`, { method: "POST", body: { userId: u.id } })); }}>
                <option value="">Assign to…</option>{people.map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}
              </select>
            )}
            {(can("wo.work") || can("wo.edit")) && <button className="btn ghost" disabled={bulkBusy} onClick={() => setDlg({ verb: "hold", text: "" })}>Put on hold</button>}
            {can("wo.close") && <button className="btn ghost" disabled={bulkBusy || closable.length === 0} title={closable.length < chosen.length ? "FAI orders close one at a time with their result" : undefined}
              onClick={() => setDlg({ verb: "close", text: "" })}>Close</button>}
            {can("wo.cancel") && <button className="btn ghost danger-text" disabled={bulkBusy} onClick={() => setDlg({ verb: "cancel", text: "" })}>Cancel</button>}
            <button className="btn ghost" disabled={bulkBusy || chosen.length > MAX_TRAVELERS} title={chosen.length > MAX_TRAVELERS ? `Print up to ${MAX_TRAVELERS} travelers at a time` : undefined} onClick={() => window.open(`/view/wo/travelers?ids=${chosen.map((o) => o.id).join(",")}`, "travelers")}>Print travelers</button>
            <button className="btn ghost" disabled={bulkBusy} onClick={() => setPicked(new Set())}>Clear</button>
            {bulkBusy && <span className="muted">Working…</span>}
          </div>
        )}
        {dlg && (() => {
          const n = dlg.verb === "close" ? closable.length : chosen.length;
          const what = `${n} ${n === 1 ? "order" : "orders"}`;
          const needsReason = dlg.verb !== "close";
          const run = () => {
            const reason = dlg.text.trim();
            setDlg(null);
            if (dlg.verb === "hold") bulk("Put on hold", chosen, (o) => api(`/api/wo/${o.id}/hold`, { method: "POST", body: { reason } }), (o) => api(`/api/wo/${o.id}/resume`, { method: "POST" }));
            else if (dlg.verb === "cancel") bulk("Cancelled", chosen, (o) => api(`/api/wo/${o.id}/cancel`, { method: "POST", body: { reason } }), reopen);
            else bulk("Closed", closable, (o) => api(`/api/wo/${o.id}/close`, { method: "POST", body: { reason: null } }), reopen).then((k) => { if (k) celebrate(`Closed ${k}`); });
          };
          return (
            <Modal title={`${dlg.verb === "hold" ? "Put on hold" : dlg.verb === "cancel" ? "Cancel" : "Close"} ${what}`} onClose={() => setDlg(null)}
              actions={<button type="button" className={`rb ${dlg.verb === "cancel" ? "danger solid" : dlg.verb === "close" ? "approve" : "primary"}`} disabled={needsReason && !dlg.text.trim()} onClick={run}>{dlg.verb === "hold" ? "Put on hold" : dlg.verb === "cancel" ? "Cancel orders" : "Close orders"}</button>}>
              {dlg.verb === "close" && closable.length < chosen.length && <p className="muted">FAI orders are skipped. Close those one at a time with their result.</p>}
              {needsReason && <label>Reason (required)<textarea rows={3} value={dlg.text} onChange={(e) => setDlg({ ...dlg, text: e.target.value })} autoFocus /></label>}
            </Modal>
          );
        })()}
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="search" title="No work orders match" hint={q || typeId || mine || faiOnly || status !== "open" ? "Try a different search, type or status." : "Nothing open right now. Nice work."} action={q || typeId || mine || faiOnly || status !== "open" ? <button className="btn ghost" onClick={() => { setQ(""); setTypeId(""); setStatus("open"); setMine(false); setFaiOnly(false); }}>Clear filters</button> : can("wo.create") ? <button className="btn primary" onClick={() => navigate("/work-orders/new")}>+ New work order</button> : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table wo-table wo-table">
            <thead><tr><th className="pick no-print"><input type="checkbox" aria-label="Select all" checked={allOn} onChange={() => setPicked(allOn ? new Set() : new Set(rows.map((r) => r.id)))} /></th>{columns.map((k) => <th key={k} data-col={k} className={k === "time" ? "num" : undefined}>{COLUMNS.find((c) => c.key === k)!.label}</th>)}</tr></thead>
            <tbody>{rows.map((o) => (
              <tr key={o.id} className={[picked.has(o.id) && "row-picked", isOverdue(o, today) && "row-late"].filter(Boolean).join(" ") || undefined} onClick={() => navigate(`/work-orders/${o.id}`)}>
                <td className="pick no-print" onClick={(e) => e.stopPropagation()}><input type="checkbox" aria-label={`Select ${o.number}`} checked={picked.has(o.id)} onChange={() => toggle(o.id)} /></td>
                {columns.map((k) => cell(k, o))}
              </tr>))}</tbody>
          </table>
        )}
      </section>
    </>
  );
}
