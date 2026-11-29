# Company format policy: the starting rule set for the form builder

Source, read-only: QualGuard IQ production data (the 2026-11-26 database backup kept on the box, plus a read-only download of each file from the R2 bucket; every file matched its stored SHA-256). Nothing in QualGuard was changed.

- **The folder Shawn named:** Folders module → `ISO Compliance Documents / 02_Procedures` (subfolders `Procedures`, `Test_Methods`, `Work_Instructions`, `External`): 37 files (35 PDF, 2 DOCX).
- **Also read, because the procedures point to it:** `POL-GEN-001 - Document Hierarchy and Naming Policy - Rev E.pdf` (folder `01_Quality_Manual`, dated 7/17/2026, approved by Maxwell Tollefson). PRO-GEN-001 §4.1 says the full lists of types and subjects are in POL-GEN-001, so that is where they come from below. **This looks like the official policy document Shawn was asked for.**
- The backup is from 2026-11-26. Anything changed in QualGuard after that isn't reflected here.

Everything below is quoted or counted from those files. Where the files disagree with each other, both are shown. Nothing is added.

## 1. Document number (ID)

- **Format:** `TYPE - SUBJECT - NUMBER`, written `TYPE-SUBJECT-NNN`, e.g. `PRO-GEN-001`, `WIN-DEV-005`, `FRM-VAL-011` (PRO-GEN-001 §4.1, POL-GEN-001 §4.1).
- **Number:** three digits in every ID seen (68 distinct IDs referenced across the files).
- **Approved types (POL-GEN-001 §4.2):** BOM Bill of Materials · ECR Engineering Change Request · FRM Blank Forms (Fillable Excel) · LST Lists / Registers · POL Policy · PRO Procedure · QM Quality Manual · RSK Risk Analysis · SPEC Standard / Specification · SUP Supplier Documentation · TMP Template (Word Documents) · TRP Test Report · TST Test Method · WIN Work Instruction.
  - The policy calls these "3-letter" prefixes, but QM (2 letters) and SPEC (4 letters) are on the list. Shown as written.
- **Approved subjects (POL-GEN-001 §4.3):** CAR, CSA, DEV, DIM, ECR, ENG, EQP, FUL, GEN, INJ, NCR, NCW, PRO, RPN, SNS, SPR, TRN, TRP, TST, VAL, VIS, WIN.
- **Completed records** (filled-out TRPs, NCRs, CARs, VALs, ECRs) don't use template numbering (POL-GEN-001 §4.4.3):
  `Prefix-[Year]-[Sequence] - [Part number and application/position if relevant] - [Type of work done / part if relevant]`
  e.g. `TRP-2026-001 - 12345 Front Left – CSA Development Document`, `CAR-2026-014 - 98765 - Seal Leakage`, `NCR-2026-042 - 55555 Rear Right - Missing Hardware`.
- **FRM → TRP:** "Once an FRM is filled out with real data, signed, and saved, it becomes a TRP." Validation sheets "should have a pass or fail condition baked into the sheet" (POL-GEN-001 §4.4).

## 2. File name

- **Pattern in use:** `TYPE-SUBJECT-NNN - Title - Rev X.ext`, e.g. `PRO-GEN-001 - Control of Documents - Rev B.pdf`.
- **How closely the 36 controlled files follow it:** 24 match exactly. The 12 that don't:
  - extra `.doc` left in the name: `PRO-DEV-002 … Rev A.doc.pdf`, `WIN-TST-007 … Rev C.doc.pdf`, `WIN-TST-009 … Rev C.doc.doc.pdf`
  - missing space before `- Rev`: `WIN-TST-001 … Calibration- Rev C.pdf`, `WIN-TST-011 …`, `WIN-TST-012 …`
  - no `- Rev X`: `WIN-TST-014 - Fuel Pump Dimensional and Performance Testing.pdf`, `WIN-TST-018-34BW5083_43BW5084_Top_Mount_Inspection.pdf`
  - hyphen instead of ` - ` after the ID: `WIN-TST-015-Photo_WMS Process.pdf`, `WIN-TST-016- Ktool … Rev A.pdf`, `WIN-TST-017-43GM1000PS CSA Spacer Inspection-Rev A.pdf`
  - (`External/OR Product Alert Expectations and Work Flow.pdf` is an outside document with no ID.)
- **Revision:** a capital letter, incremented A → B → C (PRO-GEN-001 §4.5). Revisions seen: A, B, C.

## 3. Header block (every page)

From the rendered pages and the Word template text inside WIN-TST-012/013 (`TMP-WIN-001`):

1. `Page X of Y`, top right (X and Y bold). In the Word files it is a PAGE / NUMPAGES field, right-aligned. All 34 controlled PDFs have it at the top of page 1.
2. `ID: Title` line in bold, e.g. `PRO-GEN-001: Control of Documents` (the WIN files open with this too).
3. Metadata line with bold labels, separated by ` | `:
   `Document ID: PRO-GEN-005 | Rev: A | Title: Internal Audits | Date: 7/13/2026 | Approved By: Maxwell Tollefson`
   - 33 PDFs and both Word files label it `Document ID:`. PRO-GEN-001 uses `ID:`.
   - The header repeats on every page.
   - Required content, per PRO-GEN-001 §4.2: "Title, ID, Revision, Date, and Page Number (Page X of Y)".
4. A horizontal rule under the header on page 1 (PRO-GEN-001).
- **Date format:** `M/D/YYYY` in 29 headers, `M/D/YY` in 5. Both appear; the policy doesn't say which.
- **Approved By:** a person's name (Maxwell Tollefson in 30, Shawn Parnell in 4).
- **Logo:** none. No images on page 1 of the files checked.
- **Header mistakes seen:** PRO-DEV-002's header still says `PRO-DEV-001 … Fuel Pump Development`. WIN-TST-012/013 still carry the template's own header (`TMP-WIN-001 … Work Instruction Template`) and the title `WORK INSTRUCTION: [INSERT TITLE HERE]`.

## 4. Title line under the header

Bold, all caps, by type: `STANDARD OPERATING PROCEDURE: …` (6), `WORK INSTRUCTION: …` (17), `TEST METHOD: …` (3), `POLICY: …` (POL-GEN-001). In the Word template it is Arial 20 pt bold.

## 5. Sections

- Headings are bold, numbered `N.0 TITLE` in capitals, with sub-steps numbered `4.1`, `4.2` … (PRO-GEN-001 §4.2: "Headings: Bold and Numbered").
- **Procedures (required by PRO-GEN-001 §4.2):** Header · 1.0 Purpose · 2.0 Scope · 3.0 Responsibilities · 4.0 Procedure · 5.0 Related Documents · 6.0 Revision History.
  - In use: 4 PRO files follow that exactly. 6 use 1.0 Purpose · 2.0 Scope · 3.0 Responsibilities · 4.0 Definitions · 5.0 Procedure · 6.0 Records · 7.0 References · 8.0 Revision History. The other 2 vary.
- **Work instructions (most common, 7 files):** 1.0 Purpose · 2.0 Scope · 3.0 Safety & PPE · 4.0 Tools & Materials · 5.0 Procedure · (6.0) · 7.0 Troubleshooting / References · 8.0 Revision History. The rest vary.
- **Test methods:** all 3 differ; each has 1.0 Purpose and 2.0 Scope.
- **Revision history** is in all 36 controlled files, as a table `Rev | Date | Description of Change | Authorized By`.

## 6. Fonts and page

- **Policy:** "Font: Arial or Calibri, Size 11 or 12." (PRO-GEN-001 §4.2).
- **In use:** Arial in every PDF. Aptos also shows up in 29 (Word 365's default font, mostly in empty or spacing runs). Courier New / Symbol for bullets, Segoe UI Emoji in 13, Times New Roman in 5. In the Word files the body is Arial 11.
- **Page:** US Letter (8.5 × 11 in), 1 in margins (Word files). All made with Microsoft Word for Microsoft 365.

## 7. Footer

None. No text repeats at the bottom of pages in any file. Page numbering lives in the header.

## 8. Controlled and uncontrolled copies (PRO-GEN-001 §4.4–4.6)

- Masters are kept in `00_Master_Source_Files` (locked to the Engineering/Quality Managers, the VP of Engineering and IT). Approved PDFs go in the read-only folders.
- A printed copy is "Uncontrolled" unless it's stamped in red "CONTROLLED COPY".
- When a new revision is issued, the old file moves to `99_Archive`. In QualGuard that folder is named `99_Obsolete_Archive`.
- Approval is a signature or initials on the master, or an entry in the Master Document List `LST-GEN-001` with the manager's approval date.

## 9. Folder hierarchy (ISO Compliance Documents, top two levels in QualGuard)

`00_Master_Source_Files` (Source_Monthly_Reports, Source_Presentations, Source_SOPs, Source_Specs) · `01_Quality_Manual` · `02_Procedures` (External, Procedures, Test_Methods, Work_Instructions) · `03_Blank_Forms_Templates` (External, Filled forms, Released Forms) · `04_Engineering_Standards` (Coil Spring Drawings, Customer Supplied, External, Internal) · `05_Equipment_Records` · `06_Test_Data_Projects` · `07_Quality_Logs` · `08_Personnel_Files` · `09_Management_System` · `10_Supplier_Evaluation` · `11_Facility_Records` · `12_Engineering_Logs` · `99_Obsolete_Archive`.

Where each type lives, as seen: PRO → 02_Procedures/Procedures · TST → 02_Procedures/Test_Methods · WIN → 02_Procedures/Work_Instructions · POL, LST → 01_Quality_Manual · TMP → 03_Blank_Forms_Templates.

## 10. What the form builder will enforce (Admin can edit every rule)

The starting values are in `format-policy.rules.json`. Admin can change any of them, and a form that breaks a rule can't be saved:

1. The ID matches `TYPE-SUBJECT-NNN`, with TYPE and SUBJECT taken from the Admin lists above.
2. The file name matches `ID - Title - Rev X.ext`, and the ID and Rev in the name match the header.
3. The header block has Page X of Y, the title line, and `Document ID: … | Rev: … | Title: … | Date: MM/DD/YYYY | Approved By: …`.
4. Fonts are Arial or Calibri, 11 or 12 pt (titles excepted, as in the template).
5. The six required sections (1.0 Purpose, 2.0 Scope, 3.0 Responsibilities, 4.0 Procedure, 5.0 Related Documents, 6.0 Revision History) are present, ending with a Revision History table (Rev · Date · Description of Change · Authorized By).
6. Completed records use `Prefix-Year-Sequence - part/position - work`.

## Decisions (Shawn Parnell, 11/28/2026)

These override the "in use" notes above wherever they differ:

1. **Date format: `MM/DD/YYYY`** (two-digit month, two-digit day, four-digit year, e.g. `07/17/2026`). **Decided by Shawn (11/28/2026): this is the one date format everywhere in TORQ'D** — screens, reports, prints, PDF views, Excel and CSV exports — always zero-padded, e.g. `11/28/2026` (times as `11/28/2026 8:30 PM`). Only display and output use it; stored values are unchanged. It comes from one shared formatter: `web/src/lib/dates.ts` and `server/Torqd.Api/Services/DateFormats.cs`. Note: POL-GEN-001 Rev E itself shows `7/17/2026` in its header and `6/17/26` in its revision history, so it doesn't meet this either.
2. **Header label: `Document ID:`**, which is what POL-GEN-001 Rev E uses:
   `Document ID: POL-GEN-001 | Rev: E | Title: Document Hierarchy and Naming Policy | Date: 7/17/2026 | Approved By: Maxwell Tollefson`. That's ` | ` (space, bar, space) between fields and `Page X of Y` at top right. POL-GEN-001's title line above the metadata is `POL-GEN-001 – Document Hierarchy and Naming Policy` (ID, en dash, title).
3. **Sections: the list POL-GEN-001 follows and PRO-GEN-001 §4.2 requires** ("all Procedures shall follow this structure"): Header · 1.0 Purpose · 2.0 Scope · 3.0 Responsibilities · 4.0 Procedure · 5.0 Related Documents · 6.0 Revision History. POL-GEN-001 Rev E uses exactly these six (its 4.0 is titled "Procedure (Policy Details)").
   - The policy gives no separate list for work instructions or test methods, so per this decision the same six apply to every controlled document.
4. Nothing in QualGuard is renamed or edited. The list below is for Shawn to decide on.

## 11. Procedures in 02_Procedures that don't match POL-GEN-001

Checked against the decisions above, using the notes already taken (no new scan). Section lists come from text extraction, which can miss a heading, so the section column says which layout a file uses, not which heading is missing. `External/OR Product Alert Expectations and Work Flow.pdf` is an outside document and isn't checked.

**Date not MM/DD/YYYY.** Only WIN-TST-015, 016, 017 and 018 match (10/19/2026, 10/20/2026, 10/19/2026, 10/25/2026).
- Two-digit year: PRO-GEN-003 (7/17/26), PRO-GEN-004 (7/14/26), TST-DIM-001 (2/12/26), TST-GEN-001 (7/15/26), TST-SPR-001 (2/12/26).
- Single-digit month or day: all the others, e.g. PRO-GEN-001 (6/17/2026), WIN-TST-014 (10/1/2026). WIN-TST-012/013 show only the template's date (2/4/2026).

**Header label or separators.**
- PRO-GEN-001: label is `ID:`, not `Document ID:`.
- WIN-TST-017: the header has no proper ID or Rev field (`Document ID: WIN-TST-017-43GM1000PS CSA Spacer Inspection- | Title:`).
- WIN-TST-015, WIN-TST-016: no `|` between the ID and `Rev:`.
- No space before `|` (`TST-DIM-001| Rev`): TST-DIM-001, TST-GEN-001, TST-SPR-001, WIN-GEN-001, WIN-GEN-002, WIN-SPR-001, WIN-TST-001, 002, 003, 004, 008, 009, 010, 011, 014.
- Title line: none uses POL-GEN-001's `ID – Title`. Most PRO-GEN, PRO-NCR, PRO-RPN, TST and several WIN-TST files use `ID: Title`. PRO-DEV, PRO-VAL, WIN-GEN, WIN-SPR and WIN-TST-007, 009 and 014–018 start straight at the `Document ID` line.

**Sections not the six-section list.** WIN-TST-007 matches. PRO-GEN-001, 002, 003, 004 match.
- PRO-DEV-001, PRO-DEV-002, PRO-GEN-005, PRO-VAL-001, 002, 003: eight sections (adds 4.0 Definitions, 6.0 Records, 7.0 References; Revision History is 8.0).
- PRO-NCR-001: adds 6.0 Training (Revision History is 7.0).
- PRO-RPN-001: Revision History numbered 8.0 after 5.0.
- TST-DIM-001, TST-GEN-001, TST-SPR-001: their own test-method layouts (Equipment & Reagents, Acceptance Criteria, Reporting…).
- Every other WIN file (WIN-GEN-001, 002, WIN-SPR-001, WIN-TST-001 to 006 and 008 to 018): the work-instruction layout (Safety & PPE, Tools & Materials, Troubleshooting / References…) or its own sections. WIN-TST-017 starts at 6.0.

**File name not `ID - Title - Rev X.ext`.**
- Extra `.doc`: PRO-DEV-002 (`.doc.pdf`), WIN-TST-007 (`.doc.pdf`), WIN-TST-009 (`.doc.doc.pdf`).
- No space before `- Rev`: WIN-TST-001, WIN-TST-011, WIN-TST-012.
- No `- Rev X`: WIN-TST-014, WIN-TST-018 (WIN-TST-018 also uses underscores).
- Hyphen instead of ` - ` after the ID: WIN-TST-015, WIN-TST-016 (also no `-` before `Rev A`), WIN-TST-017 (also `-Rev A`).

**Header mistakes.**
- PRO-DEV-002: header says `PRO-DEV-001 … Fuel Pump Development`.
- PRO-VAL-002 (GDI Validation) and PRO-VAL-003 (Fuel Injector Validation): header title says `Fuel Pump Validation`.
- WIN-TST-001: ID typed `Win-TST-001`.
- WIN-TST-009: header Rev B, file name Rev C.
- WIN-TST-010: ID typed `WIN- TST-010`; header title `Breaker Calibration Methods` (file: Beaker).
- WIN-TST-012, WIN-TST-013: still the template's header (`TMP-WIN-001 … Work Instruction Template`) and title `WORK INSTRUCTION: [INSERT TITLE HERE]`.
- WIN-TST-014: header ID `TMP-WIN-014`.
- WIN-TST-017: see header label above.
- Header title differs from the file name: PRO-GEN-002 (Control of Quality and Technical Records / Control of Records), WIN-TST-004 (adds "& Benchmarking"), WIN-TST-005 (Electronic Shock/Strut Testing & Benchmarking / Electronic Shock Performance Testing), WIN-TST-008 (adds "& Testing"), WIN-TST-016 (KATOOL / Ktool).
