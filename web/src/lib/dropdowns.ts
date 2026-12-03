import { useEffect, useState } from "react";
import { api } from "./api";

type Value = { label: string; isDefault: boolean };
type All = Record<string, Value[]>;
let cache: Promise<All> | null = null;
export const forgetDropdowns = () => { cache = null; };

/** The active values of one Admin dropdown list, in order. Empty until loaded or if the list has no values. */
export function useDropdown(key: string): string[] {
  const [list, setList] = useState<string[]>([]);
  useEffect(() => {
    (cache ??= api<All>("/api/dropdowns").catch((): All => { cache = null; return {}; })).then((all) => setList((all[key] ?? []).map((v) => v.label)));
  }, [key]);
  return list;
}
