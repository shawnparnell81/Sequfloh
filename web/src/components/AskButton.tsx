import { useEffect, useState } from "react";
import { api, type AppConfig } from "../lib/api";

/** Ask lives in the top bar, so it never covers anything on the page. */
export function AskButton() {
  const [open, setOpen] = useState(false);
  const [config, setConfig] = useState<AppConfig | null>(null);
  useEffect(() => { if (open && !config) api<AppConfig>("/api/config").then(setConfig).catch(() => undefined); }, [open, config]);
  return (
    <div className="ask-wrap no-print">
      <button type="button" className={`ask-btn${open ? " on" : ""}`} aria-expanded={open} aria-label="Ask" onClick={() => setOpen((o) => !o)}>✦<span> Ask</span></button>
      {open && (
        <div className="ask-panel">
          <div className="ask-head">Ask <button type="button" className="x" onClick={() => setOpen(false)} aria-label="Close">×</button></div>
          {config === null ? null : config.assistant.enabled ? (
            <p>Ask is set up. Answers arrive in a later phase.</p>
          ) : (
            <p>Ask is off. It turns on when an Admin adds an assistant key to the server settings. A daily limit keeps it free.</p>
          )}
        </div>
      )}
    </div>
  );
}
