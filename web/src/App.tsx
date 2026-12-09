import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { TabsProvider } from "./lib/tabsContext";
import { stations } from "./lib/stations";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { Setup } from "./pages/Setup";
import { ChangePassword } from "./pages/ChangePassword";
import { Station } from "./pages/Station";
import { AdminHome } from "./pages/admin/AdminFrame";
import { Users } from "./pages/admin/Users";
import { UserRecord } from "./pages/admin/UserRecord";
import { Roles } from "./pages/admin/Roles";
import { RoleRecord } from "./pages/admin/RoleRecord";
import { Audit } from "./pages/admin/Audit";
import { Explorer } from "./pages/files/Explorer";
import { FileRecord } from "./pages/files/FileRecord";
import { DrawingRevisionView, Editor, WiRevisionView, WiView } from "./pages/files/Editor";
import { PartMaster } from "./pages/eng/PartMaster";
import { PartRecord } from "./pages/eng/PartRecord";
import { Drawings } from "./pages/eng/Drawings";
import { DrawingRecord } from "./pages/eng/DrawingRecord";
import { History } from "./pages/eng/History";
import { WorkInstructions } from "./pages/eng/WorkInstructions";
import { WiRecord } from "./pages/eng/WiRecord";
import { Procedures, ProcedureFile } from "./pages/eng/Procedures";
import { Calibration, MasterDocuments } from "./pages/eng/EngWorkbook";
import { ProductLines } from "./pages/eng/ProductLines";
import { ShopFloor } from "./pages/floor/ShopFloor";
import { WorkOrders } from "./pages/wo/WorkOrders";
import { NewWorkOrder } from "./pages/wo/NewWorkOrder";
import { WoRecord } from "./pages/wo/WoRecord";
import { Time } from "./pages/time/Time";
import { Inspections } from "./pages/inspections/Inspections";
import { InspectionRecord } from "./pages/inspections/InspectionRecord";
import { InspectionHome, RepairHome, RepairProfilePage, FaiHome } from "./pages/modules/WorkHomes";
import { NcrHome, NcrRecord, DevelopmentHome, DevelopmentRecord } from "./pages/modules/Records";
import { Sites } from "./pages/admin/Sites";
import { WoTypes } from "./pages/admin/WoTypes";
import { Customers } from "./pages/admin/Customers";
import { Brands } from "./pages/admin/Brands";
import { FullBlank, FullDrawing, FullFilled, FullFormStart, FullWi, FullWoFile } from "./pages/view/FullView";
import { FormsLibrary } from "./pages/forms/FormsLibrary";
import { FormRecord } from "./pages/forms/FormRecord";
import { FilledForms } from "./pages/forms/FilledForms";
import { FilledRecord } from "./pages/forms/FilledRecord";
import { Assignments } from "./pages/forms/Assignments";
import { BuiltForms } from "./pages/forms/BuiltForms";
import { BuiltDesign } from "./pages/forms/BuiltDesign";
import { BuiltLibrary } from "./pages/forms/BuiltLibrary";
import { BuiltEntry } from "./pages/forms/BuiltEntry";
import { BuiltRecords } from "./pages/forms/BuiltRecords";
import { SignInSettings } from "./pages/admin/SignInSettings";
import { ImportsSettings } from "./pages/admin/ImportsSettings";
import { XDriveSync } from "./pages/admin/XDriveSync";
import { CompanySettings } from "./pages/admin/CompanySettings";
import { AppSettings } from "./pages/admin/AppSettings";
import { DropdownLists } from "./pages/admin/DropdownLists";
import { DocumentSettings } from "./pages/admin/DocumentSettings";
import { Traveler } from "./pages/view/Traveler";
import { Projects } from "./pages/projects/Projects";
import { NewProject, ProjectRecord } from "./pages/projects/ProjectRecord";
import { Reports } from "./pages/reports/Reports";
import { ChargebackRecord } from "./pages/reports/ChargebackRecord";
import { ChargebackPrint } from "./pages/view/ChargebackPrint";
import { SavedReports } from "./pages/reports/SavedReports";
import { ReportRecord } from "./pages/reports/ReportRecord";
import { MonthlyQualityList, MonthlyQualityRecord } from "./pages/reports/MonthlyQuality";
import { ReportPrint } from "./pages/view/ReportPrint";
import { InvitePage, SharePage } from "./pages/public/PublicPages";
import { Messages } from "./pages/messages/Messages";

export function App() {
  const { state, can } = useAuth();
  const location = useLocation();
  if (state.status === "loading") return <div className="boot" />;
  // Links opened by people outside or not signed in: an invite, or one shared file or report.
  if (location.pathname.startsWith("/invite/") || location.pathname.startsWith("/share/")) {
    return <Routes><Route path="/invite/:token" element={<InvitePage />} /><Route path="/share/:token" element={<SharePage />} /></Routes>;
  }
  if (state.status === "setup") return <Setup />;
  if (state.status === "signedOut") return <Login />;
  if (state.status === "signedIn" && state.me.mustChangePassword) return <ChangePassword />;

  // Full-screen windows opened from a work order: no rail, no tabs, the document fills the window.
  if (location.pathname.startsWith("/view/")) {
    return (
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
    );
  }

  return (
    <TabsProvider key={state.me.id} userId={state.me.id}>
      <Shell>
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
      </Shell>
    </TabsProvider>
  );
}

function NoAccess({ name }: { name: string }) {
  return <section className="content"><div className="empty-board">You don't have access to {name}. An Admin can grant it.</div></section>;
}
