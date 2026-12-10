const reduced = () => typeof window !== "undefined" && !!window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;

/** A quick check-mark burst in the middle of the screen for a finished job. Skipped for people who turn motion off. */
export function celebrate(label = "Done") {
  if (typeof document === "undefined" || reduced()) return;
  const el = document.createElement("div");
  el.className = "burst no-print";
  el.setAttribute("aria-hidden", "true");
  const dots = Array.from({ length: 12 }, (_, i) => `<i style="--a:${i * 30}deg;--d:${i % 3}"></i>`).join("");
  el.innerHTML = `<div class="burst-core"><svg viewBox="0 0 24 24"><path d="m6 12.5 4 4 8-9"/></svg><b></b></div>${dots}`;
  el.querySelector("b")!.textContent = label;
  document.body.appendChild(el);
  setTimeout(() => el.remove(), 1300);
}
