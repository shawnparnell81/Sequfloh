import { useEffect, useRef, useState } from "react";

/** Counts from the last value to the new one in about half a second. Shows the number straight away when motion is off. */
export function useCountUp(target: number | undefined, ms = 500): number | undefined {
  const [shown, setShown] = useState(target);
  const from = useRef(target ?? 0);
  useEffect(() => {
    if (target === undefined) { setShown(undefined); return; }
    const start = from.current;
    if (start === target || window.matchMedia?.("(prefers-reduced-motion: reduce)").matches) { from.current = target; setShown(target); return; }
    let raf = 0;
    const t0 = performance.now();
    const step = (now: number) => {
      const p = Math.min(1, (now - t0) / ms);
      const v = Math.round(start + (target - start) * (1 - Math.pow(1 - p, 3)));
      from.current = v; setShown(v);
      if (p < 1) raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [target, ms]);
  return shown;
}
