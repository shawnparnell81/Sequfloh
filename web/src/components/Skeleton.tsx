const widths = ["62%", "78%", "54%", "70%", "46%", "66%", "58%", "74%"];

export function SkeletonRows({ rows = 6, label = "Loading…" }: { rows?: number; label?: string }) {
  return (
    <div className="skel-list" role="status" aria-busy="true">
      <span className="sr-only">{label}</span>
      {Array.from({ length: rows }, (_, i) => (
        <div className="skel-row" key={i}>
          <span className="skel" style={{ width: "14%" }} />
          <span className="skel" style={{ width: widths[i % widths.length] }} />
          <span className="skel" style={{ width: "10%" }} />
        </div>
      ))}
    </div>
  );
}

export function Loading({ label = "Opening…" }: { label?: string }) {
  return (
    <div className="skel-record" role="status" aria-busy="true">
      <span className="sr-only">{label}</span>
      <span className="skel skel-title" />
      <div className="skel-grid">
        {Array.from({ length: 6 }, (_, i) => <span className="skel" key={i} style={{ width: widths[i] }} />)}
      </div>
      <span className="skel skel-block" />
    </div>
  );
}

export function SkeletonBoard({ label = "Loading the floor…" }: { label?: string }) {
  return (
    <div className="skel-board" role="status" aria-busy="true">
      <span className="sr-only">{label}</span>
      {Array.from({ length: 4 }, (_, i) => (
        <div className="skel-lane" key={i}>
          <span className="skel" style={{ width: "40%" }} />
          {Array.from({ length: 3 - (i % 2) }, (_, j) => <span className="skel skel-card" key={j} />)}
        </div>
      ))}
    </div>
  );
}
