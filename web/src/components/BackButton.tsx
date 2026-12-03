import { useLocation, useNavigate } from "react-router-dom";
import { hasHistory, parentPath, showBack } from "../lib/back";

/** One Back button for every page, kept in the shared shell. Goes to the page you came from; opened fresh, it goes up to the section, or Home. */
export function BackButton() {
  const { pathname } = useLocation();
  const navigate = useNavigate();
  if (!showBack(pathname)) return null;
  return (
    <div className="backbar no-print">
      <button className="btn ghost back-btn" onClick={() => (hasHistory() ? navigate(-1) : navigate(parentPath(pathname), { replace: true }))}>← Back</button>
    </div>
  );
}
