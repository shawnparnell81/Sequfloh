import { useState } from "react";
import {
  FIELD_TYPES, OPERATORS, SIGN_ROLES, allKeys, needsOptions, newKey, typeLabel,
  type Cond, type FieldDef, type FormDef, type SectionDef, type SignatureDef, type TableDef,
} from "../../lib/builtForms";

type Props = { def: FormDef; onChange: (d: FormDef) => void; readOnly?: boolean };

const move = <T,>(list: T[], i: number, by: number): T[] => {
  const j = i + by;
  if (j < 0 || j >= list.length) return list;
  const out = [...list];
  [out[i], out[j]] = [out[j], out[i]];
  return out;
};
const lines = (s: string) => s.split("\n").map((x) => x.trim()).filter(Boolean);

/** The form designer: sections, and in each one its fields, tables and signature lines. Nothing is saved until Save. */
export function BuiltDesigner({ def, onChange, readOnly }: Props) {
  const [open, setOpen] = useState<string | null>(null);
  const set = (patch: Partial<FormDef>) => onChange({ ...def, ...patch });
  const keys = allKeys(def);

  const addSection = () => {
    const key = newKey("Section", keys, "sec");
    set({ sections: [...def.sections, { key, title: "New section", columns: 2 }] });
    setOpen(key);
  };
  const putSection = (i: number, s: SectionDef) => set({ sections: def.sections.map((x, k) => (k === i ? s : x)) });
  const removeSection = (s: SectionDef) => {
    if (!confirm(`Remove the section "${s.title}" and everything in it?`)) return;
    set({
      sections: def.sections.filter((x) => x.key !== s.key && x.parent !== s.key),
      fields: def.fields.filter((f) => f.section !== s.key),
      tables: def.tables.filter((t) => t.section !== s.key),
      signatures: def.signatures.filter((g) => g.section !== s.key),
    });
  };
  const addField = (section: string, type = "text") => {
    const label = type === "instruction" ? "Instruction" : "New field";
    const key = newKey(type === "instruction" ? "note" : label, keys);
    const f: FieldDef = { key, label, type, section, ...(type === "instruction" ? { help: "Type the instruction here." } : {}) };
    set({ fields: [...def.fields, f] });
    setOpen(key);
  };
  const addTable = (section: string) => {
    const key = newKey("Table", keys, "t");
    set({ tables: [...def.tables, { key, title: "New table", section, columns: [{ key: "item", label: "Item", type: "text" }, { key: "result", label: "Result", type: "text" }], minRows: 1 }] });
    setOpen(key);
  };
  const addSignature = (section: string) => {
    const key = newKey("Signed by", keys, "sig");
    set({ signatures: [...def.signatures, { key, label: "Signed by", role: "approved", meaning: "I approve this record.", section, order: def.signatures.length + 1, required: true }] });
    setOpen(key);
  };
  const putField = (key: string, f: FieldDef) => set({ fields: def.fields.map((x) => (x.key === key ? f : x)) });
  const putTable = (key: string, t: TableDef) => set({ tables: def.tables.map((x) => (x.key === key ? t : x)) });
  const putSign = (key: string, g: SignatureDef) => set({ signatures: def.signatures.map((x) => (x.key === key ? g : x)) });
  const moveField = (key: string, by: number) => {
    const f = def.fields.find((x) => x.key === key)!;
    const same = def.fields.map((x, i) => [x, i] as const).filter(([x]) => x.section === f.section);
    const at = same.findIndex(([x]) => x.key === key);
    const other = same[at + by];
    if (!other) return;
    set({ fields: move(def.fields, same[at][1], other[1] - same[at][1]) });
  };
  const sectionKeys = new Set(def.sections.map((s) => s.key));
  const loose = def.fields.filter((f) => !f.section || !sectionKeys.has(f.section));

  return (
    <div className={`designer${readOnly ? " ro" : ""}`}>
      {def.sections.map((s, i) => {
        const fields = def.fields.filter((f) => f.section === s.key);
        const tables = def.tables.filter((t) => t.section === s.key);
        const signs = def.signatures.filter((g) => g.section === s.key);
        const isOpen = open === s.key;
        return (
          <section key={s.key} className="ds-section">
            <header className="ds-head" onClick={() => setOpen(isOpen ? null : s.key)}>
              <span className="ds-num">{i + 1}.0</span>
              <b>{s.title}</b>
              {s.repeatable && <span className="tag t-n">Repeats</span>}
              {s.visibleWhen && <span className="tag t-n">Shown when {s.visibleWhen.field} {s.visibleWhen.operator} {s.visibleWhen.value}</span>}
              <span className="ds-count">{fields.length} field{fields.length === 1 ? "" : "s"}{tables.length ? ` · ${tables.length} table${tables.length === 1 ? "" : "s"}` : ""}{signs.length ? ` · ${signs.length} signature${signs.length === 1 ? "" : "s"}` : ""}</span>
              {!readOnly && <span className="ds-tools" onClick={(e) => e.stopPropagation()}>
                <button className="mini" title="Move up" onClick={() => set({ sections: move(def.sections, i, -1) })}>↑</button>
                <button className="mini" title="Move down" onClick={() => set({ sections: move(def.sections, i, 1) })}>↓</button>
                <button className="mini danger" onClick={() => removeSection(s)}>Remove</button>
              </span>}
            </header>
            {isOpen && !readOnly && (
              <div className="ds-props">
                <label>Section title<input value={s.title} onChange={(e) => putSection(i, { ...s, title: e.target.value })} /></label>
                <label>Columns<select value={s.columns ?? 2} onChange={(e) => putSection(i, { ...s, columns: Number(e.target.value) })}>{[1, 2, 3, 4].map((n) => <option key={n}>{n}</option>)}</select></label>
                <label className="span2">Instructions <small>optional, shown under the title</small><textarea rows={2} value={s.instructions ?? ""} onChange={(e) => putSection(i, { ...s, instructions: e.target.value || null })} /></label>
                <label className="inline-check"><input type="checkbox" checked={!!s.repeatable} onChange={(e) => putSection(i, { ...s, repeatable: e.target.checked, repeatLabel: e.target.checked ? s.repeatLabel ?? "Entry" : null })} /> People can repeat this section</label>
                <CondEdit label="Show this section only when" value={s.visibleWhen ?? null} def={def} onChange={(c) => putSection(i, { ...s, visibleWhen: c })} />
              </div>
            )}
            {s.instructions && <p className="ds-instr">{s.instructions}</p>}
            <div className="ds-items">
              {fields.map((f) => <FieldEdit key={f.key} f={f} def={def} open={open === f.key} readOnly={readOnly} onOpen={() => setOpen(open === f.key ? null : f.key)}
                onChange={(n) => putField(f.key, n)} onMove={(by) => moveField(f.key, by)} onRemove={() => set({ fields: def.fields.filter((x) => x.key !== f.key) })} />)}
              {tables.map((t) => <TableEdit key={t.key} t={t} open={open === t.key} readOnly={readOnly} onOpen={() => setOpen(open === t.key ? null : t.key)}
                onChange={(n) => putTable(t.key, n)} onRemove={() => set({ tables: def.tables.filter((x) => x.key !== t.key) })} />)}
              {signs.map((g) => <SignEdit key={g.key} g={g} open={open === g.key} readOnly={readOnly} onOpen={() => setOpen(open === g.key ? null : g.key)}
                onChange={(n) => putSign(g.key, n)} onRemove={() => set({ signatures: def.signatures.filter((x) => x.key !== g.key) })} />)}
              {!fields.length && !tables.length && !signs.length && <div className="muted small">Nothing in this section yet.</div>}
            </div>
            {!readOnly && <div className="ds-add">
              <button className="mini" onClick={() => addField(s.key)}>+ Field</button>
              <button className="mini" onClick={() => addTable(s.key)}>+ Table</button>
              <button className="mini" onClick={() => addField(s.key, "instruction")}>+ Instruction</button>
              <button className="mini" onClick={() => addSignature(s.key)}>+ Signature line</button>
            </div>}
          </section>
        );
      })}
      {loose.length > 0 && <div className="error">{loose.length} field(s) aren't in a section: {loose.map((f) => f.label).join(", ")}. Put them in a section before saving.</div>}
      {!readOnly && <button className="btn" onClick={addSection}>+ Add section</button>}
    </div>
  );
}

function CondEdit({ label, value, def, onChange }: { label: string; value: Cond | null; def: FormDef; onChange: (c: Cond | null) => void }) {
  const fields = def.fields.filter((f) => f.type !== "instruction" && f.type !== "calc");
  return (
    <div className="cond-edit span2">
      <span className="small muted">{label}</span>
      <select value={value?.field ?? ""} onChange={(e) => onChange(e.target.value ? { field: e.target.value, operator: value?.operator ?? "equals", value: value?.value ?? "" } : null)}>
        <option value="">Always shown</option>
        {fields.map((f) => <option key={f.key} value={f.key}>{f.label}</option>)}
      </select>
      {value && <>
        <select value={value.operator} onChange={(e) => onChange({ ...value, operator: e.target.value })}>{OPERATORS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        {value.operator !== "isEmpty" && value.operator !== "isNotEmpty" && <input value={value.value ?? ""} placeholder="value (e.g. true, fail, Major)" onChange={(e) => onChange({ ...value, value: e.target.value })} />}
      </>}
    </div>
  );
}

function FieldEdit({ f, def, open, readOnly, onOpen, onChange, onMove, onRemove }: { f: FieldDef; def: FormDef; open: boolean; readOnly?: boolean; onOpen: () => void; onChange: (f: FieldDef) => void; onMove: (by: number) => void; onRemove: () => void }) {
  const num = ["number", "integer", "measurement", "currency", "percent", "calc"].includes(f.type);
  return (
    <div className={`ds-item${open ? " open" : ""}`}>
      <div className="ds-row" onClick={onOpen}>
        <span className="ds-type">{typeLabel(f.type)}</span>
        <span className="ds-label">{f.type === "instruction" ? <i>{f.help}</i> : f.label}{f.required && <b className="req"> *</b>}</span>
        {f.formula && <code className="ds-formula">= {f.formula}</code>}
        {f.visibleWhen && <span className="tag t-n">when {f.visibleWhen.field}</span>}
        {!readOnly && <span className="ds-tools" onClick={(e) => e.stopPropagation()}>
          <button className="mini" onClick={() => onMove(-1)}>↑</button><button className="mini" onClick={() => onMove(1)}>↓</button>
          <button className="mini danger" onClick={onRemove}>Remove</button>
        </span>}
      </div>
      {open && !readOnly && (
        <div className="ds-props">
          {f.type !== "instruction" && <label>Label<input value={f.label} onChange={(e) => onChange({ ...f, label: e.target.value })} /></label>}
          <label>Type<select value={f.type} onChange={(e) => onChange({ ...f, type: e.target.value, options: needsOptions(e.target.value) ? f.options ?? ["Option 1"] : null, formula: e.target.value === "calc" ? f.formula ?? "" : null })}>
            {FIELD_TYPES.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
          {f.type !== "instruction" && f.type !== "calc" && <label className="inline-check"><input type="checkbox" checked={!!f.required} onChange={(e) => onChange({ ...f, required: e.target.checked })} /> Required</label>}
          {f.type !== "instruction" && <label>Width <small>of 12</small><input type="number" min={1} max={12} value={f.width ?? ""} onChange={(e) => onChange({ ...f, width: e.target.value ? Number(e.target.value) : null })} /></label>}
          {needsOptions(f.type) && <label className="span2">Choices <small>one per line</small><textarea rows={3} value={(f.options ?? []).join("\n")} onChange={(e) => onChange({ ...f, options: lines(e.target.value) })} /></label>}
          {f.type === "calc" && <label className="span2">Formula <small>use field keys, e.g. length * width, or IF(result &gt; 10, "FAIL", "PASS")</small><input className="mono" value={f.formula ?? ""} onChange={(e) => onChange({ ...f, formula: e.target.value })} /></label>}
          {num && <>
            <label>Minimum<input type="number" value={f.min ?? ""} onChange={(e) => onChange({ ...f, min: e.target.value === "" ? null : Number(e.target.value) })} /></label>
            <label>Maximum<input type="number" value={f.max ?? ""} onChange={(e) => onChange({ ...f, max: e.target.value === "" ? null : Number(e.target.value) })} /></label>
            <label>Unit<input value={f.unit ?? ""} onChange={(e) => onChange({ ...f, unit: e.target.value || null })} /></label>
            <label>Decimals<input type="number" min={0} max={10} value={f.decimals ?? ""} onChange={(e) => onChange({ ...f, decimals: e.target.value === "" ? null : Number(e.target.value) })} /></label>
          </>}
          <label className="span2">{f.type === "instruction" ? "Instruction text" : "Help text"}<textarea rows={2} value={f.help ?? ""} onChange={(e) => onChange({ ...f, help: e.target.value || null })} /></label>
          {f.type !== "instruction" && <label>Fill from <small>when a record starts from a part, drawing or work order</small>
            <select value={f.prefill ?? ""} onChange={(e) => onChange({ ...f, prefill: e.target.value || null })}>
              <option value="">Nothing (person types it)</option>
              {PREFILL.map(([k, l]) => <option key={k} value={k}>{l}</option>)}
              {f.prefill && !PREFILL.some(([k]) => k === f.prefill) && <option value={f.prefill}>{f.prefill} (not filled in TORQ'D)</option>}
            </select></label>}
          <div className="small muted span2">Key: <span className="mono">{f.key}</span> (used in formulas)</div>
          {f.type !== "instruction" && <CondEdit label="Show this field only when" value={f.visibleWhen ?? null} def={def} onChange={(c) => onChange({ ...f, visibleWhen: c })} />}
        </div>
      )}
    </div>
  );
}

/** What TORQ'D can fill in when a record starts from a part, a drawing or a work order. */
export const PREFILL: [string, string][] = [
  ["part.number", "Part number"], ["part.description", "Part description"], ["part.upc", "Part UPC"], ["part.customer", "Part customer"], ["part.productLine", "Part product line"],
  ["part.drawingNumber", "Part's drawing number"], ["drawing.number", "Drawing number"], ["drawing.title", "Drawing title"], ["drawing.rev", "Drawing current revision"],
  ["wo.number", "Work order number"], ["wo.title", "Work order title"], ["wo.type", "Work order type"],
  ["assembly.oreillyPn", "Assembly: O'Reilly PN"], ["assembly.napaPn", "Assembly: NAPA PN"], ["assembly.napaCaPn", "Assembly: NAPA CA PN"], ["assembly.nissanPn", "Assembly: Nissan PN"],
  ["assembly.napaUsPn", "Assembly: NAPA US PN"], ["assembly.sensenNumber", "Assembly: Sensen #"], ["assembly.jinboPn", "Assembly: Jinbo Part #"],
  ["assembly.topNutPn", "Assembly: Top Nut PN / Size"], ["assembly.springPn", "Assembly: Coil Spring PN"],
  ["assembly.springSeatPn", "Assembly: Spring Seat PN"], ["assembly.springRestPn", "Assembly: Spring Rest #"], ["assembly.topMountPn", "Assembly: Top Mount PN"],
];

function TableEdit({ t, open, readOnly, onOpen, onChange, onRemove }: { t: TableDef; open: boolean; readOnly?: boolean; onOpen: () => void; onChange: (t: TableDef) => void; onRemove: () => void }) {
  const putCol = (i: number, c: FieldDef) => onChange({ ...t, columns: t.columns.map((x, k) => (k === i ? c : x)) });
  const taken = new Set(t.columns.map((c) => c.key));
  return (
    <div className={`ds-item table${open ? " open" : ""}`}>
      <div className="ds-row" onClick={onOpen}>
        <span className="ds-type">Table</span>
        <span className="ds-label">{t.title}</span>
        <span className="ds-cols">{t.columns.map((c) => c.label).join(" · ")}</span>
        {!readOnly && <span className="ds-tools" onClick={(e) => e.stopPropagation()}><button className="mini danger" onClick={onRemove}>Remove</button></span>}
      </div>
      {open && !readOnly && (
        <div className="ds-props">
          <label>Table title<input value={t.title} onChange={(e) => onChange({ ...t, title: e.target.value })} /></label>
          <label>Rows to start with<input type="number" min={0} max={200} value={t.minRows ?? 0} onChange={(e) => onChange({ ...t, minRows: Number(e.target.value) || 0 })} /></label>
          <label className="span2">Fixed rows <small>one label per line, for a checklist; leave blank to let people add rows</small><textarea rows={3} value={(t.fixedRows ?? []).join("\n")} onChange={(e) => onChange({ ...t, fixedRows: lines(e.target.value).length ? lines(e.target.value) : null })} /></label>
          <div className="span2 col-list">
            <div className="small muted">Columns</div>
            {t.columns.map((c, i) => (
              <div key={c.key} className="col-row">
                <input value={c.label} onChange={(e) => putCol(i, { ...c, label: e.target.value })} />
                <select value={c.type} onChange={(e) => putCol(i, { ...c, type: e.target.value, options: needsOptions(e.target.value) ? c.options ?? ["Option 1"] : null, formula: e.target.value === "calc" ? c.formula ?? "" : null })}>
                  {FIELD_TYPES.filter(([k]) => !["instruction", "attachment", "photo"].includes(k)).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
                {needsOptions(c.type) && <input placeholder="choices, separated by ;" value={(c.options ?? []).join("; ")} onChange={(e) => putCol(i, { ...c, options: e.target.value.split(";").map((x) => x.trim()).filter(Boolean) })} />}
                {c.type === "calc" && <input className="mono" placeholder="formula" value={c.formula ?? ""} onChange={(e) => putCol(i, { ...c, formula: e.target.value })} />}
                <label className="inline-check"><input type="checkbox" checked={!!c.required} onChange={(e) => putCol(i, { ...c, required: e.target.checked })} /> Required</label>
                <label className="inline-check"><input type="checkbox" checked={!!t.totals?.some((x) => x.column === c.key)} onChange={(e) => onChange({ ...t, totals: e.target.checked ? [...(t.totals ?? []), { column: c.key, function: "sum" }] : (t.totals ?? []).filter((x) => x.column !== c.key) })} /> Total</label>
                <span className="mono small muted">{c.key}</span>
                <button className="mini" onClick={() => onChange({ ...t, columns: move(t.columns, i, -1) })}>←</button>
                <button className="mini" onClick={() => onChange({ ...t, columns: move(t.columns, i, 1) })}>→</button>
                <button className="mini danger" disabled={t.columns.length === 1} onClick={() => onChange({ ...t, columns: t.columns.filter((_, k) => k !== i), totals: (t.totals ?? []).filter((x) => x.column !== c.key) })}>×</button>
              </div>
            ))}
            <button className="mini" onClick={() => onChange({ ...t, columns: [...t.columns, { key: newKey("Column", taken, "c"), label: "Column", type: "text" }] })}>+ Column</button>
          </div>
          <div className="small muted span2">Key: <span className="mono">{t.key}</span> (columns can be used in formulas as {t.key}.column)</div>
        </div>
      )}
    </div>
  );
}

function SignEdit({ g, open, readOnly, onOpen, onChange, onRemove }: { g: SignatureDef; open: boolean; readOnly?: boolean; onOpen: () => void; onChange: (g: SignatureDef) => void; onRemove: () => void }) {
  return (
    <div className={`ds-item sign${open ? " open" : ""}`}>
      <div className="ds-row" onClick={onOpen}>
        <span className="ds-type">Signature</span>
        <span className="ds-label">{g.label}{g.required !== false && <b className="req"> *</b>}</span>
        <span className="ds-cols">“{g.meaning}”</span>
        {!readOnly && <span className="ds-tools" onClick={(e) => e.stopPropagation()}><button className="mini danger" onClick={onRemove}>Remove</button></span>}
      </div>
      {open && !readOnly && (
        <div className="ds-props">
          <label>Label<input value={g.label} onChange={(e) => onChange({ ...g, label: e.target.value })} /></label>
          <label>Role<select value={g.role} onChange={(e) => onChange({ ...g, role: e.target.value })}>{SIGN_ROLES.map((r) => <option key={r}>{r}</option>)}</select></label>
          <label className="span2">Meaning <small>stored with the signature</small><input value={g.meaning} onChange={(e) => onChange({ ...g, meaning: e.target.value })} /></label>
          <label className="inline-check"><input type="checkbox" checked={g.required !== false} onChange={(e) => onChange({ ...g, required: e.target.checked })} /> Needed before the record is signed off</label>
        </div>
      )}
    </div>
  );
}
