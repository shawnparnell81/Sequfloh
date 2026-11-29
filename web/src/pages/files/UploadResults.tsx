import type { UploadResult } from "../../lib/api";
import type { Picked } from "../../lib/files";

const LABEL: Record<UploadResult["outcome"], string> = {
  created: "Saved", versioned: "New version", conflict: "Name taken", locked: "Checked out", invalid: "Not saved",
};

/** What happened to each file. A name that's taken is never renamed: the person picks new version or skip. */
export function UploadResults({ results, pending, onVersion, onClose }: {
  results: UploadResult[];
  pending: Map<string, Picked>;
  onVersion: (items: Picked[]) => void;
  onClose: () => void;
}) {
  const conflicts = results.filter((r) => r.outcome === "conflict" && pending.has(r.path));
  const saved = results.filter((r) => r.outcome === "created" || r.outcome === "versioned").length;
  return (
    <div className="results no-print" role="status">
      <div className="results-head">
        <b>{saved} of {results.length} saved</b>
        {conflicts.length > 1 && <button className="rb" onClick={() => onVersion(conflicts.map((c) => pending.get(c.path)!))}>Save all {conflicts.length} as new versions</button>}
        <button className="rb" onClick={onClose}>Close</button>
      </div>
      <ul>
        {results.map((r, i) => (
          <li key={i} className={`r-${r.outcome}`}>
            <span className="r-tag">{LABEL[r.outcome]}</span>
            <span className="mono r-path">{r.path}</span>
            {r.message && <span className="r-msg">{r.message}</span>}
            {r.outcome === "conflict" && pending.has(r.path) && (
              <span className="r-act">
                <button className="rb" onClick={() => onVersion([pending.get(r.path)!])}>Save as new version</button>
              </span>
            )}
          </li>
        ))}
      </ul>
    </div>
  );
}
