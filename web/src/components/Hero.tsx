import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { useShellModuleStrip } from "../lib/moduleNav";

/** The carbon page header: hazard edge, giant title (second word outlined), optional kicker and actions. */
export function Hero({ title, kicker, actions, children, compact }: { title: string; kicker?: string; actions?: ReactNode; children?: ReactNode; compact?: boolean }) {
  const [first, ...rest] = title.split(" ");
  return (
    <header className={`hero no-print${compact ? " compact" : ""}`}>
      <div className="hazard" aria-hidden />
      <div className="hero-main">
        {kicker && <div className="kicker">{kicker}</div>}
        <h1 className="hero-title">
          <span>{first}</span>
          {rest.length > 0 && <span className="outline"> {rest.join(" ")}</span>}
        </h1>
        {children}
      </div>
      {actions && <div className="hero-actions">{actions}</div>}
    </header>
  );
}

export function SubStrip({ items, active }: { items: { path: string; label: string; on?: boolean }[]; active: string }) {
  return (
    <nav className="substrip no-print" aria-label="Section pages">
      {items.map((i) => (
        <Link key={i.path} to={i.path} className={(i.on ?? active.startsWith(i.path)) ? "on" : ""}>
          {i.label}
        </Link>
      ))}
    </nav>
  );
}

/** The same strip, left out while the shell is already showing that module's pages. */
export function OwnedStrip(props: { items: { path: string; label: string; on?: boolean }[]; active: string }) {
  const owned = useShellModuleStrip();
  if (owned) return null;
  return <SubStrip {...props} />;
}
