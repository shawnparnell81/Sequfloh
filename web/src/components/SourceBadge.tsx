/** Jinbo, Sensen, or whatever source was set. Nothing is shown when the drawing has no source. */
export function SourceBadge({ source }: { source?: string | null }) {
  const s = (source ?? "").trim();
  if (!s) return null;
  const kind = s.toLowerCase() === "jinbo" ? "jinbo" : s.toLowerCase() === "sensen" ? "sensen" : "other";
  return <span className={`src-badge src-${kind}`}>{s}</span>;
}
