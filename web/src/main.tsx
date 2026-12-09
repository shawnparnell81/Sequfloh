import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import { AuthProvider } from "./lib/auth";
import { App } from "./App";
import { loadCompany } from "./lib/company";
import "./styles.css";
import "./forms-built.css";
import { BUILD } from "./lib/api";

// After a deploy the old build's page files are gone; reload once so the page picks up the current build.
window.addEventListener("vite:preloadError", (e) => {
  const key = `torqd-chunk-reload-${BUILD}`;
  if (sessionStorage.getItem(key)) return;
  sessionStorage.setItem(key, "1");
  e.preventDefault();
  location.reload();
});

loadCompany();

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <BrowserRouter>
      <AuthProvider>
        <App />
      </AuthProvider>
    </BrowserRouter>
  </StrictMode>,
);
