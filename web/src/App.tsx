import { Navigate, Route, Routes } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { TabsProvider } from "./lib/tabsContext";
import { stations } from "./lib/stations";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { Setup } from "./pages/Setup";
import { Station } from "./pages/Station";
import { AdminHome } from "./pages/admin/AdminFrame";
import { Users } from "./pages/admin/Users";
import { UserRecord } from "./pages/admin/UserRecord";
import { Roles } from "./pages/admin/Roles";
import { RoleRecord } from "./pages/admin/RoleRecord";
import { Audit } from "./pages/admin/Audit";
import { Explorer } from "./pages/files/Explorer";
import { FileRecord } from "./pages/files/FileRecord";
import { Editor } from "./pages/files/Editor";
import { PartMaster } from "./pages/eng/PartMaster";
import { PartRecord } from "./pages/eng/PartRecord";
import { Drawings } from "./pages/eng/Drawings";
import { DrawingRecord } from "./pages/eng/DrawingRecord";
import { History } from "./pages/eng/History";
import { WorkInstructions } from "./pages/eng/WorkInstructions";
import { WiRecord } from "./pages/eng/WiRecord";
import { ProductLines } from "./pages/eng/ProductLines";

export function App() {
  const { state, can } = useAuth();
  if (state.status === "loading") return <div className="boot" />;
  if (state.status === "setup") return <Setup />;
  if (state.status === "signedOut") return <Login />;

  return (
    <TabsProvider>
      <Shell>
        <Routes>
          {stations.filter((s) => s.phase).map((s) => <Route key={s.path} path={s.path} element={<Station station={s} />} />)}
          {can("files.view") && <Route path="/files" element={<Explorer />} />}
          {can("files.view") && <Route path="/files/folder/:id" element={<Explorer />} />}
          {can("files.view") && <Route path="/files/file/:id" element={<FileRecord />} />}
          {can("files.view") && <Route path="/files/file/:id/edit" element={<Editor />} />}
          {can("engineering.view") && <Route path="/engineering" element={<PartMaster />} />}
          {can("engineering.view") && <Route path="/engineering/parts/:id" element={<PartRecord />} />}
          {can("engineering.view") && <Route path="/engineering/drawings" element={<Drawings />} />}
          {can("engineering.view") && <Route path="/engineering/drawings/:id" element={<DrawingRecord />} />}
          {can("engineering.view") && <Route path="/engineering/history" element={<History />} />}
          {can("engineering.view") && <Route path="/engineering/wi" element={<WorkInstructions />} />}
          {can("engineering.view") && <Route path="/engineering/wi/:id" element={<WiRecord />} />}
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
