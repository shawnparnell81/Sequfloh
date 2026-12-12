import type { ReactNode } from "react";
import { useLocation } from "react-router-dom";
import { Hero, OwnedStrip } from "../../components/Hero";

export function FormsFrame({ title, kicker, actions, children }: { title: string; kicker?: string; actions?: ReactNode; children: ReactNode }) {
  const { pathname } = useLocation();
  const items = [
    { path: "/forms", label: "Blank forms", on: pathname === "/forms" || /^\/forms\/[0-9a-f-]{36}/.test(pathname) },
    { path: "/forms/filled", label: "Filled forms" },
    { path: "/forms/built", label: "Built forms", on: pathname.startsWith("/forms/built") && pathname !== "/forms/built/library" },
    { path: "/forms/built/library", label: "Template library" },
    { path: "/forms/records", label: "Records" },
    { path: "/forms/assign", label: "Product-line assignments" },
  ];
  return (
    <>
      <Hero title={title} kicker={kicker ?? "Forms"} actions={actions} compact />
      <OwnedStrip items={items} active={pathname} />
      <section className="content print-area">{children}</section>
    </>
  );
}
