import { useEffect, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { hasJinboAndSensen, typesForNewOrder, type DrawingPick, type PartPick, type WoPartLine, type WoType } from "../../lib/wo";
import { Hero } from "../../components/Hero";
import { FormSelect, PartPicker, WiSelect, WoDrawingPicks } from "./Pickers";
import { PartsListEditor, cleanLines } from "./PartsList";
import { PartHistory } from "../../components/PartHistory";
import { AssignSiteFields, usePriorities } from "../../lib/floor";

type TemplateRow = { id: string; name: string; typeId: string; typeName: string; title: string; partNumber: string | null; createdById: string | null };
type TemplateDetail = {
  id: string; typeId: string; title: string; part: PartPick | null; customer: string | null; quantity: number | null; notes: string | null; priority: string;
  signOffRequired: boolean; include8D: boolean; workInstructionId: string | null; validationFormId: string | null; parts: WoPartLine[];
};

export function NewWorkOrder() {
  const { can, state } = useAuth();
  const myId = state.status === "signedIn" ? state.me.id : null;
  const navigate = useNavigate();
  useTabTitle("New work order");
  const [types, setTypes] = useState<WoType[] | null>(null);
  const [typeId, setTypeId] = useState("");
  const [title, setTitle] = useState("");
  const [part, setPart] = useState<PartPick | null>(null);
  const [customer, setCustomer] = useState("");
  const [quantity, setQuantity] = useState("");
  const [notes, setNotes] = useState("");
  const [workCompleted, setWorkCompleted] = useState("");
  const [findings, setFindings] = useState("");
  const [signOff, setSignOff] = useState(false);
  const [priority, setPriority] = useState("Normal");
  const [dueDate, setDueDate] = useState("");
  const [assignTo, setAssignTo] = useState("");
  const [siteId, setSiteId] = useState("");
  const [include8D, setInclude8D] = useState(false);
  const priorities = usePriorities();
  const [wi, setWi] = useState("");
  const [form, setForm] = useState("");
  const [lines, setLines] = useState<WoPartLine[]>([]);
  const [drawings, setDrawings] = useState<DrawingPick[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const [params] = useSearchParams();
  const [projects, setProjects] = useState<{ id: string; name: string }[]>([]);
  const [projectId, setProjectId] = useState(params.get("projectId") ?? "");
  useEffect(() => { api<{ id: string; name: string }[]>("/api/projects/pick?open=true").then(setProjects).catch(() => setProjects([])); }, []);
  const kind = params.get("kind");
  useEffect(() => { api<WoType[]>("/api/wo-types").then((t) => {
    const on = typesForNewOrder(t, kind);
    setTypes(on);
    if (kind) { const match = on[0]; if (match) setTypeId(match.id); }
  }).catch((e) => setError(e.message)); }, [kind]);
  const type = types?.find((t) => t.id === typeId);

  const [templates, setTemplates] = useState<TemplateRow[]>([]);
  const [templateId, setTemplateId] = useState("");
  const [savedNote, setSavedNote] = useState("");
  const loadTemplates = () => api<TemplateRow[]>("/api/wo-templates").then(setTemplates).catch(() => setTemplates([]));
  useEffect(() => { loadTemplates(); }, []);
  const usable = templates.filter((t) => types?.some((ty) => ty.id === t.typeId));
  const picked = usable.find((t) => t.id === templateId);

  const applyTemplate = async (id: string) => {
    const hadTemplate = !!templateId;
    setTemplateId(id); setSavedNote("");
    if (!id) {
      if (hadTemplate) {
        setTitle(""); setPart(null); setCustomer(""); setQuantity(""); setNotes(""); setPriority("Normal");
        setSignOff(false); setInclude8D(false); setWi(""); setForm(""); setLines([]);
      }
      return;
    }
    try {
      const t = await api<TemplateDetail>(`/api/wo-templates/${id}`);
      setTypeId(t.typeId); setTitle(t.title); setPart(t.part); setCustomer(t.customer ?? ""); setQuantity(t.quantity?.toString() ?? "");
      setNotes(t.notes ?? ""); setPriority(t.priority || "Normal"); setSignOff(t.signOffRequired); setInclude8D(t.include8D);
      setWi(t.workInstructionId ?? ""); setForm(t.validationFormId ?? ""); setLines(t.parts ?? []);
    } catch (e) { setError((e as Error).message); }
  };

  const saveTemplate = async () => {
    const name = window.prompt("Name this template", title.trim())?.trim();
    if (!name) return;
    setError(""); setSavedNote("");
    try {
      const r = await api<{ id: string; name: string }>("/api/wo-templates", {
        method: "POST", body: {
          name, typeId, title, partId: part?.id ?? null, partNumber: part?.partNumber ?? null, customer: customer.trim() || null, quantity: quantity ? Number(quantity) : null,
          notes: notes.trim() || null, priority, signOffRequired: signOff, include8D: type?.kind !== "fai" && include8D,
          workInstructionId: type?.kind === "repair" ? wi || null : null, validationFormId: type?.kind === "fai" ? form || null : null,
          parts: type?.kind === "repair" ? cleanLines(lines) : null,
        },
      });
      await loadTemplates(); setTemplateId(r.id); setSavedNote(`Saved template "${r.name}".`);
    } catch (e) { setError((e as Error).message); }
  };

  const deleteTemplate = async () => {
    if (!picked || !window.confirm(`Delete the template "${picked.name}"? Orders made from it are not changed.`)) return;
    try { await api(`/api/wo-templates/${picked.id}`, { method: "DELETE" }); setTemplateId(""); await loadTemplates(); } catch (e) { setError((e as Error).message); }
  };

  const create = async (startNow: boolean) => {
    setBusy(true); setError("");
    try {
      const r = await api<{ id: string }>("/api/wo", {
        method: "POST", body: {
          typeId, title, partId: part?.id ?? null, partNumber: part?.partNumber ?? null, customer: customer.trim() || null, quantity: quantity ? Number(quantity) : null, notes: notes.trim() || null,
          workCompleted: workCompleted.trim() || null, findings: findings.trim() || null,
          signOffRequired: signOff, workInstructionId: type?.kind === "repair" ? wi || null : null, validationFormId: type?.kind === "fai" ? form || null : null,
          parts: type?.kind === "repair" ? cleanLines(lines) : null, startNow, projectId: projectId || null, priority, dueDate: dueDate || null, include8D: type?.kind !== "fai" && include8D,
          drawingIds: drawings.map((d) => d.id), assignedUserId: assignTo || null, siteId: siteId || null,
        },
      });
      navigate(`/work-orders/${r.id}`, { replace: true });
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };

  return (
    <>
      <Hero compact title="New Order" kicker="Lands on the Shop Floor the moment you create it" />
      <section className="content narrow-form">
        {error && <div className="error">{error}</div>}
        {savedNote && <div className="note-box">{savedNote}</div>}
        {usable.length > 0 && (
          <div className="template-row">
            <label>Start from a template <small>fills the form; change anything before creating</small>
              <select value={templateId} onChange={(e) => applyTemplate(e.target.value)}>
                <option value="">Blank order</option>
                {usable.map((t) => <option key={t.id} value={t.id}>{t.name} · {t.typeName}</option>)}
              </select>
            </label>
            {picked && (picked.createdById === myId || can("wo.types")) && <button type="button" className="btn ghost" onClick={deleteTemplate}>Delete template</button>}
          </div>
        )}
        <div className="section-label">1 · Type</div>
        {types && types.length === 0 && <div className="note-box">{kind ? `No ${kind === "fai" ? "FAI" : kind} work order type is turned on. ` : "No work order types are turned on. "}{can("wo.types") ? "Add them in Admin → Work order types." : "Ask an Admin to add them."}</div>}
        <div className="type-tiles">
          {types?.map((t) => (
            <button key={t.id} type="button" className={`type-tile c-${t.color}${typeId === t.id ? " on" : ""}`} onClick={() => setTypeId(t.id)}>
              <b>{t.name}</b><small className="mono">{t.prefix}-…</small>
              {t.kind !== "standard" && <em>{t.kind === "repair" ? "Parts list · WI" : "Drawing · validation form"}</em>}
            </button>
          ))}
        </div>

        {type && (
          <>
            <div className="section-label">2 · Details</div>
            <div className="fields two">
              <label className="span2">Description<input value={title} onChange={(e) => setTitle(e.target.value)} autoFocus /></label>
              <label>Part <small>optional</small><PartPicker value={part} onPick={(p) => { setPart(p); if (p?.customer && !customer) setCustomer(p.customer); }} /></label>
              {part && <div className="span2"><PartHistory partId={part.id} compact newTab /></div>}
              <label>Customer <small>optional</small><input value={customer} onChange={(e) => setCustomer(e.target.value)} /></label>
              <label>Quantity <small>optional</small><input type="number" min="0" value={quantity} onChange={(e) => setQuantity(e.target.value)} /></label>
              <label>Priority<select value={priority} onChange={(e) => setPriority(e.target.value)}>{(priorities.length ? priorities : [priority]).map((p) => <option key={p}>{p}</option>)}</select></label>
              <AssignSiteFields assignTo={assignTo} siteId={siteId} onAssign={setAssignTo} onSite={setSiteId} />
              <label>Due date <small>optional</small><input type="date" value={dueDate} onChange={(e) => setDueDate(e.target.value)} /></label>
              {projects.length > 0 && <label className="span2">Project <small>optional · the order's time rolls up to it</small><select value={projectId} onChange={(e) => setProjectId(e.target.value)}><option value="">No project</option>{projects.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>}
              <label className="span2">Notes <small>optional</small><textarea rows={3} value={notes} onChange={(e) => setNotes(e.target.value)} /></label>
              <label className="span2">Work completed <small>optional</small><textarea rows={3} value={workCompleted} onChange={(e) => setWorkCompleted(e.target.value)} /></label>
              <label className="span2">Findings <small>optional · good or bad</small><textarea rows={3} value={findings} onChange={(e) => setFindings(e.target.value)} /></label>
              <WoDrawingPicks partId={part?.id} selected={drawings} onChange={setDrawings} excludeIds={type.kind === "fai" && part?.drawing ? [part.drawing.id] : []}
                hint={type.kind === "fai" ? "Optional extra drawings. The part's linked drawing comes in automatically." : "Optional · pick from the part or search. Nothing is added automatically."} />
            </div>

            {type.kind === "repair" && (
              <>
                <div className="section-label">3 · Repair</div>
                <div className="fields">
                  <label>Work instruction<WiSelect value={wi} onChange={setWi} /></label>
                </div>
                <div className="sublabel">Parts list</div>
                <PartsListEditor lines={lines} onChange={setLines} />
              </>
            )}

            {type.kind === "fai" && (
              <>
                <div className="section-label">3 · First article</div>
                <div className="fields two">
                  <div className="field">
                    <span className="flabel">Drawing <small>from the part's existing link</small></span>
                    {!part && <div className="note-box">Pick the part first. Its linked drawing comes in automatically.</div>}
                    {part && part.drawing && <div className="picked"><b className="mono">{part.drawing.drawingNumber}</b><span>{part.drawing.revision ? `Rev ${part.drawing.revision}` : "No revision file yet"}</span><small>{part.drawing.revisionStatus ?? ""}</small></div>}
                    {part && !part.drawing && hasJinboAndSensen(part.drawings ?? []) && <div className="note-box">This part has Jinbo and Sensen drawings. Pick the one that matches the unit above. It is not chosen for you.</div>}
                    {part && !part.drawing && !hasJinboAndSensen(part.drawings ?? []) && <div className="note-box">No drawing is linked to {part.partNumber}. The field stays blank; nothing is guessed. Link one in Engineering if it should have one, or link a drawing above.</div>}
                  </div>
                  <label>Validation form <small>from the Forms library</small><FormSelect value={form} onChange={setForm} partId={part?.id} /></label>
                </div>
              </>
            )}

            <div className="section-label">{type.kind === "standard" ? "3" : "4"} · Sign-off</div>
            <label className="switch-row">
              <input type="checkbox" checked={signOff} onChange={(e) => setSignOff(e.target.checked)} />
              <span className="switch" aria-hidden />
              <span><b>Include sign-off on this order</b><small>Off unless you turn it on. When on, the order can't close until someone with sign-off permission signs it.</small></span>
            </label>

            {type.kind !== "fai" && (
              <label className="switch-row">
                <input type="checkbox" checked={include8D} onChange={(e) => setInclude8D(e.target.checked)} />
                <span className="switch" aria-hidden />
                <span><b>Include 8D Report</b><small>Attach the file on the order, now or later.</small></span>
              </label>
            )}

            <div className="form-actions">
              <button className="btn primary" disabled={busy || !title.trim()} onClick={() => create(false)}>{busy ? "Creating…" : "Create work order"}</button>
              {<button className="btn dark" disabled={busy || !title.trim()} onClick={() => create(true)}>Create and claim it</button>}
              <button className="btn ghost" disabled={busy} onClick={saveTemplate} title="Save these settings to start the next order from">Save as template</button>
              <button className="btn ghost" onClick={() => navigate(-1)}>Cancel</button>
            </div>
          </>
        )}
      </section>
    </>
  );
}
