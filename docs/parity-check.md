# Function parity check

Run 11/28/2026 11:51 PM (local time) against http://localhost:5080, signed in as a local Admin test account, with fake data only.
Made by `tools/parity-check/parity_check.py`; it creates its own "Parity check" records and removes them afterwards.

**75 passed, 0 failed, 14 checked on screen, 9 not built.**

| Record | Action | Result | Detail |
| --- | --- | --- | --- |
| Work orders | New | pass | TW-0010 |
| Work orders | Open | pass | TW-0010 |
| Work orders | Edit / Save | pass | saved |
| Work orders | Move to customer | pass | Parity Customer B |
| Work orders | Assign people | pass | added |
| Work orders | Start | pass | clock running |
| Work orders | Hold | pass | on hold |
| Work orders | Resume | pass | resumed |
| Work orders | Stop | pass | stopped |
| Work orders | Sign off | pass | signed |
| Work orders | Close | pass | closed |
| Work orders | Reopen | pass | reopened |
| Work orders | Duplicate | pass | TW-0011 |
| Work orders | Cancel order | pass | cancelled (time stays counted) |
| Work orders | Delete (greyed out once time is logged) | pass | refused: the order has time logged |
| Work orders | Delete | pass | deleted |
| Work orders | Export CSV | pass | 2374 bytes |
| Work orders | Export Excel | pass | 8014 bytes |
| Work orders | Include sign-off (optional) | pass | True |
| Work orders | Print traveler, Scan traveler | screen | Traveler print view /view/wo/:id with barcode; scan bar opens the order |
| Work orders | Open drawing or form full screen in a new window | screen | Full-window views under /view/; check by hand in the browser |
| Repair orders | Add parts list lines | pass | TR-0009 |
| Repair orders | Edit, delete and reorder lines | pass | saved in the new order |
| Repair orders | Work instruction dropdown | pass | 0 saved WIs listed |
| Repair orders | Drag to reorder | screen | Parts list rows drag in the WO record |
| FAI orders | Pick a validation form from the dropdown | pass | 3 forms listed |
| FAI orders | Drawing comes in from the part's link | screen | FAI record shows the part's linked drawing; check by hand |
| Admin | Add product lines | pass | two test lines |
| Parts | Add | pass | PARITY-P1 |
| Parts | Edit inline | pass | saved |
| Parts | Move to customer | pass | customer changed |
| Parts | Change family | pass | moved to line 2 |
| Parts | Link drawing (manual) | pass | linked |
| Parts | Change link | pass | changed |
| Parts | Unlink drawing | pass | unlinked |
| Parts | Link drawings by Drawing number (preview first) | pass | preview ran: matches, unmatched, alreadyLinked, noDrawingNumber |
| Parts | Export | pass | 6543 bytes |
| Parts | Delete | pass | deleted |
| Parts | Import parts | pass | {'saved': False, 'added': 2, 'headers': {'partNumber': 'Part number', 'description': 'Description', 'drawingNumber': 'Dr |
| Parts | Delete all per product family | pass | all parts in the line removed |
| Parts | Import by drag and drop | screen | Drop zone on the Part Master |
| Admin | Leave out and Show product lines | pass | left out |
| Drawings | View (list) | pass | 3 drawings |
| Drawings | Import folder, View, Revise, Release, Supersede, Revision history, Print, Download, Delete | screen | Drawing record and Drawings import; check by hand |
| Drawings | Move to folder | not built | Drawings aren't kept in folders in TORQ'D; they're listed by product line and number |
| Drawings | Delete all | not built | Delete is one drawing at a time |
| Work instructions and documents | List | pass | 0 WIs |
| Work instructions and documents | New, Edit, Revise, Submit, Approve, Reject, Archive, Restore, Print, Export, Delete | screen | WI record; check by hand |
| Work instructions and documents | Sign approval | not built | Approve records who and when; there's no separate e-signature step |
| Forms | Library and filled copies | pass | 6 blanks, 5 filled |
| Forms | Assign per product line | pass | 5 assignments |
| Forms | Fill, Save, Copy to reuse, Submit, Sign-off, Print, Edit, Cancel, Delete, Import and export packages | screen | Forms station; check by hand |
| Files and folders | New folder | pass | Parity check 235136 folder |
| Files and folders | Upload (exact name kept) | pass | Parity Check Notes.txt (created) |
| Files and folders | Download | pass | parity check |
| Files and folders | Rename | pass | renamed |
| Files and folders | Lock (check out) | pass |  |
| Files and folders | Unlock (undo check-out) | pass |  |
| Files and folders | New version | pass | version 2 |
| Files and folders | Delete file | pass | deleted |
| Files and folders | Export folder | pass | 22 byte zip |
| Files and folders | Import files and folders | pass | {'results': []} |
| Files and folders | Move (drag onto a folder) | screen | Explorer drag and drop |
| Files and folders | Share | not built | No outside sharing links; people open files inside TORQ'D with permissions |
| Files and folders | Archive, Restore | not built | Files are kept or deleted; there's no archive state for Explorer files |
| Time | Start | pass | clock running |
| Time | Stop | pass | stopped |
| Time | Add past time | pass | 1.00 h |
| Time | Edit | pass | 2.00 h |
| Time | Correction request | pass | requested |
| Time | Approve | pass | approved |
| Time | Export | pass | ﻿Person,Work order,Project,Activity,Started (UTC),Ended (UTC),Hours,Source,Note |
| Time | Delete | pass | deleted |
| Time | Reject | screen | Same correction queue as Approve; check by hand |
| Projects and chargebacks | New | pass | Parity check 235136 project |
| Projects and chargebacks | Edit | pass | saved |
| Projects and chargebacks | Add WOs | pass | 1 order added |
| Projects and chargebacks | Export Excel | pass | 10293 bytes |
| Projects and chargebacks | Build report / Export Excel | pass | 8390 bytes |
| Projects and chargebacks | Print, Export PDF, Delete | screen | Chargeback record and print view; check by hand |
| Reports | Run (saved reports) | pass | 3 saved reports |
| Reports | Export Excel | pass | 11262 bytes |
| Reports | Print, Export PDF | screen | Report print view /view/report/:id |
| Reports | Schedule | not built | Deferred in Phase 7 (scheduled reports) |
| Reports | Export CSV | not built | Reports export Excel; CSV export is on work orders, time and parts |
| Reports | Share | not built | No outside share links; send the PDF or Excel in Messages |
| Messages | Send, Attach | pass | sent with a file |
| Messages | Edit | pass | edited |
| Messages | React | pass | 👍 |
| Messages | Delete | pass | deleted |
| Messages | Download | screen | Attachment chip in the thread |
| Admin | Add user (Admin sets the first password) | pass | parity.f9e104@example.test |
| Admin | Edit and Disable users | pass | disabled |
| Admin | Assign roles | pass | same save as above |
| Admin | Invite by email | not built | Admin adds the person and gives them their first password; there are no invite emails yet |
| Admin | Turn WO types on and off | pass | off, then on again |
| Admin | Turn the audit trail on and off | pass | switched and put back |
| Every form and record | Open, Edit, Save, Cancel, Print, Delete, Download, Export (Excel, CSV, PDF) | screen | The shared record bar on every record; check by hand |
