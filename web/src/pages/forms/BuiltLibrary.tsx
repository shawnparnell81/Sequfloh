import { useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";
import type { LibraryDetail, LibraryIndex } from "../../lib/builtForms";
import { FormsFrame } from "./FormsFrame";
import { FormSheet } from "./FormSheet";
import { NewDesign } from "./BuiltForms";
import { PrintButton } from "../../components/RecordBar";

/** The built-in template library: browse by category, preview a template, and start a new draft form from it. */
export function BuiltLibrary() {
  const navigate = useNavigate();
  const [lib, setLib] = useState<LibraryIndex | null>(null);
  const [cat, setCat] = useState("");
  const [q, setQ] = useState("");
  const [open, setOpen] = useState<LibraryDetail | null>(null);
  const [starting, setStarting] = useState<LibraryDetail | null>(null);
  const [error, setError] = useState("");
  const [params] = useSearchParams();
  const opened = useRef(false);
  useEffect(() => { api<LibraryIndex>("/api/forms/built/library").then(setLib).catch((e) => setError(e.message)); }, []);
  useEffect(() => {
    const key = params.get("template");
    if (!key || opened.current) return;
    opened.current = true;
    api<LibraryDetail>(`/api/forms/built/library/${encodeURIComponent(key)}`).then(setStarting).catch((e) => setError(e.message));
  }, [params]);
  const shown = useMemo(() => {
    const needle = q.trim().toLowerCase();
    return (lib?.templates ?? []).filter((t) => (!cat || t.category === cat) && (!needle || t.title.toLowerCase().includes(needle) || t.purpose.toLowerCase().includes(needle)));
  }, [lib, cat, q]);
  const catName = (code: string) => lib?.categories.find((c) => c.code === code)?.name ?? code;
  const preview = (key: string) => api<LibraryDetail>(`/api/forms/built/library/${encodeURIComponent(key)}`).then(setOpen).catch((e) => setError(e.message));

  return (
    <FormsFrame title="Template library" kicker={lib ? `${lib.templates.length} templates to start a form from` : "Template library"}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {open ? (
        <div className="lib-preview">
          <div className="pm-tools no-print">
            <button className="btn" onClick={() => setOpen(null)}>← Back to the library</button>
            <span className="spacer" />
            <button className="btn primary" onClick={() => setStarting(open)}>Start from this template</button>
          </div>
          <div className="lib-about">
            <span className="tag t-mute">{open.categoryName}</span>
            {open.purpose && <p><b>Purpose.</b> {open.purpose}</p>}
            {open.scope && <p><b>Scope.</b> {open.scope}</p>}
          </div>
          <FormSheet def={open.definition} header={{ documentId: "", rev: "", title: open.title, date: null, approvedBy: "" }} values={{}} editable={false} />
        </div>
      ) : lib && (
        <div className="lib-split">
          <nav className="lib-cats">
            <button className={!cat ? "on" : ""} onClick={() => setCat("")}>All templates <span>{lib.templates.length}</span></button>
            {lib.categories.map((c) => <button key={c.code} className={cat === c.code ? "on" : ""} onClick={() => setCat(c.code)} title={c.description}>{c.name} <span>{c.count}</span></button>)}
          </nav>
          <div>
            <div className="pm-tools no-print"><input type="search" className="pm-search narrow" placeholder="Search templates" value={q} onChange={(e) => setQ(e.target.value)} /><span className="spacer" /><PrintButton /></div>
            {shown.length === 0 ? <div className="drop-empty"><b>No templates match</b></div> : (
              <table className="grid-table">
                <thead><tr><th>Template</th><th>Category</th><th>Purpose</th><th className="num">Fields</th></tr></thead>
                <tbody>{shown.map((t) => (
                  <tr key={t.key} onClick={() => preview(t.key)}>
                    <td className="b">{t.title}</td>
                    <td>{catName(t.category)}</td>
                    <td className="muted">{t.purpose}</td>
                    <td className="num">{t.fieldCount}</td>
                  </tr>))}</tbody>
              </table>
            )}
          </div>
        </div>
      )}
      {starting && <NewDesign libraryKey={starting.key} title={starting.title} onClose={() => setStarting(null)} onMade={(id) => navigate(`/forms/built/${id}`)} />}
    </FormsFrame>
  );
}
