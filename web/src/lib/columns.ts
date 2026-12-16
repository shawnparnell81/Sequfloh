import { patchAccountPrefs, useAccountPrefs } from "./userPrefs";

export type Column = { key: string; label: string; /** Stays on: the row can't be read without it. */ fixed?: boolean };

/** The keys to show, in the person's order. A column added to the app later shows up at the end. */
export function visibleColumns(all: Column[], saved: string[] | null | undefined): string[] {
  if (!saved?.length) return all.map((c) => c.key);
  const known = new Set(all.map((c) => c.key));
  // "-key" means the person hid it, so it is told apart from a column they have never seen.
  const hidden = new Set(saved.filter((k) => k.startsWith("-")).map((k) => k.slice(1)));
  const shown = saved.filter((k) => known.has(k));
  for (const c of all) if (!shown.includes(c.key) && (c.fixed || !hidden.has(c.key))) shown.push(c.key);
  return shown;
}

/** What to store so hidden columns stay hidden. */
export function columnsToSave(all: Column[], shown: string[]): string[] {
  return [...shown, ...all.filter((c) => !shown.includes(c.key)).map((c) => `-${c.key}`)];
}

export function useColumns(table: string, all: Column[]) {
  const prefs = useAccountPrefs();
  const shown = visibleColumns(all, prefs.columns?.[table]);
  const save = (next: string[] | null) => {
    const columns = { ...(prefs.columns ?? {}) };
    if (next) columns[table] = columnsToSave(all, next); else delete columns[table];
    void patchAccountPrefs({ columns });
  };
  return { shown, save };
}
