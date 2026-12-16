/** Module and admin pages that can hold uploaded documents. Pages that already upload files and folders are left out. */

const SKIP = new Set(["/files", "/engineering/drawings", "/engineering/procedures", "/engineering/wi"]);

const FILLED_IMPORT_KINDS = new Set(["validation", "development", "salt-spray", "supplier"]);

/** path → folder key. The server owns the folder name under "Tab documents". */
const PAGES: { path: string; key: string }[] = [
  { path: "/", key: "floor" },
  { path: "/my-day", key: "my-day" },
  { path: "/work-orders", key: "work-orders" },
  { path: "/m/repair", key: "repair" },
  { path: "/projects", key: "projects" },
  { path: "/time", key: "time" },
  { path: "/quality", key: "quality" },
  { path: "/m/inspection", key: "inspection" },
  { path: "/m/fai", key: "fai" },
  { path: "/m/ncr", key: "ncr" },
  { path: "/m/ncr/8d", key: "ncr" },
  { path: "/m/capa", key: "capa" },
  { path: "/m/complaints", key: "complaints" },
  { path: "/m/suppliers", key: "suppliers" },
  { path: "/m/scars", key: "suppliers" },
  { path: "/engineering/calibration", key: "calibration" },
  { path: "/m/audits", key: "audits" },
  { path: "/engineering", key: "part-master" },
  { path: "/engineering/history", key: "history" },
  { path: "/engineering/lines", key: "product-lines" },
  { path: "/m/development", key: "development" },
  { path: "/m/apqp", key: "apqp" },
  { path: "/m/ppap", key: "ppap" },
  { path: "/m/pfmea", key: "pfmea" },
  { path: "/m/control-plans", key: "control-plans" },
  { path: "/engineering/master-documents", key: "master-documents" },
  { path: "/forms", key: "blank-forms" },
  { path: "/forms/filled", key: "filled-forms" },
  { path: "/forms/built", key: "built-forms" },
  { path: "/forms/built/library", key: "template-library" },
  { path: "/forms/records", key: "form-records" },
  { path: "/forms/assign", key: "assignments" },
  { path: "/reports", key: "chargebacks" },
  { path: "/reports/monthly", key: "monthly" },
  { path: "/reports/time", key: "time-reports" },
  { path: "/reports/work-orders", key: "wo-reports" },
  { path: "/reports/quality", key: "monthly-quality" },
  { path: "/messages", key: "messages" },
  { path: "/admin", key: "admin" },
  { path: "/admin/users", key: "users" },
  { path: "/admin/roles", key: "roles" },
  { path: "/admin/audit", key: "audit-trail" },
  { path: "/admin/customers", key: "customers" },
  { path: "/admin/brands", key: "brands" },
  { path: "/admin/wo-types", key: "wo-types" },
  { path: "/admin/sign-in", key: "sign-in" },
  { path: "/admin/documents", key: "document-settings" },
  { path: "/admin/imports", key: "imports" },
  { path: "/admin/xdrive-sync", key: "xdrive" },
  { path: "/admin/netsuite", key: "netsuite" },
  { path: "/admin/company", key: "company" },
  { path: "/admin/settings", key: "settings" },
  { path: "/admin/dropdowns", key: "dropdowns" },
  { path: "/admin/sites", key: "sites" },
];

function kindOf(search: string): string {
  return new URLSearchParams(search.startsWith("?") ? search.slice(1) : search).get("kind") ?? "";
}

/** Folder key for this tab, or null when the page is a record or already has upload controls. */
export function uploadKey(pathname: string, search: string): string | null {
  if (SKIP.has(pathname)) return null;
  if (pathname === "/forms/filled" && FILLED_IMPORT_KINDS.has(kindOf(search))) return null;
  if (pathname === "/forms/assign" || pathname.startsWith("/forms/assign/")) return "assignments";
  return PAGES.find((p) => p.path === pathname)?.key ?? null;
}
