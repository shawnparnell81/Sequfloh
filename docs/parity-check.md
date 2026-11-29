# Function parity check

Run 11/29/2026 03:53 AM (local time) against http://localhost:5080, signed in as a local Admin test account, with fake data only.
Made by `tools/parity-check/parity_check.py`; it creates its own "Parity check" records and removes them afterwards.

**86 passed, 0 failed, 14 checked on screen, 0 not built.**

| Record | Action | Result | Detail |
| --- | --- | --- | --- |
| Work orders | New | pass | TW-0011 |
| Work orders | Open | pass | TW-0011 |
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
| Work orders | Duplicate | pass | TW-0012 |
| Work orders | Cancel order | pass | cancelled (time stays counted) |
| Work orders | Delete (greyed out once time is logged) | pass | refused: the order has time logged |
| Work orders | Delete | pass | deleted |
| Work orders | Export CSV | pass | 2531 bytes |
| Work orders | Export Excel | pass | 8078 bytes |
| Work orders | Include sign-off (optional) | pass | True |
| Work orders | Print traveler, Scan traveler | screen | Traveler print view /view/wo/:id with barcode; scan bar opens the order |
| Work orders | Open drawing or form full screen in a new window | screen | Full-window views under /view/; check by hand in the browser |
| Repair orders | Add parts list lines | pass | TR-0010 |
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
| Drawings | New drawing folder | pass | folder made, 2 drawings imported |
| Drawings | Move to folder | pass | 2 moved; numbers, revisions and file names unchanged |
| Drawings | Delete all (preview, type the count) | pass | preview 2 drawings / 2 revisions; wrong count refused; deleted 2 |
| Work instructions and documents | List | pass | 0 WIs |
| Work instructions and documents | New, Edit, Revise, Submit, Approve, Reject, Archive, Restore, Print, Export, Delete | screen | WI record; check by hand |
| Work instructions and documents | Sign approval (password, typed name, meaning) | pass | wrong password refused; signed "Test Admin" · Approved for release · Rev A |
| Forms | Library and filled copies | pass | 6 blanks, 5 filled |
| Forms | Assign per product line | pass | 5 assignments |
| Forms | Fill, Save, Copy to reuse, Submit, Sign-off, Print, Edit, Cancel, Delete, Import and export packages | screen | Forms station; check by hand |
| Files and folders | New folder | pass | Parity check 035306 folder |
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
| Files and folders | Share (expiring link) | pass | opened without signing in ('parity share'); turned off, then refused |
| Files and folders | Archive, Restore | pass | archived (left out of the folder), listed under Archived, restored |
| Time | Start | pass | clock running |
| Time | Stop | pass | stopped |
| Time | Add past time | pass | 1.00 h |
| Time | Edit | pass | 2.00 h |
| Time | Correction request | pass | requested |
| Time | Approve | pass | approved |
| Time | Export | pass | ﻿Person,Work order,Project,Activity,Started (UTC),Ended (UTC),Hours,Source,Note |
| Time | Delete | pass | deleted |
| Time | Reject | screen | Same correction queue as Approve; check by hand |
| Projects and chargebacks | New | pass | Parity check 035306 project |
| Projects and chargebacks | Edit | pass | saved |
| Projects and chargebacks | Add WOs | pass | 1 order added |
| Projects and chargebacks | Export Excel | pass | 10294 bytes |
| Projects and chargebacks | Build report / Export Excel | pass | 8390 bytes |
| Projects and chargebacks | Print, Export PDF, Delete | screen | Chargeback record and print view; check by hand |
| Reports | Run (saved reports) | pass | 3 saved reports |
| Reports | Export Excel | pass | 11336 bytes |
| Reports | Print, Export PDF | screen | Report print view /view/report/:id |
| Reports | New report for the check | pass | Parity check 035306 report |
| Reports | Export CSV | pass | 2091 bytes, 58 lines |
| Reports | Share (expiring link) | pass | read-only view opened without signing in (Parity check 035306 report); Excel 14308 bytes; link turned off |
| Reports | Schedule | pass | Monthly on day 1 at 7:00 AM; run now saved Monthly report 2 - Parity check 035306 report.csv (Saved here. Email isn't set up, so nothing was sent.) |
| Messages | Send, Attach | pass | sent with a file |
| Messages | Edit | pass | edited |
| Messages | React | pass | 👍 |
| Messages | Delete | pass | deleted |
| Messages | Download | screen | Attachment chip in the thread |
| Admin | Add user (Admin sets the first password) | pass | parity.b88aed@example.test |
| Admin | Edit and Disable users | pass | disabled |
| Admin | Assign roles | pass | same save as above |
| Admin | Invite by email | pass | invite for parity.035310@example.test (email not set up, link to copy); accepted with their own password; link then refused |
| Admin | Turn WO types on and off | pass | off, then on again |
| Admin | Turn the audit trail on and off | pass | switched and put back |
| Every form and record | Open, Edit, Save, Cancel, Print, Delete, Download, Export (Excel, CSV, PDF) | screen | The shared record bar on every record; check by hand |
