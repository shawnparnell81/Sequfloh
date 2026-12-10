import { useEffect, useState, type ReactNode } from "react";
import { api } from "../../lib/api";
import { Hero } from "../../components/Hero";

export type LineName = { id: string; name: string };

export function useLines() {
  const [lines, setLines] = useState<LineName[]>([]);
  useEffect(() => { api<LineName[]>("/api/eng/line-names").then(setLines).catch(() => setLines([])); }, []);
  return lines;
}

/** A module home: the current page header, and product lines down the side. Only these pages use this layout. */
export function ModuleFrame({ title, kicker, actions, lineId, onLine, showLines = true, fill = false, children }: {
  title: string; kicker?: string; actions?: ReactNode; lineId: string; onLine: (id: string) => void; showLines?: boolean; fill?: boolean; children: ReactNode;
}) {
  const lines = useLines();
  return (
    <>
      <Hero compact title={title} kicker={kicker} actions={actions} />
      <section className={fill ? "content fill" : "content"}>
        {showLines ? (
          <div className="mod-home">
            <nav className="mod-lines" aria-label="Product lines">
              <button type="button" className={lineId === "" ? "on" : ""} onClick={() => onLine("")}>All lines</button>
              {lines.map((l) => <button type="button" key={l.id} className={lineId === l.id ? "on" : ""} onClick={() => onLine(l.id)}>{l.name}</button>)}
            </nav>
            <div>{children}</div>
          </div>
        ) : children}
      </section>
    </>
  );
}
