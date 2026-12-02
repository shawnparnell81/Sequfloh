import { useEffect, useState } from "react";
import { api } from "./api";

export type ApprovalAreaFlag = { key: string; label: string; required: boolean };
export type ApprovalStatus = {
  required: boolean; area?: string; version?: number; status?: string;
  savedAt?: string; savedByName?: string | null; approvedAt?: string | null; approvedByName?: string | null;
};

let cached: ApprovalAreaFlag[] | null = null;
let inflight: Promise<ApprovalAreaFlag[]> | null = null;

export function loadApprovalFlags(): Promise<ApprovalAreaFlag[]> {
  if (cached) return Promise.resolve(cached);
  if (inflight) return inflight;
  inflight = api<{ approvalAreas?: ApprovalAreaFlag[] }>("/api/config")
    .then((c) => { cached = c.approvalAreas ?? []; return cached; })
    .catch(() => { inflight = null; return []; });
  return inflight;
}

export function useApprovalOn(area: string): boolean {
  const [on, setOn] = useState(() => cached?.some((a) => a.key === area && a.required) ?? false);
  useEffect(() => { loadApprovalFlags().then((list) => setOn(list.some((a) => a.key === area && a.required))); }, [area]);
  return on;
}

export function forgetApprovalFlags() { cached = null; inflight = null; }
