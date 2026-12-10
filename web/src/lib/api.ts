export class ApiError extends Error {
  /** data: the response body, for refusals that explain themselves (such as the reason for each tab of an import). */
  constructor(public status: number, message: string, public data?: unknown) {
    super(message);
  }
}

/** The build this page runs (its bundle name). When the server reports a newer one, the update banner offers Refresh; nothing reloads on its own. */
export const BUILD = import.meta.url.match(/index-[^/?#]+\.js/)?.[0] ?? "dev";
let newer: string | null = null;
export const NEW_BUILD_EVENT = "torqd-new-build";
export const newerBuild = () => newer;
export function checkBuild(res: Response) {
  const live = res.headers.get("X-Torqd-Build");
  if (!live || BUILD === "dev" || live === BUILD || live === newer) return;
  newer = live;
  window.dispatchEvent(new Event(NEW_BUILD_EVENT));
}

export async function api<T = unknown>(path: string, init: { method?: string; body?: unknown } = {}): Promise<T> {
  const res = await fetch(path, {
    method: init.method ?? "GET",
    credentials: "same-origin",
    headers: { "Content-Type": "application/json", "X-Torqd": "1", "X-Torqd-Build": BUILD },
    body: init.body === undefined ? undefined : JSON.stringify(init.body),
  });
  checkBuild(res);
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  const data = text ? JSON.parse(text) : undefined;
  if (!res.ok) throw new ApiError(res.status, data?.error ?? `Request failed (${res.status}).`);
  if (init.method && init.method !== "GET") window.dispatchEvent(new Event("torqd-saved")); // lets a record's Change history reload
  return data as T;
}

export type Me = { id: string; displayName: string; email: string; mustChangePassword?: boolean; permissions: string[]; canManageTeamTime: boolean; photoAt?: string | null; presence?: string | null };
export type RoleRef = { id: string; name: string };
export type UserRec = { id: string; displayName: string; email: string; isActive: boolean; mustChangePassword: boolean; passwordChangeExempt?: boolean; createdAt: string; updatedAt: string; roles: RoleRef[]; siteId?: string | null; siteName?: string | null };
export type RoleRec = { id: string; name: string; description: string | null; permissions: string[]; timeManagedRoleIds: string[]; userCount: number; createdAt: string; updatedAt: string };
export type PermissionDef = { key: string; group: string; label: string; description: string };
export type AuditChange = { f: string; o?: string | null; n?: string | null };
export type AuditRec = { id: number; at: string; userName: string | null; action: string; entityType: string; entityId: string; summary: string; parentType?: string | null; parentId?: string | null; changes: AuditChange[] };
export type SearchHit = { kind: string; title: string; detail: string; path: string; exact: boolean };
export type AppConfig = { appName: string; documentServer: { configured: boolean }; assistant: { enabled: boolean; dailyLimit: number } };

/** Sends a form (files) with the same write header; the browser sets the multipart boundary. */
export async function upload<T = unknown>(path: string, form: FormData, signal?: AbortSignal): Promise<T> {
  const res = await fetch(path, { method: "POST", credentials: "same-origin", headers: { "X-Torqd": "1", "X-Torqd-Build": BUILD }, body: form, signal });
  checkBuild(res);
  const text = await res.text();
  const data = text ? JSON.parse(text) : undefined;
  if (!res.ok) throw new ApiError(res.status, data?.error ?? `Upload failed (${res.status}).`, data);
  return data as T;
}

export type Crumb = { id: string; name: string };
export type FolderRow = { id: string; name: string; updatedAt: string; items: number };
export type FileRec = {
  id: string; folderId: string | null; name: string; contentType: string; size: number; version: number;
  checkedOutById: string | null; checkedOutByName: string | null; checkedOutAt: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null; extension: string; inline: boolean;
  archivedAt?: string | null; archivedByName?: string | null; isMasterFile?: boolean; locked?: boolean;
};
export type Browse = { folder: { id: string; name: string; parentId: string | null } | null; breadcrumb: Crumb[]; folders: FolderRow[]; files: FileRec[]; archivedHere?: number };
export type UploadResult = { path: string; outcome: "created" | "versioned" | "conflict" | "locked" | "invalid"; fileId?: string; message?: string };
export type VersionRec = { number: number; size: number; uploadedAt: string; uploadedByName: string | null; note: string | null; sha256: string };
export type FolderPath = { id: string; path: string };
