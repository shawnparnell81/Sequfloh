import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../lib/api";
import type { DrawingRow, LinkPreview } from "../../lib/eng";
import { Modal } from "../../components/Modal";
import { SourceBadge } from "../../components/SourceBadge";

/**
 * Link drawings (Part Master) / Link parts (Drawings). Runs only when the button is pressed.
 * Shows matches on the Drawing number column first; nothing is saved until Save links.
 */
export function LinkByNumber({ scope, title, onClose, onSaved }: {
  scope: { productLineId?: string; drawingId?: string };
  title: string;
  onClose: () => void;
  onSaved: () => void;
}) {
  const [p, setP] = useState<LinkPreview | null>(null);
  const [error, setError] = useState("");
  const [picked, setPicked] = useState<Set<string>>(new Set());
  const [saving, setSaving] = useState(false);
  const [done, setDone] = useState<{ linked: number; skipped: { reason: string }[] } | null>(null);

  useEffect(() => {
    api<LinkPreview>("/api/eng/links/preview", { method: "POST", body: scope })
      .then((x) => { setP(x); setPicked(new Set(x.matches.map((m) => `${m.partId}:${m.drawingId}`))); })
      .catch((e) => setError(e.message));
  }, [scope.productLineId, scope.drawingId]);

  const save = async () => {
    if (!p) return;
    setSaving(true);
    try {
      const pairs = p.matches.filter((m) => picked.has(`${m.partId}:${m.drawingId}`)).map((m) => ({ partId: m.partId, drawingId: m.drawingId }));
      setDone(await api("/api/eng/links/apply", { method: "POST", body: { pairs } }));
      onSaved();
    } catch (e) { setError((e as Error).message); }
    setSaving(false);
  };

  if (done) {
    return (
      <Modal title="Links saved" onClose={onClose}>
        <p className="big-num"><b>{done.linked}</b> {done.linked === 1 ? "part linked" : "parts linked"}</p>
        {done.skipped.length > 0 && <ul className="plain">{done.skipped.map((s, i) => <li key={i}>{s.reason}</li>)}</ul>}
        <p className="muted">Drawings were not changed: names, revisions and files are exactly as they were.</p>
      </Modal>
    );
  }

  const keyOf = (m: { partId: string; drawingId: string }) => `${m.partId}:${m.drawingId}`;
  const toggle = (id: string) => setPicked((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  return (
    <Modal title={title} onClose={onClose} wide
      actions={p && <button className="rb primary" disabled={saving || picked.size === 0} onClick={save}>{saving ? "Saving…" : `Save ${picked.size} ${picked.size === 1 ? "link" : "links"}`}</button>}>
      <p className="muted">Matches a part's <b>Drawing number</b>, <b>Sensen #</b>, or <b>Jinbo part #</b>. Drawing number and Sensen # must be the same aside from case and outer spaces. A Jinbo part # also matches when a trailing -DP is ignored, or when the letter right after a dash differs (S0387-A0252L matches S0387-B0252L). OLD drawings are skipped. A part can match more than one drawing, and drawings already linked stay linked. Nothing is saved until you press Save.</p>
      {error && <div className="error">{error}</div>}
      {!p && !error && <div className="busy">Checking…</div>}
      {p && (
        <>
          <div className="tally">
            <span className="t-ok"><b>{p.matches.length}</b> match</span>
            <span className="t-warn"><b>{p.unmatched.length}</b> no matching drawing</span>
            {!scope.drawingId && <span className="t-mute"><b>{p.noDrawingNumber}</b> no drawing number</span>}
            <span className="t-mute"><b>{p.alreadyLinked.length}</b> already linked</span>
          </div>
          <div className="link-cols">
            <section>
              <div className="col-head ok">Will link <button className="linkish" onClick={() => setPicked(picked.size === p.matches.length ? new Set() : new Set(p.matches.map(keyOf)))}>{picked.size === p.matches.length ? "Clear all" : "Pick all"}</button></div>
              {p.matches.length === 0 && <p className="muted pad">No new matches.</p>}
              <ul className="match-list">
                {p.matches.map((m) => (
                  <li key={keyOf(m)}>
                    <label className="check">
                      <input type="checkbox" checked={picked.has(keyOf(m))} onChange={() => toggle(keyOf(m))} />
                      <span className="mono b">{m.partNumber}</span>
                      <span className="arrow">→</span>
                      <SourceBadge source={m.source} />
                      <span className="dchip">{m.drawing}{m.revision ? <i>Rev {m.revision}</i> : null}</span>
                      <small>{m.line}{m.via ? ` · ${m.via}` : ""}</small>
                    </label>
                  </li>
                ))}
              </ul>
            </section>
            <section>
              <div className="col-head warn">No matching drawing</div>
              {p.unmatched.length === 0 && <p className="muted pad">None.</p>}
              <ul className="match-list">
                {p.unmatched.map((u) => <li key={u.partId}><span className="mono b">{u.partNumber}</span><small>Drawing number <span className="mono">{u.drawingNumber}</span> · {u.line}</small></li>)}
              </ul>
              {p.alreadyLinked.length > 0 && (
                <>
                  <div className="col-head mute">Already linked (left as they are)</div>
                  <ul className="match-list">
                    {p.alreadyLinked.map((a) => (
                      <li key={a.partId}><span className="mono b">{a.partNumber}</span><small>Linked to <span className="mono">{a.linkedDrawing}</span>{!a.same && a.drawingNumber && <em className="flag"> · file says {a.drawingNumber}</em>}</small></li>
                    ))}
                  </ul>
                </>
              )}
            </section>
          </div>
        </>
      )}
    </Modal>
  );
}

/** Link (or change the link of) one part by picking a drawing by hand. */
export function PickDrawing({ partNumber, onClose, onPick }: { partNumber: string; onClose: () => void; onPick: (d: DrawingRow) => Promise<void> }) {
  const [q, setQ] = useState("");
  const [rows, setRows] = useState<DrawingRow[] | null>(null);
  useEffect(() => {
    const t = setTimeout(() => api<DrawingRow[]>(`/api/eng/drawings?q=${encodeURIComponent(q)}`).then(setRows).catch(() => setRows([])), 180);
    return () => clearTimeout(t);
  }, [q]);
  return (
    <Modal title={`Link a drawing to ${partNumber}`} onClose={onClose} wide>
      <input className="picker-search" placeholder="Search drawing number or title" value={q} onChange={(e) => setQ(e.target.value)} autoFocus />
      <div className="picker-list">
        {rows?.length === 0 && <p className="muted pad">No drawings found. <Link to="/engineering/drawings">Import drawings</Link> first.</p>}
        {rows?.slice(0, 200).map((d) => (
          <button key={d.id} className="picker-row" onClick={() => onPick(d)}>
            <span className="mono b">{d.drawingNumber}</span>
            <span>{d.title ?? ""}</span>
            <span className="mono">{d.revision ? `Rev ${d.revision}` : "No revision"}</span>
            <span className={`state ${d.status === "Released" ? "ok" : "off"}`}>{d.status}</span>
          </button>
        ))}
      </div>
    </Modal>
  );
}
