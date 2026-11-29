import { fmtDateTime } from "../../lib/dates";
import type { ReactNode } from "react";
import { Navigate, useLocation } from "react-router-dom";
import { Hero, SubStrip } from "../../components/Hero";
import { useAuth } from "../../lib/auth";
import { adminPages } from "../../lib/stations";

export function AdminFrame({ title, actions, children }: { title: string; actions?: ReactNode; children: ReactNode }) {
  const { can } = useAuth();
  const location = useLocation();
  const items = adminPages.filter((a) => a.perms.some(can));
  return (
    <>
      <Hero title={title} kicker="Admin" actions={actions} />
      <SubStrip items={items} active={location.pathname} />
      <section className="content print-area">{children}</section>
    </>
  );
}

export function AdminHome() {
  const { can } = useAuth();
  const first = adminPages.find((a) => a.perms.some(can));
  return first ? <Navigate to={first.path} replace /> : <Navigate to="/" replace />;
}

/** Date and time for records, lists, prints and PDF views. Comes from the one shared formatter (MM/DD/YYYY). */
export function fmtDate(iso: string) {
  return fmtDateTime(iso);
}
