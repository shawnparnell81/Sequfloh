namespace Torqd.Api.Domain;

/// <summary>
/// The catalog of capabilities the system can check. Roles are data: an Admin
/// creates them and picks which of these capabilities each role carries.
/// </summary>
public static class Permissions
{
    public const string UsersView = "users.view";
    public const string UsersManage = "users.manage";
    public const string UsersDelete = "users.delete";
    public const string RolesManage = "roles.manage";
    public const string AuditManage = "audit.manage";
    public const string SignInSettings = "admin.signin";
    public const string SettingsManage = "settings.manage";
    public const string FilesView = "files.view";
    public const string FilesUpload = "files.upload";
    public const string FilesEdit = "files.edit";
    public const string FilesDelete = "files.delete";
    public const string FilesRelease = "files.release";
    public const string EngView = "engineering.view";
    public const string LinesManage = "lines.manage";
    public const string PartsEdit = "parts.edit";
    public const string PartsDelete = "parts.delete";
    public const string PartsLink = "parts.link";
    public const string DrawingsAdd = "drawings.add";
    public const string DrawingsEdit = "drawings.edit";
    public const string DrawingsRevise = "drawings.revise";
    public const string DrawingsDelete = "drawings.delete";
    public const string WiEdit = "wi.edit";
    public const string WiApprove = "wi.approve";
    public const string WiDelete = "wi.delete";
    /// <summary>Approve a saved edit in a document area that has approval turned on. Admin grants this on a role; no role is hard-coded.</summary>
    public const string DocsApprove = "docs.approve";
    public const string WoView = "wo.view";
    public const string WoCreate = "wo.create";
    public const string WoEdit = "wo.edit";
    public const string WoWork = "wo.work";
    public const string WoClose = "wo.close";
    public const string WoCancel = "wo.cancel";
    public const string WoDelete = "wo.delete";
    public const string WoSignOff = "wo.signoff";
    /// <summary>Decide an FAI work order that failed at close: pass with concession or not accepted. Admin grants this on a role; no role is hard-coded.</summary>
    public const string FaiReview = "fai.review";
    public const string WoTypes = "wo.types";
    public const string TimeLog = "time.log";
    public const string InspView = "inspections.view";
    public const string InspCreate = "inspections.create";
    public const string InspManage = "inspections.manage";
    public const string InspDelete = "inspections.delete";
    public const string TimeManage = "time.manage";
    public const string FormsView = "forms.view";
    public const string FormsManage = "forms.manage";
    public const string FormsAssign = "forms.assign";
    public const string FormsFill = "forms.fill";
    /// <summary>Edit, replace or save over a filled form in Filled Forms. Everyone else can view and print it. Admin ticks it per role.</summary>
    public const string FormsFilledEdit = "forms.filled.edit";
    public const string FormsSignOff = "forms.signoff";
    public const string FormsDelete = "forms.delete";
    public const string ProjectsView = "projects.view";
    public const string ProjectsEdit = "projects.edit";
    public const string ProjectsDelete = "projects.delete";
    public const string ChargebacksView = "chargebacks.view";
    public const string ChargebacksEdit = "chargebacks.edit";
    public const string ChargebacksDelete = "chargebacks.delete";
    public const string ReportsView = "reports.view";
    public const string ReportsEdit = "reports.edit";
    public const string ReportsDelete = "reports.delete";
    public const string MessagesUse = "messages.use";
    public const string MessagesGroups = "messages.groups";
    public const string MessagesManage = "messages.manage";
    public const string DrawingsDeleteAll = "drawings.deleteall";
    public const string FilesShare = "files.share";
    public const string FilesArchive = "files.archive";
    public const string ReportsSchedule = "reports.schedule";
    public const string ReportsShare = "reports.share";
    public const string NcrView = "ncr.view";
    public const string NcrCreate = "ncr.create";
    public const string NcrEdit = "ncr.edit";
    /// <summary>Answer whether a part can be repaired, and pick the disposition. Admin grants this on a role; no role is hard-coded.</summary>
    public const string NcrDecide = "ncr.decide";
    public const string NcrDelete = "ncr.delete";
    /// <summary>Record MRB dispositions on an NCR (use as is, rework, repair, scrap, return to supplier, regrade).</summary>
    public const string NcrMrb = "ncr.mrb";
    public const string CapaView = "capa.view";
    public const string CapaEdit = "capa.edit";
    /// <summary>Verify CAPA actions and close a CAPA. Admin grants this on a role; no role is hard-coded.</summary>
    public const string CapaClose = "capa.close";
    public const string CapaDelete = "capa.delete";
    public const string ComplaintsView = "complaints.view";
    public const string ComplaintsEdit = "complaints.edit";
    public const string ComplaintsClose = "complaints.close";
    public const string ComplaintsDelete = "complaints.delete";
    public const string SuppliersView = "suppliers.view";
    public const string SuppliersEdit = "suppliers.edit";
    /// <summary>Approve, put on conditional, or disqualify a supplier.</summary>
    public const string SuppliersApprove = "suppliers.approve";
    public const string SuppliersDelete = "suppliers.delete";
    public const string ScarEdit = "scar.edit";
    public const string ScarClose = "scar.close";
    /// <summary>See the NetSuite connection status, sync log, NetSuite records and the write-back queue.</summary>
    public const string PlanningView = "planning.view";
    public const string PlanningEdit = "planning.edit";
    /// <summary>Release and obsolete PFMEAs and control plans, record PPAP decisions, complete or cancel APQP projects.</summary>
    public const string PlanningApprove = "planning.approve";
    public const string PlanningDelete = "planning.delete";
    public const string ErpView = "erp.view";
    /// <summary>Test the NetSuite connection, run syncs and queue or send write-backs. Admin grants this on a role.</summary>
    public const string ErpManage = "erp.manage";

    public record Definition(string Key, string Group, string Label, string Description);

    public static readonly IReadOnlyList<Definition> Catalog = new List<Definition>
    {
        new(UsersView, "People", "See users", "Open the user list and user records."),
        new(UsersManage, "People", "Add and edit users", "Create and invite users, change their details, roles and passwords."),
        new(UsersDelete, "People", "Delete users", "Remove a user record."),
        new(RolesManage, "People", "Manage roles and permissions", "Create, edit and delete roles and choose what each role can do."),
        new(AuditManage, "Admin", "Audit trail", "Turn the audit trail on or off and read it."),
        new(SignInSettings, "Admin", "Sign-in settings", "Set how long after leaving people's open tabs come back when they sign in again."),
        new(SettingsManage, "Admin", "System settings", "Change system-wide settings."),
        new(FilesView, "Files", "See and download files", "Browse folders, preview and download files, and export folders."),
        new(FilesUpload, "Files", "Upload and check out", "Upload files and folders, import zips, add versions, check files out and in, and create folders."),
        new(FilesEdit, "Files", "Rename and move", "Rename and move files and folders."),
        new(FilesDelete, "Files", "Delete files and folders", "Delete files, folders and everything inside them."),
        new(FilesRelease, "Files", "Release other people's check-outs", "Undo a check-out held by someone else."),
        new(FilesShare, "Files", "Share files", "Make an expiring link to one file, and turn links off early."),
        new(FilesArchive, "Files", "Archive and restore files", "Archive files (kept with every version, hidden from the Explorer and search) and restore them."),
        new(EngView, "Engineering", "See engineering", "Open the Part Master, drawings, revision history, work instructions, procedures, calibration and master documents, and download their files."),
        new(LinesManage, "Engineering", "Manage product lines and customers", "Add, rename, reorder, leave out and show product lines, and keep the customer and retailer list."),
        new(PartsEdit, "Engineering", "Add, edit and import parts", "Add parts, edit them inline, import parts files and move parts between lines."),
        new(PartsDelete, "Engineering", "Delete parts", "Delete a part, or every part in a product line."),
        new(PartsLink, "Engineering", "Link drawings to parts", "Link, change and unlink a part's drawing, and run Link drawings / Link parts."),
        new(DrawingsAdd, "Engineering", "Add and import drawings", "Add drawings one at a time or import a folder of drawing files."),
        new(DrawingsEdit, "Engineering", "Edit drawings", "Change a drawing's number, title and line, move drawings between folders, add redline markups, and check drawings out."),
        new(DrawingsRevise, "Engineering", "Revise and release drawings", "Add a revision with its file and set revisions released or superseded."),
        new(DrawingsDelete, "Engineering", "Delete drawings", "Delete a drawing with every revision and markup."),
        new(DrawingsDeleteAll, "Engineering", "Delete all drawings in a line or folder", "Delete every drawing in a product line or drawing folder at once, after typing a confirmation."),
        new(WiEdit, "Engineering", "Create and revise work instructions", "Add work instructions, revise them, submit them for approval, archive and restore."),
        new(WiApprove, "Engineering", "Approve work instructions", "Approve a work instruction in review with an electronic signature (password and typed name), or reject it."),
        new(WiDelete, "Engineering", "Delete work instructions", "Delete a work instruction with every revision."),
        new(DocsApprove, "Engineering", "Approve saved edits", "Approve a saved edit in a document area that has approval turned on (Policies and Procedures, Drawings, Work Instructions, or another area added later)."),
        new(WoView, "Work orders", "See work orders and the Shop Floor", "Open the Shop Floor board and work orders, print travelers, and open their drawings, work instructions and forms."),
        new(WoCreate, "Work orders", "Create work orders", "Make new work orders and duplicate existing ones."),
        new(WoEdit, "Work orders", "Edit work orders", "Change an order's details, parts list, links and crew, and put orders on hold or resume them."),
        new(WoWork, "Work orders", "Work orders on the floor", "Claim and join orders, clock on and off them, fill in their forms and add attachments."),
        new(WoClose, "Work orders", "Close and reopen", "Close a work order (recorded as the closer) and reopen a closed one."),
        new(WoCancel, "Work orders", "Cancel orders", "Cancel a work order with a reason."),
        new(WoDelete, "Work orders", "Delete work orders", "Delete a work order with its parts list, filled forms and time."),
        new(WoSignOff, "Work orders", "Sign off", "Sign off orders that were made with sign-off turned on."),
        new(FaiReview, "Work orders", "FAI engineering review", "Decide FAI work orders that failed at close from the FAI Engineering Review list on the Shop Floor: pass with concession (closes the order) or not accepted, each with a note."),
        new(WoTypes, "Work orders", "Manage work order types", "Add work order types, set prefixes and numbers, turn types on and off, and pick the validation forms folder."),
        new(InspView, "Inspection requests", "See inspection requests", "Open the inspection request list and each request."),
        new(InspCreate, "Inspection requests", "Make inspection requests", "Fill in a new inspection request."),
        new(InspManage, "Inspection requests", "Manage inspection requests", "Edit, assign, change status, turn a request into a work order, and delete requests."),
        new(InspDelete, "Inspection requests", "Delete inspection requests", "Delete an inspection request. A work order made from it stays."),
        new(TimeLog, "Time", "Track my time", "Clock on and off, add past time for yourself and ask for corrections."),
        new(TimeManage, "Time", "Manage everyone's time", "See everyone's time, edit and delete entries, and approve or reject corrections."),
        new(FormsView, "Forms", "See forms", "Open the forms library, blank and filled forms, and download them."),
        new(FormsManage, "Forms", "Manage blank forms", "Add blank forms, edit their details, add new versions, reorder, retire and delete them, and import or export form packages."),
        new(FormsAssign, "Forms", "Assign forms to product lines", "Choose which validation and FAI forms belong to each product line."),
        new(FormsFill, "Forms", "Fill forms", "Start filled copies, save them, copy one to reuse, and submit them."),
        new(FormsFilledEdit, "Forms", "Edit filled forms", "Edit, replace (upload a new copy) or save over a filled form in Filled Forms, and change its reference. Without it, filled forms are view and print only."),
        new(FormsSignOff, "Forms", "Sign off forms", "Sign off submitted forms, and reopen submitted or signed forms."),
        new(FormsDelete, "Forms", "Delete filled forms", "Delete a filled form and its file."),
        new(ProjectsView, "Projects", "See projects", "Open projects with their work orders, time, crew sessions and cost lines, and export them."),
        new(ProjectsEdit, "Projects", "Create and edit projects", "Make projects, edit them, add and remove work orders, enter cost lines and crew time, and close, cancel or reopen them."),
        new(ProjectsDelete, "Projects", "Delete projects", "Delete a project that has no work orders, time or reports."),
        new(ChargebacksView, "Reports", "See chargeback reports", "Open chargeback reports, print them and export them to Excel or PDF."),
        new(ChargebacksEdit, "Reports", "Create and edit chargeback reports", "Build chargeback reports, edit them, regenerate their totals, and cancel or reopen them."),
        new(ChargebacksDelete, "Reports", "Delete chargeback reports", "Delete a chargeback report."),
        new(ReportsView, "Reports", "See monthly, time and work order reports", "Open monthly, time and work order reports, print them and export them to Excel or PDF."),
        new(ReportsEdit, "Reports", "Create and edit monthly, time and work order reports", "Make these reports, change their period, filters, sections and notes, and cancel or reopen them."),
        new(ReportsDelete, "Reports", "Delete monthly, time and work order reports", "Delete a monthly, time or work order report."),
        new(ReportsSchedule, "Reports", "Schedule reports", "Set a monthly, time or work order report to run by itself and choose who gets it."),
        new(ReportsShare, "Reports", "Share reports", "Make an expiring link to one monthly, time or work order report, and turn links off early."),
        new(NcrView, "NCR", "See non-conformance records", "Open the NCR list, each record, and the needs-a-decision list."),
        new(NcrCreate, "NCR", "Make non-conformance records", "Start an NCR from the NCR page or from a rejected inspection."),
        new(NcrEdit, "NCR", "Edit non-conformance records", "Change the part, drawing, quantity, what was found, who found it, and photos. The repair decision is separate."),
        new(NcrDecide, "NCR", "Decide if a part can be repaired", "Answer yes, no, or not sure, and when the answer is no pick a disposition and type a reason. Admin grants this; no role is hard-coded."),
        new(NcrDelete, "NCR", "Delete non-conformance records", "Delete an NCR. A repair work order made from it stays."),
        new(NcrMrb, "NCR", "Record MRB dispositions", "Record how many pieces are used as is, reworked, repaired, scrapped, returned to the supplier or regraded, with the reason and any customer approval."),
        new(CapaView, "CAPA", "See CAPAs", "Open the CAPA list and CAPA records, with their 8D steps and actions."),
        new(CapaEdit, "CAPA", "Add and edit CAPAs", "Open CAPAs, fill in the 8D steps, and add and complete actions."),
        new(CapaClose, "CAPA", "Verify and close CAPAs", "Verify finished actions and close a CAPA once the root cause and effectiveness check are recorded."),
        new(CapaDelete, "CAPA", "Delete CAPAs", "Delete a CAPA and its actions."),
        new(ComplaintsView, "Complaints", "See complaints", "Open customer complaints and warranty claims."),
        new(ComplaintsEdit, "Complaints", "Add and edit complaints", "Log complaints and warranty claims, investigate them and write the response."),
        new(ComplaintsClose, "Complaints", "Close complaints", "Close a complaint after the response, or reject one that is not valid."),
        new(ComplaintsDelete, "Complaints", "Delete complaints", "Delete a complaint."),
        new(SuppliersView, "Suppliers", "See suppliers", "Open the supplier list, scorecards and SCARs."),
        new(SuppliersEdit, "Suppliers", "Add and edit suppliers", "Add suppliers, change their details, and add scorecards."),
        new(SuppliersApprove, "Suppliers", "Approve and disqualify suppliers", "Approve a supplier, put one on conditional approval, or disqualify one."),
        new(SuppliersDelete, "Suppliers", "Delete suppliers", "Delete a supplier that has no SCARs."),
        new(ScarEdit, "Suppliers", "Issue and work SCARs", "Issue supplier corrective action requests and record the supplier's answers."),
        new(ScarClose, "Suppliers", "Close SCARs", "Close a SCAR once each stage is answered and verified."),
        new(PlanningView, "Planning", "See APQP, PPAP, PFMEA and control plans", "Open APQP projects, PPAP submissions, PFMEAs and control plans."),
        new(PlanningEdit, "Planning", "Add and edit planning records", "Create and edit APQP projects, PPAP submissions, and draft PFMEAs and control plans with their lines."),
        new(PlanningApprove, "Planning", "Approve planning records", "Release or obsolete PFMEAs and control plans, record the customer's PPAP decision, and complete or cancel APQP projects."),
        new(PlanningDelete, "Planning", "Delete planning records", "Delete APQP projects, draft PPAPs, and never-released PFMEAs and control plans."),
        new(ErpView, "NetSuite", "See the NetSuite connection", "See whether NetSuite is connected, the sync log, records read from NetSuite and the write-back queue. Secrets are never shown."),
        new(ErpManage, "NetSuite", "Run NetSuite syncs", "Test the connection, pull items, vendors, customers and returns, and queue or send write-backs to NetSuite."),
        new(MessagesUse, "Messages", "Use messages", "Send and read direct messages, take part in groups you're added to, react, and send and download files."),
        new(MessagesGroups, "Messages", "Start and manage groups", "Start group conversations, rename any group you're in, and add or remove its members."),
        new(MessagesManage, "Messages", "Remove other people's messages", "Delete anyone's message in a conversation you're in (recorded in the audit trail)."),
    };

    public static readonly HashSet<string> Keys = Catalog.Select(p => p.Key).ToHashSet();

    /// <summary>
    /// Everyday QMS work. Every active signed-in user has these, on top of whatever their roles store.
    /// They stay in <see cref="Keys"/> so a role save can still accept them, and off the Roles screen.
    /// </summary>
    public static readonly HashSet<string> Standard = new(StringComparer.Ordinal)
    {
        FilesView, EngView, PartsEdit,
        WoView, WoCreate, WoEdit, WoWork, WoClose,
        InspView, InspCreate, InspManage,
        TimeLog,
        FormsView, FormsFill,
        ProjectsView, ProjectsEdit,
        ReportsView, ReportsEdit,
        NcrView, NcrCreate, NcrEdit,
        CapaView, CapaEdit,
        ComplaintsView, ComplaintsEdit,
        SuppliersView, SuppliersEdit,
        ScarEdit,
        PlanningView, PlanningEdit,
        MessagesUse, MessagesGroups,
    };

    /// <summary>
    /// Hidden on the Roles screen. A role save keeps stored rows for these keys, so the screen cannot wipe them.
    /// NetSuite is opened from Admin (settings or roles) and is no longer its own tick box.
    /// </summary>
    public static readonly HashSet<string> HiddenFromCatalog = new(Standard, StringComparer.Ordinal) { ErpView, ErpManage };
}
