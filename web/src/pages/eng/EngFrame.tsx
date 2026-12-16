import type { ReactNode } from "react";
import { useLocation } from "react-router-dom";
import { Hero, OwnedStrip } from "../../components/Hero";

export function engItems(path: string) {
  return [
    { path: "/engineering", label: "Part Master", on: path === "/engineering" || path.startsWith("/engineering/parts") },
    { path: "/engineering/drawings", label: "Drawings" },
    { path: "/engineering/history", label: "Revision history" },
    { path: "/engineering/wi", label: "Work instructions" },
    { path: "/engineering/procedures", label: "Procedures", on: path.startsWith("/engineering/procedures") },
    { path: "/engineering/calibration", label: "Calibration" },
    { path: "/engineering/master-documents", label: "Master Documents" },
    { path: "/engineering/lines", label: "Product lines" },
  ];
}

/** Engineering pages share a compact hero so the work sits high on the screen. A record page is `bare`: its breadcrumb says where it is. */
export function EngFrame({ title, kicker, actions, children, wide, bare }: { title: string; kicker?: string; actions?: ReactNode; children: ReactNode; wide?: boolean; bare?: boolean }) {
  const location = useLocation();
  return (
    <>
      {!bare && <Hero title={title} kicker={kicker ?? "Engineering"} actions={actions} compact />}
      <OwnedStrip items={engItems(location.pathname)} active={location.pathname} />
      <section className={`content print-area${wide ? " wide" : ""}`}>{children}</section>
    </>
  );
}
