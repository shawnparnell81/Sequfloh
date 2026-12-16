import { Menu } from "./Menu";
import type { Column } from "../lib/columns";

/** Turn columns on and off and move them left or right. Saved on the account. */
export function ColumnMenu({ all, shown, save }: { all: Column[]; shown: string[]; save: (next: string[] | null) => void }) {
  const ordered = [...shown.map((k) => all.find((c) => c.key === k)!), ...all.filter((c) => !shown.includes(c.key))];
  const move = (key: string, dir: -1 | 1) => {
    const i = shown.indexOf(key), j = i + dir;
    if (i < 0 || j < 0 || j >= shown.length) return;
    const next = shown.slice();
    [next[i], next[j]] = [next[j], next[i]];
    save(next);
  };
  return (
    <Menu label="Columns" className="btn ghost">
      {/* Clicks in here don't close the menu, so several columns can be changed at once. */}
      <div className="col-menu" onClick={(e) => e.stopPropagation()}>
        {ordered.map((c) => {
          const on = shown.includes(c.key), i = shown.indexOf(c.key);
          return (
            <div className="col-row" key={c.key}>
              <label><input type="checkbox" checked={on} disabled={c.fixed} onChange={() => save(on ? shown.filter((k) => k !== c.key) : [...shown, c.key])} /> {c.label}</label>
              <button type="button" aria-label={`Move ${c.label} left`} disabled={!on || i === 0} onClick={() => move(c.key, -1)}>↑</button>
              <button type="button" aria-label={`Move ${c.label} right`} disabled={!on || i === shown.length - 1} onClick={() => move(c.key, 1)}>↓</button>
            </div>
          );
        })}
        <button type="button" className="col-reset" onClick={() => save(null)}>Show all, usual order</button>
      </div>
    </Menu>
  );
}
