import type { ReactNode } from "react";
import type { WoDetail, WoDrawing } from "../../lib/wo";

type Step = { label: string; done: boolean; hint: string; button: string; run?: () => void };

/**
 * "What do I do next?" for an open FAI order: the part and drawing in large type, the four steps, and one button for the current one.
 * It only reads what the order already knows and calls the same actions as the rest of the page.
 */
export function FaiSteps({ w, drawing, mine, onClockOn, onResume, onOpenForm, onOpenDrawing, onClose }: {
  w: WoDetail; drawing: WoDrawing | null; mine: boolean;
  onClockOn?: () => void; onResume?: () => void; onOpenForm: () => void; onOpenDrawing: (d: WoDrawing) => void; onClose?: () => void;
}) {
  // Until the form is started, the person looking needs to be the one clocked on, so their name goes in "Inspected By".
  const clocked = w.filledForm ? w.time.length > 0 : mine;
  const saved = (w.filledForm?.version ?? 0) > 1;
  const steps: Step[] = [
    { label: "Clock on", done: clocked, hint: "Clock on first so your name goes in “Inspected By”.", button: "Clock on job", run: onClockOn },
    {
      label: "Start the form", done: !!w.filledForm,
      hint: w.validationForm ? "Part number and drawing number are filled in for you." : "No validation form is linked. Edit the order to pick one.",
      button: "Open validation form", run: w.validationForm ? onOpenForm : undefined,
    },
    { label: "Save the filled form", done: saved, hint: "Fill in your results and save, or upload the filled copy. Then save it to Files.", button: "Open filled form", run: onOpenForm },
    { label: "Close with result", done: false, hint: "Record Pass or Fail to close the order.", button: "Close order", run: onClose },
  ];
  const current = steps.findIndex((s) => !s.done);
  const step = steps[current];
  const onHold = w.status === "On hold";

  const fact = (label: string, value: ReactNode, sub?: string) => <div className="fai-fact"><small>{label}</small><b className="mono">{value}</b>{sub && <span>{sub}</span>}</div>;

  return (
    <section className="fai-guide no-print" aria-label="Next step">
      <div className="fai-facts">
        {fact("Part number", w.partNumber ?? "Not entered", w.partDescription ?? undefined)}
        {fact("Drawing number", drawing?.number ?? "None linked", drawing?.revision ? `Rev ${drawing.revision}` : undefined)}
        {drawing?.revisionId && <button type="button" className="btn" onClick={() => onOpenDrawing(drawing)}>Open drawing ↗</button>}
      </div>
      <ol className="fai-track">
        {steps.map((s, i) => <li key={s.label} className={s.done ? "done" : i === current ? "now" : ""} aria-current={i === current ? "step" : undefined}><i>{s.done ? "✓" : i + 1}</i>{s.label}</li>)}
      </ol>
      <div className="fai-next">
        <p>{onHold ? "This order is on hold. Resume it to carry on." : step.hint}</p>
        {onHold ? onResume && <button type="button" className="btn primary big" onClick={onResume}>Resume</button>
          : step.run && <button type="button" className="btn primary big" onClick={step.run}>{step.button}</button>}
      </div>
    </section>
  );
}
