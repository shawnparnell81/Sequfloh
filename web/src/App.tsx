import { lazy, Suspense } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { TabsProvider } from "./lib/tabsContext";
import { stations } from "./lib/stations";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { Setup } from "./pages/Setup";
import { ChangePassword } from "./pages/ChangePassword";
import { Station } from "./pages/Station";

// Each page loads the first time it is opened, so the first visit downloads only the shell.
const AdminHome = lazy(() => import("./pages/admin/AdminFrame").then((m) => ({ default: m.AdminHome })));
const Users = lazy(() => import("./pages/admin/Users").then((m) => ({ default: m.Users })));
const UserRecord = lazy(() => import("./pages/admin/UserRecord").then((m) => ({ default: m.UserRecord })));
const Roles = lazy(() => import("./pages/admin/Roles").then((m) => ({ default: m.Roles })));
const RoleRecord = lazy(() => import("./pages/admin/RoleRecord").then((m) => ({ default: m.RoleRecord })));
const Audit = lazy(() => import("./pages/admin/Audit").then((m) => ({ default: m.Audit })));
const Explorer = lazy(() => import("./pages/files/Explorer").then((m) => ({ default: m.Explorer })));
const FileRecord = lazy(() => import("./pages/files/FileRecord").then((m) => ({ default: m.FileRecord })));
const DrawingRevisionView = lazy(() => import("./pages/files/Editor").then((m) => ({ default: m.DrawingRevisionView })));
const Editor = lazy(() => import("./pages/files/Editor").then((m) => ({ default: m.Editor })));
const WiRevisionView = lazy(() => import("./pages/files/Editor").then((m) => ({ default: m.WiRevisionView })));
const WiView = lazy(() => import("./pages/files/Editor").then((m) => ({ default: m.WiView })));
const PartMaster = lazy(() => import("./pages/eng/PartMaster").then((m) => ({ default: m.PartMaster })));
const PartRecord = lazy(() => import("./pages/eng/PartRecord").then((m) => ({ default: m.PartRecord })));
const Drawings = lazy(() => import("./pages/eng/Drawings").then((m) => ({ default: m.Drawings })));
const DrawingRecord = lazy(() => import("./pages/eng/DrawingRecord").then((m) => ({ default: m.DrawingRecord })));
const History = lazy(() => import("./pages/eng/History").then((m) => ({ default: m.History })));
const WorkInstructions = lazy(() => import("./pages/eng/WorkInstructions").then((m) => ({ default: m.WorkInstructions })));
const WiRecord = lazy(() => import("./pages/eng/WiRecord").then((m) => ({ default: m.WiRecord })));
const Procedures = lazy(() => import("./pages/eng/Procedures").then((m) => ({ default: m.Procedures })));
const ProcedureFile = lazy(() => import("./pages/eng/Procedures").then((m) => ({ default: m.ProcedureFile })));
const Calibration = lazy(() => import("./pages/eng/EngWorkbook").then((m) => ({ default: m.Calibration })));
const MasterDocuments = lazy(() => import("./pages/eng/EngWorkbook").then((m) => ({ default: m.MasterDocuments })));
const ProductLines = lazy(() => import("./pages/eng/ProductLines").then((m) => ({ default: m.ProductLines })));
const ShopFloor = lazy(() => import("./pages/floor/ShopFloor").then((m) => ({ default: m.ShopFloor })));
const WorkOrders = lazy(() => import("./pages/wo/WorkOrders").then((m) => ({ default: m.WorkOrders })));
const NewWorkOrder = lazy(() => import("./pages/wo/NewWorkOrder").then((m) => ({ default: m.NewWorkOrder })));
const WoRecord = lazy(() => import("./pages/wo/WoRecord").then((m) => ({ default: m.WoRecord })));
const Time = lazy(() => import("./pages/time/Time").then((m) => ({ default: m.Time })));
const Inspections = lazy(() => import("./pages/inspections/Inspections").then((m) => ({ default: m.Inspections })));
const InspectionRecord = lazy(() => import("./pages/inspections/InspectionRecord").then((m) => ({ default: m.InspectionRecord })));
const InspectionHome = lazy(() => import("./pages/modules/WorkHomes").then((m) => ({ default: m.InspectionHome })));
const RepairHome = lazy(() => import("./pages/modules/WorkHomes").then((m) => ({ default: m.RepairHome })));
const RepairProfilePage = lazy(() => import("./pages/modules/WorkHomes").then((m) => ({ default: m.RepairProfilePage })));
const FaiHome = lazy(() => import("./pages/modules/WorkHomes").then((m) => ({ default: m.FaiHome })));
const NcrHome = lazy(() => import("./pages/modules/Records").then((m) => ({ default: m.NcrHome })));
const NcrRecord = lazy(() => import("./pages/modules/Records").then((m) => ({ default: m.NcrRecord })));
const DevelopmentHome = lazy(() => import("./pages/modules/Records").then((m) => ({ default: m.DevelopmentHome })));
const DevelopmentRecord = lazy(() => import("./pages/modules/Records").then((m) => ({ default: m.DevelopmentRecord })));
const Sites = lazy(() => import("./pages/admin/Sites").then((m) => ({ default: m.Sites })));
const WoTypes = lazy(() => import("./pages/admin/WoTypes").then((m) => ({ default: m.WoTypes })));
const Customers = lazy(() => import("./pages/admin/Customers").then((m) => ({ default: m.Customers })));
const Brands = lazy(() => import("./pages/admin/Brands").then((m) => ({ default: m.Brands })));
const FullBlank = lazy(() => import("./pages/view/FullView").then((m) => ({ default: m.FullBlank })));
const FullDrawing = lazy(() => import("./pages/view/FullView").then((m) => ({ default: m.FullDrawing })));
const FullFilled = lazy(() => import("./pages/view/FullView").then((m) => ({ default: m.FullFilled })));
const FullFormStart = lazy(() => import("./pages/view/FullView").then((m) => ({ default: m.FullFormStart })));
const FullWi = lazy(() => import("./pages/view/FullView").then((m) => ({ default: m.FullWi })));
const FullWoFile = lazy(() => import("./pages/view/FullView").then((m) => ({ default: m.FullWoFile })));
const FormsLibrary = lazy(() => import("./pages/forms/FormsLibrary").then((m) => ({ default: m.FormsLibrary })));
const FormRecord = lazy(() => import("./pages/forms/FormRecord").then((m) => ({ default: m.FormRecord })));
const FilledForms = lazy(() => import("./pages/forms/FilledForms").then((m) => ({ default: m.FilledForms })));
const FilledRecord = lazy(() => import("./pages/forms/FilledRecord").then((m) => ({ default: m.FilledRecord })));
const Assignments = lazy(() => import("./pages/forms/Assignments").then((m) => ({ default: m.Assignments })));
const BuiltForms = lazy(() => import("./pages/forms/BuiltForms").then((m) => ({ default: m.BuiltForms })));
const BuiltDesign = lazy(() => import("./pages/forms/BuiltDesign").then((m) => ({ default: m.BuiltDesign })));
const BuiltLibrary = lazy(() => import("./pages/forms/BuiltLibrary").then((m) => ({ default: m.BuiltLibrary })));
const BuiltEntry = lazy(() => import("./pages/forms/BuiltEntry").then((m) => ({ default: m.BuiltEntry })));
const BuiltRecords = lazy(() => import("./pages/forms/BuiltRecords").then((m) => ({ default: m.BuiltRecords })));
const SignInSettings = lazy(() => import("./pages/admin/SignInSettings").then((m) => ({ default: m.SignInSettings })));
const ImportsSettings = lazy(() => import("./pages/admin/ImportsSettings").then((m) => ({ default: m.ImportsSettings })));
const XDriveSync = lazy(() => import("./pages/admin/XDriveSync").then((m) => ({ default: m.XDriveSync })));
const CompanySettings = lazy(() => import("./pages/admin/CompanySettings").then((m) => ({ default: m.CompanySettings })));
const AppSettings = lazy(() => import("./pages/admin/AppSettings").then((m) => ({ default: m.AppSettings })));
const DropdownLists = lazy(() => import("./pages/admin/DropdownLists").then((m) => ({ default: m.DropdownLists })));
const DocumentSettings = lazy(() => import("./pages/admin/DocumentSettings").then((m) => ({ default: m.DocumentSettings })));
const Traveler = lazy(() => import("./pages/view/Traveler").then((m) => ({ default: m.Traveler })));
const Projects = lazy(() => import("./pages/projects/Projects").then((m) => ({ default: m.Projects })));
const NewProject = lazy(() => import("./pages/projects/ProjectRecord").then((m) => ({ default: m.NewProject })));
const ProjectRecord = lazy(() => import("./pages/projects/ProjectRecord").then((m) => ({ default: m.ProjectRecord })));
const Reports = lazy(() => import("./pages/reports/Reports").then((m) => ({ default: m.Reports })));
const ChargebackRecord = lazy(() => import("./pages/reports/ChargebackRecord").then((m) => ({ default: m.ChargebackRecord })));
const ChargebackPrint = lazy(() => import("./pages/view/ChargebackPrint").then((m) => ({ default: m.ChargebackPrint })));
const SavedReports = lazy(() => import("./pages/reports/SavedReports").then((m) => ({ default: m.SavedReports })));
const ReportRecord = lazy(() => import("./pages/reports/ReportRecord").then((m) => ({ default: m.ReportRecord })));
const MonthlyQualityList = lazy(() => import("./pages/reports/MonthlyQuality").then((m) => ({ default: m.MonthlyQualityList })));
const MonthlyQualityRecord = lazy(() => import("./pages/reports/MonthlyQuality").then((m) => ({ default: m.MonthlyQualityRecord })));
const ReportPrint = lazy(() => import("./pages/view/ReportPrint").then((m) => ({ default: m.ReportPrint })));
const InvitePage = lazy(() => import("./pages/public/PublicPages").then((m) => ({ default: m.InvitePage })));
const SharePage = lazy(() => import("./pages/public/PublicPages").then((m) => ({ default: m.SharePage })));
const Messages = lazy(() => import("./pages/messages/Messages").then((m) => ({ default: m.Messages })));

export function App() {
  const { state, can } = useAuth();
  const location = useLocation();
  if (state.status === "loading") return <div className="boot" />;
  // Links opened by people outside or not signed in: an invite, or one shared file or report.
  if (location.pathname.startsWith("/invite/") || location.pathname.startsWith("/share/")) {
    return <Suspense fallback={<div className="boot" />}><Routes><Route path="/invite/:token" element={<InvitePage />} /><Route path="/share/:token" element={<SharePage />} /></Routes></Suspense>;
  }
  if (state.status === "setup") return <Setup />;
  if (state.status === "signedOut") return <Login />;
  if (state.status === "signedIn" && state.me.mustChangePassword) return <ChangePassword />;

  // Full-screen windows opened from a work order: no rail, no tabs, the document fills the window.
  if (location.pathname.startsWith("/view/")) {
    return (
      <Suspense fallback={<div className="boot" />}>
      <Routes>
        {can("wo.view") && <Route path="/view/wo/:id/drawing" element={<FullDrawing />} />}
        {can("wo.view") && <Route path="/view/wo/:id/wi" element={<FullWi />} />}
        {can("wo.view") && <Route path="/view/wo/:id/form" element={<FullFormStart />} />}
        {can("wo.view") && <Route path="/view/wo/:id/traveler" element={<Traveler />} />}
        {can("wo.view") && <Route path="/view/wo-file/:fid" element={<FullWoFile />} />}
        {can("forms.view") && <Route path="/view/form/:id" element={<FullBlank />} />}
        {can("forms.view") && <Route path="/view/filled/:id" element={<FullFilled />} />}
        {can("chargebacks.view") && <Route path="/view/chargeback/:id" element={<ChargebackPrint />} />}
        {can("reports.view") && <Route path="/view/report/:id" element={<ReportPrint />} />}
        <Route path="*" element={<div className="fv-msg">You don't have access to this, or it doesn't exist.</div>} />
      </Routes>
      </Suspense>
    );
  }

  return (
    <TabsProvider key={state.me.id} userId={state.me.id}>
      <Shell>
        <Suspense fallback={<section className="content" />}>
        <Routes>
          {stations.filter((s) => s.phase).map((s) => <Route key={s.path} path={s.path} element={<Station station={s} />} />)}
          <Route path="/" element={can("wo.view") ? <ShopFloor /> : <section className="content"><div className="empty-board">You don't have access to the Shop Floor yet. An Admin can grant it.</div></section>} />
          {can("wo.view") && <Route path="/work-orders" element={<WorkOrders />} />}
          {can("wo.create") && <Route path="/work-orders/new" element={<NewWorkOrder />} />}
          {can("wo.view") && <Route path="/work-orders/:id" element={<WoRecord />} />}
          <Route path="/time" element={<Time />} />
          {can("inspections.view") && <Route path="/inspections" element={<Inspections />} />}
          {can("inspections.view") && <Route path="/inspections/:id" element={<InspectionRecord />} />}
          {can("inspections.view") && <Route path="/m/inspection" element={<InspectionHome />} />}
          {can("wo.view") && <Route path="/m/repair" element={<RepairHome />} />}
          {can("wo.view") && <Route path="/m/repair/:partId" element={<RepairProfilePage />} />}
          <Route path="/m/ncr" element={can("ncr.view") ? <NcrHome /> : <NoAccess name="NCR" />} />
          <Route path="/m/ncr/:id" element={can("ncr.view") ? <NcrRecord /> : <NoAccess name="NCR" />} />
          {can("wo.view") && <Route path="/m/fai" element={<FaiHome />} />}
          <Route path="/m/development" element={<DevelopmentHome />} />
          <Route path="/m/development/:id" element={<DevelopmentRecord />} />
          {can("projects.view") && <Route path="/projects" element={<Projects />} />}
          {can("projects.edit") && <Route path="/projects/new" element={<NewProject />} />}
          {can("projects.view") && <Route path="/projects/:id" element={<ProjectRecord />} />}
          {(can("chargebacks.view") || can("reports.view")) && <Route path="/reports" element={can("chargebacks.view") ? <Reports /> : <Navigate to="/reports/monthly" replace />} />}
          {can("reports.view") && <Route path="/reports/monthly" element={<SavedReports kind="monthly" />} />}
          {can("reports.view") && <Route path="/reports/time" element={<SavedReports kind="time" />} />}
          {can("reports.view") && <Route path="/reports/work-orders" element={<SavedReports kind="wo" />} />}
          {can("reports.view") && <Route path="/reports/quality" element={<MonthlyQualityList />} />}
          {can("reports.view") && <Route path="/reports/quality/:id" element={<MonthlyQualityRecord />} />}
          {can("reports.edit") && <Route path="/reports/r/new" element={<ReportRecord />} />}
          {can("reports.view") && <Route path="/reports/r/:id" element={<ReportRecord />} />}
          {can("messages.use") && <Route path="/messages" element={<Messages />} />}
          {can("messages.use") && <Route path="/messages/:id" element={<Messages />} />}
          {can("chargebacks.edit") && <Route path="/reports/chargebacks/new" element={<ChargebackRecord />} />}
          {can("chargebacks.view") && <Route path="/reports/chargebacks/:id" element={<ChargebackRecord />} />}
          {(can("wo.types") || can("wo.view")) && <Route path="/admin/wo-types" element={<WoTypes />} />}
          {can("lines.manage") && <Route path="/admin/customers" element={<Customers />} />}
          {can("lines.manage") && <Route path="/admin/brands" element={<Brands />} />}
          {can("admin.signin") && <Route path="/admin/sign-in" element={<SignInSettings />} />}
          {can("settings.manage") && <Route path="/admin/documents" element={<DocumentSettings />} />}
          {can("settings.manage") && <Route path="/admin/imports" element={<ImportsSettings />} />}
          {can("settings.manage") && <Route path="/admin/xdrive-sync" element={<XDriveSync />} />}
          {can("settings.manage") && <Route path="/admin/company" element={<CompanySettings />} />}
          {can("settings.manage") && <Route path="/admin/settings" element={<AppSettings />} />}
          {can("settings.manage") && <Route path="/admin/dropdowns" element={<DropdownLists />} />}
          {(can("settings.manage") || can("users.manage")) && <Route path="/admin/sites" element={<Sites />} />}
          {can("forms.view") && <Route path="/forms" element={<FormsLibrary />} />}
          {can("forms.view") && <Route path="/forms/filled" element={<FilledForms />} />}
          {can("forms.view") && <Route path="/forms/filled/:id" element={<FilledRecord />} />}
          {(can("forms.view") || can("forms.assign")) && <Route path="/forms/assign" element={<Assignments />} />}
          {(can("forms.view") || can("forms.assign")) && <Route path="/forms/assign/:folder" element={<Assignments />} />}
          {can("forms.view") && <Route path="/forms/built" element={<BuiltForms />} />}
          {can("forms.manage") && <Route path="/forms/built/library" element={<BuiltLibrary />} />}
          {can("forms.view") && <Route path="/forms/built/:id" element={<BuiltDesign />} />}
          {can("forms.view") && <Route path="/forms/records" element={<BuiltRecords />} />}
          {can("forms.view") && <Route path="/forms/records/:id" element={<BuiltEntry />} />}
          {can("forms.view") && <Route path="/forms/:id" element={<FormRecord />} />}
          {can("files.view") && <Route path="/files" element={<Explorer />} />}
          {can("files.view") && <Route path="/files/folder/:id" element={<Explorer />} />}
          {can("files.view") && <Route path="/files/file/:id" element={<FileRecord />} />}
          {(can("files.view") || can("engineering.view") || can("inspections.view")) && <Route path="/files/file/:id/edit" element={<Editor />} />}
          {can("engineering.view") && <Route path="/engineering" element={<PartMaster />} />}
          {can("engineering.view") && <Route path="/engineering/parts/:id" element={<PartRecord />} />}
          {can("engineering.view") && <Route path="/engineering/drawings" element={<Drawings />} />}
          {can("engineering.view") && <Route path="/engineering/drawings/:id" element={<DrawingRecord />} />}
          {can("engineering.view") && <Route path="/engineering/history" element={<History />} />}
          {can("engineering.view") && <Route path="/engineering/wi" element={<WorkInstructions />} />}
          {can("engineering.view") && <Route path="/engineering/wi/:id" element={<WiRecord />} />}
          {can("engineering.view") && <Route path="/engineering/wi/:id/view" element={<WiView />} />}
          {can("engineering.view") && <Route path="/engineering/wi/revisions/:rid/view" element={<WiRevisionView />} />}
          {can("engineering.view") && <Route path="/engineering/drawings/revisions/:rid/view" element={<DrawingRevisionView />} />}
          {can("engineering.view") && <Route path="/engineering/procedures" element={<Procedures />} />}
          {can("engineering.view") && <Route path="/engineering/procedures/:id" element={<ProcedureFile />} />}
          {can("engineering.view") && <Route path="/engineering/calibration" element={<Calibration />} />}
          {can("engineering.view") && <Route path="/engineering/master-documents" element={<MasterDocuments />} />}
          {(can("engineering.view") || can("lines.manage")) && <Route path="/engineering/lines" element={<ProductLines />} />}
          <Route path="/admin" element={<AdminHome />} />
          {(can("users.view") || can("users.manage")) && <Route path="/admin/users" element={<Users />} />}
          {(can("users.view") || can("users.manage")) && <Route path="/admin/users/:id" element={<UserRecord />} />}
          {can("roles.manage") && <Route path="/admin/roles" element={<Roles />} />}
          {(can("roles.manage") || can("users.view")) && <Route path="/admin/roles/:id" element={<RoleRecord />} />}
          {can("audit.manage") && <Route path="/admin/audit" element={<Audit />} />}
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
        </Suspense>
      </Shell>
    </TabsProvider>
  );
}

function NoAccess({ name }: { name: string }) {
  return <section className="content"><div className="empty-board">You don't have access to {name}. An Admin can grant it.</div></section>;
}
