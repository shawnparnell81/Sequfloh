export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

export async function api<T = unknown>(path: string, init: { method?: string; body?: unknown } = {}): Promise<T> {
  const res = await fetch(path, {
    method: init.method ?? "GET",
    credentials: "same-origin",
    headers: { "Content-Type": "application/json", "X-Torqd": "1" },
    body: init.body === undefined ? undefined : JSON.stringify(init.body),
  });
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  const data = text ? JSON.parse(text) : undefined;
  if (!res.ok) throw new ApiError(res.status, data?.error ?? `Request failed (${res.status}).`);
  return data as T;
}

export type Me = { id: string; displayName: string; email: string; permissions: string[] };
export type RoleRef = { id: string; name: string };
export type UserRec = { id: string; displayName: string; email: string; isActive: boolean; createdAt: string; updatedAt: string; roles: RoleRef[] };
export type RoleRec = { id: string; name: string; description: string | null; permissions: string[]; userCount: number; createdAt: string; updatedAt: string };
export type PermissionDef = { key: string; group: string; label: string; description: string };
export type AuditRec = { id: number; at: string; userName: string | null; action: string; entityType: string; entityId: string; summary: string };
export type SearchHit = { kind: string; title: string; detail: string; path: string; exact: boolean };
export type AppConfig = { appName: string; documentServer: { configured: boolean }; assistant: { enabled: boolean; dailyLimit: number } };
