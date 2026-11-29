# Chargeback rules (carried over from Sequfloh, built in Phase 6)

These are the rules the existing Sequfloh chargeback reports use. TORQ'D keeps them as they are.

## What a report covers
- One work order (number typed by the user, or linked to a work order in the app), or
- several linked work orders (each can be left out), or
- a period: day, week, month or custom range, filtered by work order type, sub-type, product family, site or project.
- Projects: every work order created under a project can be linked into one report.

## Hours and people
- Total man hours = crew and day-worker hours + registered people's clocked hours.
- Crew labor hours for a session = worked time (start to stop, minus paused time) x crew size.
- Paused time is never counted.
- Personnel = the number of people who logged time. Dates run from the first to the last logged time.
- Hours, personnel and dates are re-totalled from the linked work orders each time the report is saved.
- If time on a linked work order changes after the report is saved, the report is flagged "Time changed, regenerate".

## Money
- Labor cost = total hours x hourly rate, rounded to cents. If either is blank, labor cost stays blank (never guessed).
- Parts cost = sum of quantity x unit cost for each part replaced (a part with no unit cost adds nothing).
- Other cost = sum of the other cost lines.
- Total = labor cost + parts cost + other cost. When there is no labor cost and no other cost, the total stays blank.
- Inventory stays in the ERP; part lines on a chargeback are typed, not pulled from stock.

## Report fields
Supplier, supplier reference, work order number, part number and description, task description, result, quantity
inspected, quantity bad, total personnel, total hours (crew hours, registered people hours), date from and to, hourly rate,
discovery method, supplier part number, lot or date codes, root cause, corrective action, parts replaced, other cost lines,
notes, created by.

## Sections the user can tick for the PDF, Excel file and screen
On by default: chargeback details, job, part details, task description, result and quantities, total personnel and man
hours, linked work orders, parts replaced, findings, supplier root cause, corrective action requested, worker time summary,
crew time sessions, man hours by technician, notes, chargeback summary (rate and costs), sign-off and signatures.

Off by default: detailed time log, attachments, photos and evidence, and the period summaries (total hours, hours by type,
by sub-type, by product family, by person, work order counts, good and bad quantities, chargeback totals, pause and hold
time, detail of every work order, charts).

## Permissions
Viewing, creating and editing, and deleting chargeback reports are separate permissions that Admin grants.
