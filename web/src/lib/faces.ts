import { useSyncExternalStore } from "react";
import { api } from "./api";

export type Presence = "floor" | "break" | "off";
export type Face = { id: string; photoAt: string | null; presence: Presence | null };
export const PRESENCE: Record<Presence, string> = { floor: "On floor", break: "Break", off: "Off" };

let faces = new Map<string, Face>();
const listeners = new Set<() => void>();
let timer: ReturnType<typeof setInterval> | undefined;
const emit = () => listeners.forEach((l) => l());

export function refreshFaces() {
  api<Face[]>("/api/people/faces").then((list) => { faces = new Map(list.map((f) => [f.id, f])); emit(); }).catch(() => {});
}

/** Shows a change to your own photo or status at once, before the next refresh. */
export function patchFace(id: string, patch: Partial<Face>) {
  const next = new Map(faces);
  next.set(id, { id, photoAt: null, presence: null, ...faces.get(id), ...patch });
  faces = next; emit();
}

function subscribe(l: () => void) {
  listeners.add(l);
  if (listeners.size === 1) { refreshFaces(); timer = setInterval(refreshFaces, 60_000); }
  return () => { listeners.delete(l); if (!listeners.size) clearInterval(timer); };
}

export function useFace(id?: string | null): Face | undefined {
  return useSyncExternalStore(subscribe, () => (id ? faces.get(id) : undefined));
}

export const photoUrl = (f: Face) => `/api/people/${f.id}/photo?v=${Date.parse(f.photoAt ?? "")}`;

/** Center-crops and shrinks a picked image to a 256 px JPEG so uploads stay small. */
export async function squarePhoto(file: File, size = 256): Promise<Blob> {
  const img = await createImageBitmap(file);
  const side = Math.min(img.width, img.height);
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = size;
  canvas.getContext("2d")!.drawImage(img, (img.width - side) / 2, (img.height - side) / 2, side, side, 0, 0, size, size);
  img.close();
  return new Promise((ok, bad) => canvas.toBlob((b) => (b ? ok(b) : bad(new Error("That picture couldn't be read."))), "image/jpeg", 0.85));
}
