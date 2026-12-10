import type { ReactNode } from "react";

const ICONS = {
  inbox: <path d="M4 13h4l2 3h4l2-3h4M5 5h14l1 8v6H4v-6z" />,
  search: <><circle cx="11" cy="11" r="6" /><path d="m20 20-4.5-4.5" /></>,
  clipboard: <><rect x="6" y="4" width="12" height="17" rx="2" /><path d="M9 4h6v3H9zM9 12h6M9 16h4" /></>,
  check: <><circle cx="12" cy="12" r="8" /><path d="m8.5 12.5 2.5 2.5 4.5-5" /></>,
  chat: <path d="M5 5h14v10H10l-4 4v-4H5z" />,
  chart: <path d="M5 19V9M10 19V5M15 19v-7M20 19H4" />,
  folder: <path d="M4 7h6l2 2h8v9H4z" />,
};

/** A friendly "nothing here" panel: an icon, a short line, what to do next, and an optional button. */
export function EmptyState({ icon = "inbox", title, hint, action }: { icon?: keyof typeof ICONS; title: string; hint?: ReactNode; action?: ReactNode }) {
  return (
    <div className="empty-state">
      <svg viewBox="0 0 24 24" aria-hidden="true">{ICONS[icon]}</svg>
      <b>{title}</b>
      {hint && <span>{hint}</span>}
      {action && <div className="empty-act">{action}</div>}
    </div>
  );
}
