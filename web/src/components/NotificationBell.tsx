import { useCallback, useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../lib/api";
import { NOTICE_LABEL, readSeen, unseenCount, writeSeen, type Notice } from "../lib/notices";
import { todayYmd } from "../lib/wo";
import { fmtDate } from "../pages/admin/AdminFrame";

/** The bell next to the account button. Checks every minute and on focus; what you've opened or cleared stays read on this browser. */
export function NotificationBell({ userId }: { userId: string }) {
  const navigate = useNavigate();
  const [items, setItems] = useState<Notice[]>([]);
  const [seen, setSeen] = useState<Set<string>>(() => readSeen(userId));
  const [open, setOpen] = useState(false);

  const load = useCallback(() => {
    api<{ items: Notice[] }>(`/api/notifications?today=${todayYmd()}`).then((r) => setItems(r.items)).catch(() => undefined);
  }, []);
  useEffect(() => {
    setSeen(readSeen(userId));
    load();
    const t = setInterval(load, 60000);
    window.addEventListener("focus", load);
    return () => { clearInterval(t); window.removeEventListener("focus", load); };
  }, [userId, load]);

  const mark = (keys: string[]) => {
    const next = new Set([...seen, ...keys]);
    setSeen(next);
    writeSeen(userId, next, items);
  };
  const go = (n: Notice) => { mark([n.key]); setOpen(false); navigate(n.link); };
  const count = unseenCount(items, seen);

  return (
    <div className="bell-wrap">
      <button type="button" className="bell" onClick={() => { setOpen((o) => !o); if (!open) load(); }} aria-label={count > 0 ? `Notifications, ${count} new` : "Notifications"} aria-expanded={open}>
        <svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path fill="currentColor" d="M12 22a2.5 2.5 0 0 0 2.45-2h-4.9A2.5 2.5 0 0 0 12 22Zm7-6V11a7 7 0 0 0-5.5-6.84V3.5a1.5 1.5 0 0 0-3 0v.66A7 7 0 0 0 5 11v5l-2 2v1h18v-1l-2-2Z" /></svg>
        {count > 0 && <span className="bell-badge">{count > 99 ? "99+" : count}</span>}
      </button>
      {open && (
        <div className="bell-panel" role="dialog" aria-label="Notifications">
          <div className="bell-head">
            <b>Notifications</b>
            {count > 0 && <button type="button" className="linkish" onClick={() => mark(items.map((n) => n.key))}>Mark all read</button>}
          </div>
          {items.length === 0 && <div className="bell-empty">Nothing needs you right now.</div>}
          {items.map((n) => (
            <button type="button" key={n.key} className={`bell-item${seen.has(n.key) ? "" : " new"}`} onClick={() => go(n)}>
              <span className={`bell-kind k-${n.kind}`}>{NOTICE_LABEL[n.kind]}</span>
              <span className="bell-title">{n.title}</span>
              {n.detail && <small>{n.detail}</small>}
              {n.at && n.kind !== "overdue" && <small className="muted">{fmtDate(n.at)}</small>}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
