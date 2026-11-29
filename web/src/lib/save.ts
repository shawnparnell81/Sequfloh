type Writable = { write: (b: Blob) => Promise<void>; close: () => Promise<void> };
export type SaveEnv = {
  showSaveFilePicker?: (o: { suggestedName: string }) => Promise<{ createWritable: () => Promise<Writable> }>;
  fetch: (url: string, init?: RequestInit) => Promise<Response>;
  download: (url: string, name: string) => void;
};

const browserEnv = (): SaveEnv => {
  const w = window as unknown as { showSaveFilePicker?: SaveEnv["showSaveFilePicker"] };
  return {
    showSaveFilePicker: w.showSaveFilePicker?.bind(window),
    fetch: (u, i) => fetch(u, i),
    download: (url, name) => { const a = document.createElement("a"); a.href = url; a.download = name; document.body.appendChild(a); a.click(); a.remove(); },
  };
};

/**
 * Save to my computer. Where the browser supports it (Chrome, Edge) this opens the computer's own Save dialog, already filled
 * with the exact file name, so the person picks the folder. Elsewhere it's a normal download under the exact name.
 * Returns "saved", "downloaded" or "cancelled".
 */
export async function saveToComputer(url: string, name: string, env: SaveEnv = browserEnv()): Promise<"saved" | "downloaded" | "cancelled"> {
  if (env.showSaveFilePicker) {
    let handle;
    try { handle = await env.showSaveFilePicker({ suggestedName: name }); }
    catch (e) { if ((e as Error).name === "AbortError") return "cancelled"; env.download(url, name); return "downloaded"; }
    const r = await env.fetch(url, { credentials: "same-origin" });
    if (!r.ok) throw new Error("Couldn't read the file to save it.");
    const w = await handle.createWritable();
    await w.write(await r.blob()); await w.close();
    return "saved";
  }
  env.download(url, name);
  return "downloaded";
}
