import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../lib/api";
import { isWordDoc } from "../lib/files";

/** Opens a Word document in the browser. The document server is in view-only mode, so the file is not changed. */
export function ViewWord({ to, name }: { to: string; name: string }) {
  const navigate = useNavigate();
  const ext = name.includes(".") ? (name.split(".").pop() ?? "") : name;
  const word = isWordDoc(ext);
  const [ready, setReady] = useState<boolean | null>(null);
  useEffect(() => {
    if (!word) return;
    api<{ documentServer: { configured: boolean } }>("/api/config").then((c) => setReady(c.documentServer.configured)).catch(() => setReady(false));
  }, [word]);
  if (!word) return null;
  return (
    <button type="button" className="btn" disabled={!ready} onClick={() => navigate(to)}
      title={ready ? "Opens in the browser. The file is not changed." : "The document server isn't set up yet. Admin connects it in settings."}>
      View{ready === false ? " · not configured" : ""}
    </button>
  );
}
