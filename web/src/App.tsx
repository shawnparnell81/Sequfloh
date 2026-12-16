import { lazy, Suspense } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { BUILD } from "./lib/api";
import { TabsProvider } from "./lib/tabsContext";
import { stations } from "./lib/stations";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { Setup } from "./pages/Setup";
import { ChangePassword } from "./pages/ChangePassword";
import { Station } from "./pages/Station";
import { Loading } from "./components/Skeleton";
import { PrintStamp } from "./components/PrintStamp";
import { workbookView } from "./lib/printStamp";

// Each page loads the first time it is opened, so the first visit downloads only the shell.
// After a deploy the old build's page files are gone; reload once so the tab picks up the current build.
function reloadOnFail<T>(load: Promise<T>): Promise<T> {
  return load.catch((e) => {
    const key = `torqd-page-reload-${BUILD}`;
    if (sessionStorage.getItem(key)) throw e;
    sessionStorage.setItem(key, "1");
    location.reload();
    return new Promise<T>(() => {});
  });
}
const CapaHome = lazy(() => reloadOnFail(import("./pages/qms/Capa")).then((m) => ({ default: m.CapaHome })));
const CapaRecord = lazy(() => reloadOnFail(import("./pages/qms/Capa")).then((m) => ({ default: m.CapaRecord })));
const ComplaintsHome = lazy(() => reloadOnFail(import("./pages/qms/Complaints")).then((m) => ({ default: m.ComplaintsHome })));
const ComplaintRecord = lazy(() => reloadOnFail(import("./pages/qms/Complaints")).then((m) => ({ default: m.ComplaintRecord })));
const SuppliersHome = lazy(() => reloadOnFail(import("./pages/qms/Suppliers")).then((m) => ({ default: m.SuppliersHome })));
const SupplierRecord = lazy(() => reloadOnFail(import("./pages/qms/Suppliers")).then((m) => ({ default: m.SupplierRecord })));
const ScarsHome = lazy(() => reloadOnFail(import("./pages/qms/Suppliers")).then((m) => ({ default: m.ScarsHome })));
const ScarRecord = lazy(() => reloadOnFail(import("./pages/qms/Suppliers")).then((m) => ({ default: m.ScarRecord })));
const ApqpHome = lazy(() => reloadOnFail(import("./pages/qms/Planning")).then((m) => ({ default: m.ApqpHome })));
const ApqpRecord = lazy(() => reloadOnFail(import("./pages/qms/Planning")).then((m) => ({ default: m.ApqpRecord })));
const PpapHome = lazy(() => reloadOnFail(import("./pages/qms/Planning")).then((m) => ({ default: m.PpapHome })));
const PpapRecord = lazy(() => reloadOnFail(import("./pages/qms/Planning")).then((m) => ({ default: m.PpapRecord })));
const PfmeaHome = lazy(() => reloadOnFail(import("./pages/qms/PlanningDocs")).then((m) => ({ default: m.PfmeaHome })));
const PfmeaRecord = lazy(() => reloadOnFail(import("./pages/qms/PlanningDocs")).then((m) => ({ default: m.PfmeaRecord })));
const ControlPlansHome = lazy(() => reloadOnFail(import("./pages/qms/PlanningDocs")).then((m) => ({ default: m.ControlPlansHome })));
const ControlPlanRecord = lazy(() => reloadOnFail(import("./pages/qms/PlanningDocs")).then((m) => ({ default: m.ControlPlanRecord })));
const AdminHome = lazy(() => reloadOnFail(import("./pages/admin/AdminFrame")).then((m) => ({ default: m.AdminHome })));
const Users = lazy(() => reloadOnFail(import("./pages/admin/Users")).then((m) => ({ default: m.Users })));
const UserRecord = lazy(() => reloadOnFail(import("./pages/admin/UserRecord")).then((m) => ({ default: m.UserRecord })));
const Roles = lazy(() => reloadOnFail(import("./pages/admin/Roles")).then((m) => ({ default: m.Roles })));
const RoleRecord = lazy(() => reloadOnFail(import("./pages/admin/RoleRecord")).then((m) => ({ default: m.RoleRecord })));
const Audit = lazy(() => reloadOnFail(import("./pages/admin/Audit")).then((m) => ({ default: m.Audit })));
const Explorer = lazy(() => reloadOnFail(import("./pages/files/Explorer")).then((m) => ({ default: m.Explorer })));
const FileRecord = lazy(() => reloadOnFail(import("./pages/files/FileRecord")).then((m) => ({ default: m.FileRecord })));
const DrawingRevisionView = lazy(() => reloadOnFail(import("./pages/files/Editor")).then((m) => ({ default: m.DrawingRevisionView })));
const Editor = lazy(() => reloadOnFail(import("./pages/files/Editor")).then((m) => ({ default: m.Editor })));
const WiRevisionView = lazy(() => reloadOnFail(import("./pages/files/Editor")).then((m) => ({ default: m.WiRevisionView })));
const WiView = lazy(() => reloadOnFail(import("./pages/files/Editor")).then((m) => ({ default: m.WiView })));
const PartMaster = lazy(() => reloadOnFail(import("./pages/eng/PartMaster")).then((m) => ({ default: m.PartMaster })));
const PartRecord = lazy(() => reloadOnFail(import("./pages/eng/PartRecord")).then((m) => ({ default: m.PartRecord })));
const Drawings = lazy(() => reloadOnFail(import("./pages/eng/Drawings")).then((m) => ({ default: m.Drawings })));
const DrawingRecord = lazy(() => reloadOnFail(import("./pages/eng/DrawingRecord")).then((m) => ({ default: m.DrawingRecord })));
const History = lazy(() => reloadOnFail(import("./pages/eng/History")).then((m) => ({ default: m.History })));
const WorkInstructions = lazy(() => reloadOnFail(import("./pages/eng/WorkInstructions")).then((m) => ({ default: m.WorkInstructions })));
const WiRecord = lazy(() => reloadOnFail(import("./pages/eng/WiRecord")).then((m) => ({ default: m.WiRecord })));
const Procedures = lazy(() => reloadOnFail(import("./pages/eng/Procedures")).then((m) => ({ default: m.Procedures })));
const ProcedureFile = lazy(() => reloadOnFail(import("./pages/eng/Procedures")).then((m) => ({ default: m.ProcedureFile })));
const Calibration = lazy(() => reloadOnFail(import("./pages/eng/EngWorkbook")).then((m) => ({ default: m.Calibration })));
const MasterDocuments = lazy(() => reloadOnFail(import("./pages/eng/EngWorkbook")).then((m) => ({ default: m.MasterDocuments })));
const ProductLines = lazy(() => reloadOnFail(import("./pages/eng/ProductLines")).then((m) => ({ default: m.ProductLines })));
const MyDayHome = lazy(() => reloadOnFail(import("./pages/home/MyDayHome")).then((m) => ({ default: m.MyDayHome })));
const QualityDashboard = lazy(() => reloadOnFail(import("./pages/quality/QualityDashboard")).then((m) => ({ default: m.QualityDashboard })));
const ShopFloor = lazy(() => reloadOnFail(import("./pages/floor/ShopFloor")).then((m) => ({ default: m.ShopFloor })));
const WorkOrders = lazy(() => reloadOnFail(import("./pages/wo/WorkOrders")).then((m) => ({ default: m.WorkOrders })));
const NewWorkOrder = lazy(() => reloadOnFail(import("./pages/wo/NewWorkOrder")).then((m) => ({ default: m.NewWorkOrder })));
const WoRecord = lazy(() => reloadOnFail(import("./pages/wo/WoRecord")).then((m) => ({ default: m.WoRecord })));
const Time = lazy(() => reloadOnFail(import("./pages/time/Time")).then((m) => ({ default: m.Time })));
const Inspections = lazy(() => reloadOnFail(import("./pages/inspections/Inspections")).then((m) => ({ default: m.Inspections })));
const InspectionRecord = lazy(() => reloadOnFail(import("./pages/inspections/InspectionRecord")).then((m) => ({ default: m.InspectionRecord })));
const InspectionHome = lazy(() => reloadOnFail(import("./pages/modules/WorkHomes")).then((m) => ({ default: m.InspectionHome })));
const RepairHome = lazy(() => reloadOnFail(import("./pages/modules/WorkHomes")).then((m) => ({ default: m.RepairHome })));
const RepairProfilePage = lazy(() => reloadOnFail(import("./pages/modules/WorkHomes")).then((m) => ({ default: m.RepairProfilePage })));
const FaiHome = lazy(() => reloadOnFail(import("./pages/modules/WorkHomes")).then((m) => ({ default: m.FaiHome })));
const NcrHome = lazy(() => reloadOnFail(import("./pages/modules/Records")).then((m) => ({ default: m.NcrHome })));
const EightDHome = lazy(() => reloadOnFail(import("./pages/qms/Capa")).then((m) => ({ default: m.EightDHome })));
const AuditsHome = lazy(() => reloadOnFail(import("./pages/modules/Audits")).then((m) => ({ default: m.AuditsHome })));
const NcrRecord = lazy(() => reloadOnFail(import("./pages/modules/Records")).then((m) => ({ default: m.NcrRecord })));
const DevelopmentHome = lazy(() => reloadOnFail(import("./pages/modules/Records")).then((m) => ({ default: m.DevelopmentHome })));
const DevelopmentRecord = lazy(() => reloadOnFail(import("./pages/modules/Records")).then((m) => ({ default: m.DevelopmentRecord })));
const Sites = lazy(() => reloadOnFail(import("./pages/admin/Sites")).then((m) => ({ default: m.Sites })));
const WoTypes = lazy(() => reloadOnFail(import("./pages/admin/WoTypes")).then((m) => ({ default: m.WoTypes })));
const Customers = lazy(() => reloadOnFail(import("./pages/admin/Customers")).then((m) => ({ default: m.Customers })));
const Brands = lazy(() => reloadOnFail(import("./pages/admin/Brands")).then((m) => ({ default: m.Brands })));
const FullBlank = lazy(() => reloadOnFail(import("./pages/view/FullView")).then((m) => ({ default: m.FullBlank })));
const FullDrawing = lazy(() => reloadOnFail(import("./pages/view/FullView")).then((m) => ({ default: m.FullDrawing })));
const FullFilled = lazy(() => reloadOnFail(import("./pages/view/FullView")).then((m) => ({ default: m.FullFilled })));
const FullFormStart = lazy(() => reloadOnFail(import("./pages/view/FullView")).then((m) => ({ default: m.FullFormStart })));
const FullWi = lazy(() => reloadOnFail(import("./pages/view/FullView")).then((m) => ({ default: m.FullWi })));
const FullWoFile = lazy(() => reloadOnFail(import("./pages/view/FullView")).then((m) => ({ default: m.FullWoFile })));
const FormsLibrary = lazy(() => reloadOnFail(import("./pages/forms/FormsLibrary")).then((m) => ({ default: m.FormsLibrary })));
const FormRecord = lazy(() => reloadOnFail(import("./pages/forms/FormRecord")).then((m) => ({ default: m.FormRecord })));
const FilledForms = lazy(() => reloadOnFail(import("./pages/forms/FilledForms")).then((m) => ({ default: m.FilledForms })));
const FilledRecord = lazy(() => reloadOnFail(import("./pages/forms/FilledRecord")).then((m) => ({ default: m.FilledRecord })));
const Assignments = lazy(() => reloadOnFail(import("./pages/forms/Assignments")).then((m) => ({ default: m.Assignments })));
const BuiltForms = lazy(() => reloadOnFail(import("./pages/forms/BuiltForms")).then((m) => ({ default: m.BuiltForms })));
const BuiltDesign = lazy(() => reloadOnFail(import("./pages/forms/BuiltDesign")).then((m) => ({ default: m.BuiltDesign })));
const BuiltLibrary = lazy(() => reloadOnFail(import("./pages/forms/BuiltLibrary")).then((m) => ({ default: m.BuiltLibrary })));
const BuiltEntry = lazy(() => reloadOnFail(import("./pages/forms/BuiltEntry")).then((m) => ({ default: m.BuiltEntry })));
const BuiltRecords = lazy(() => reloadOnFail(import("./pages/forms/BuiltRecords")).then((m) => ({ default: m.BuiltRecords })));
const MySettings = lazy(() => reloadOnFail(import("./pages/MySettings")).then((m) => ({ default: m.MySettings })));
const SignInSettings = lazy(() => reloadOnFail(import("./pages/admin/SignInSettings")).then((m) => ({ default: m.SignInSettings })));
const ImportsSettings = lazy(() => reloadOnFail(import("./pages/admin/ImportsSettings")).then((m) => ({ default: m.ImportsSettings })));
const NetSuiteAdmin = lazy(() => reloadOnFail(import("./pages/admin/NetSuite")).then((m) => ({ default: m.NetSuiteAdmin })));
const XDriveSync = lazy(() => reloadOnFail(import("./pages/admin/XDriveSync")).then((m) => ({ default: m.XDriveSync })));
const CompanySettings = lazy(() => reloadOnFail(import("./pages/admin/CompanySettings")).then((m) => ({ default: m.CompanySettings })));
const AppSettings = lazy(() => reloadOnFail(import("./pages/admin/AppSettings")).then((m) => ({ default: m.AppSettings })));
const DropdownLists = lazy(() => reloadOnFail(import("./pages/admin/DropdownLists")).then((m) => ({ default: m.DropdownLists })));
const DocumentSettings = lazy(() => reloadOnFail(import("./pages/admin/DocumentSettings")).then((m) => ({ default: m.DocumentSettings })));
const Traveler = lazy(() => reloadOnFail(import("./pages/view/Traveler")).then((m) => ({ default: m.Traveler })));
const Travelers = lazy(() => reloadOnFail(import("./pages/view/Traveler")).then((m) => ({ default: m.Travelers })));
const Projects = lazy(() => reloadOnFail(import("./pages/projects/Projects")).then((m) => ({ default: m.Projects })));
const NewProject = lazy(() => reloadOnFail(import("./pages/projects/ProjectRecord")).then((m) => ({ default: m.NewProject })));
const ProjectRecord = lazy(() => reloadOnFail(import("./pages/projects/ProjectRecord")).then((m) => ({ default: m.ProjectRecord })));
const Reports = lazy(() => reloadOnFail(import("./pages/reports/Reports")).then((m) => ({ default: m.Reports })));
const ChargebackRecord = lazy(() => reloadOnFail(import("./pages/reports/ChargebackRecord")).then((m) => ({ default: m.ChargebackRecord })));
const ChargebackPrint = lazy(() => reloadOnFail(import("./pages/view/ChargebackPrint")).then((m) => ({ default: m.ChargebackPrint })));
const SavedReports = lazy(() => reloadOnFail(import("./pages/reports/SavedReports")).then((m) => ({ default: m.SavedReports })));
const ReportRecord = lazy(() => reloadOnFail(import("./pages/reports/ReportRecord")).then((m) => ({ default: m.ReportRecord })));
const MonthlyQualityList = lazy(() => reloadOnFail(import("./pages/reports/MonthlyQuality")).then((m) => ({ default: m.MonthlyQualityList })));
const MonthlyQualityRecord = lazy(() => reloadOnFail(import("./pages/reports/MonthlyQuality")).then((m) => ({ default: m.MonthlyQualityRecord })));
const ReportPrint = lazy(() => reloadOnFail(import("./pages/view/ReportPrint")).then((m) => ({ default: m.ReportPrint })));
const InvitePage = lazy(() => reloadOnFail(import("./pages/public/PublicPages")).then((m) => ({ default: m.InvitePage })));
const SharePage = lazy(() => reloadOnFail(import("./pages/public/PublicPages")).then((m) => ({ default: m.SharePage })));
const Messages = lazy(() => reloadOnFail(import("./pages/messages/Messages")).then((m) => ({ default: m.Messages })));

const TvBoard = lazy(() => reloadOnFail(import("./pages/floor/TvBoard")).then((m) => ({ default: m.TvBoard })));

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
      <>
      {!workbookView(location.pathname) && <PrintStamp />}
      <Suspense fallback={<div className="boot" />}>
      <Routes>
        {can("wo.view") && <Route path="/view/wo/:id/drawing" element={<FullDrawing />} />}
        {can("wo.view") && <Route path="/view/wo/:id/wi" element={<FullWi />} />}
        {can("wo.view") && <Route path="/view/wo/:id/form" element={<FullFormStart />} />}
        {can("wo.view") && <Route path="/view/wo/:id/traveler" element={<Traveler />} />}
        {can("wo.view") && <Route path="/view/wo/travelers" element={<Travelers />} />}
        {can("wo.view") && <Route path="/view/wo-file/:fid" element={<FullWoFile />} />}
        {can("forms.view") && <Route path="/view/form/:id" element={<FullBlank />} />}
        {can("forms.view") && <Route path="/view/filled/:id" element={<FullFilled />} />}
        {can("chargebacks.view") && <Route path="/view/chargeback/:id" element={<ChargebackPrint />} />}
        {can("reports.view") && <Route path="/view/report/:id" element={<ReportPrint />} />}
        <Route path="*" element={<div className="fv-msg">You don't have access to this, or it doesn't exist.</div>} />
      </Routes>
      </Suspense>
      </>
    );
  }

  // Shop floor TV: big cards, no menus.
  if (location.pathname === "/tv" && can("wo.view")) {
    return <Suspense fallback={<div className="boot" />}><TvBoard /></Suspense>;
  }

  return (
    <TabsProvider key={state.me.id} userId={state.me.id}>
      <Shell>
        <Suspense fallback={<section className="content"><Loading /></section>}>
        <Routes>
          {stations.filter((s) => s.phase).map((s) => <Route key={s.path} path={s.path} element={<Station station={s} />} />)}
          <Route path="/" element={can("wo.view") ? <ShopFloor /> : <section className="content"><div className="empty-board">You don't have access to the Shop Floor yet. An Admin can grant it.</div></section>} />
          {can("wo.view") && <Route path="/work-orders" element={<WorkOrders />} />}
          {can("wo.create") && <Route path="/work-orders/new" element={<NewWorkOrder />} />}
          {can("wo.view") && <Route path="/work-orders/:id" element={<WoRecord />} />}
          <Route path="/my-day" element={<MyDayHome />} />
          <Route path="/time" element={<Time />} />
          {can("inspections.view") && <Route path="/inspections" element={<Inspections />} />}
          {can("inspections.view") && <Route path="/inspections/:id" element={<InspectionRecord />} />}
          {can("inspections.view") && <Route path="/m/inspection" element={<InspectionHome />} />}
          {can("wo.view") && <Route path="/m/repair" element={<RepairHome />} />}
          {can("wo.view") && <Route path="/m/repair/:partId" element={<RepairProfilePage />} />}
          <Route path="/quality" element={can("ncr.view") || can("inspections.view") || can("wo.view") ? <QualityDashboard /> : <NoAccess name="the Quality Dashboard" />} />
          <Route path="/m/ncr" element={can("ncr.view") ? <NcrHome /> : <NoAccess name="NCR" />} />
          <Route path="/m/ncr/8d" element={can("ncr.view") ? <EightDHome /> : <NoAccess name="8D" />} />
          <Route path="/m/ncr/:id" element={can("ncr.view") ? <NcrRecord /> : <NoAccess name="NCR" />} />
          <Route path="/m/audits" element={can("forms.view") || can("forms.fill") || can("forms.manage") ? <AuditsHome /> : <NoAccess name="Audits" />} />
          <Route path="/m/capa" element={can("capa.view") ? <CapaHome /> : <NoAccess name="CAPA" />} />
          <Route path="/m/capa/:id" element={can("capa.view") ? <CapaRecord /> : <NoAccess name="CAPA" />} />
          <Route path="/m/complaints" element={can("complaints.view") ? <ComplaintsHome /> : <NoAccess name="Complaints" />} />
          <Route path="/m/complaints/:id" element={can("complaints.view") ? <ComplaintRecord /> : <NoAccess name="Complaints" />} />
          <Route path="/m/suppliers" element={can("suppliers.view") ? <SuppliersHome /> : <NoAccess name="Suppliers" />} />
          <Route path="/m/suppliers/:id" element={can("suppliers.view") ? <SupplierRecord /> : <NoAccess name="Suppliers" />} />
          <Route path="/m/scars" element={can("suppliers.view") ? <ScarsHome /> : <NoAccess name="SCARs" />} />
          <Route path="/m/apqp" element={can("planning.view") ? <ApqpHome /> : <NoAccess name="APQP" />} />
          <Route path="/m/apqp/:id" element={can("planning.view") ? <ApqpRecord /> : <NoAccess name="APQP" />} />
          <Route path="/m/ppap" element={can("planning.view") ? <PpapHome /> : <NoAccess name="PPAP" />} />
          <Route path="/m/ppap/:id" element={can("planning.view") ? <PpapRecord /> : <NoAccess name="PPAP" />} />
          <Route path="/m/pfmea" element={can("planning.view") ? <PfmeaHome /> : <NoAccess name="PFMEA" />} />
          <Route path="/m/pfmea/:id" element={can("planning.view") ? <PfmeaRecord /> : <NoAccess name="PFMEA" />} />
          <Route path="/m/control-plans" element={can("planning.view") ? <ControlPlansHome /> : <NoAccess name="Control plans" />} />
          <Route path="/m/control-plans/:id" element={can("planning.view") ? <ControlPlanRecord /> : <NoAccess name="Control plans" />} />
          <Route path="/m/scars/:id" element={can("suppliers.view") ? <ScarRecord /> : <NoAccess name="SCARs" />} />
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
          <Route path="/me/settings" element={<MySettings />} />
          {can("admin.signin") && <Route path="/admin/sign-in" element={<SignInSettings />} />}
          {can("settings.manage") && <Route path="/admin/documents" element={<DocumentSettings />} />}
          {can("settings.manage") && <Route path="/admin/imports" element={<ImportsSettings />} />}
          {can("settings.manage") && <Route path="/admin/xdrive-sync" element={<XDriveSync />} />}
          {(can("settings.manage") || can("roles.manage")) && <Route path="/admin/netsuite" element={<NetSuiteAdmin />} />}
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
