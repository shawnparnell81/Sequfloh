import { useEffect, useRef, useState } from "react";

/** Phone and tablet camera scanning, using the open-source ZXing reader. */
export function CameraScan({ onCode, onClose }: { onCode: (code: string) => void; onClose: () => void }) {
  const video = useRef<HTMLVideoElement>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let stop: (() => void) | undefined;
    let cancelled = false;
    (async () => {
      try {
        if (!navigator.mediaDevices?.getUserMedia) throw new Error("no camera");
        const { BrowserMultiFormatReader } = await import("@zxing/browser");
        const reader = new BrowserMultiFormatReader();
        const controls = await reader.decodeFromConstraints(
          { video: { facingMode: "environment" } }, video.current!,
          (result) => { if (result && !cancelled) { cancelled = true; controls.stop(); onCode(result.getText()); } });
        stop = () => controls.stop();
        if (cancelled) stop();
      } catch {
        setError("The camera isn't available here. Allow camera access, or use a USB or Bluetooth scanner.");
      }
    })();
    return () => { cancelled = true; stop?.(); };
  }, [onCode]);

  return (
    <div className="modal-back" onClick={onClose}>
      <div className="modal camera" role="dialog" aria-modal onClick={(e) => e.stopPropagation()}>
        <h2>Scan a barcode</h2>
        {error ? <p>{error}</p> : <video ref={video} muted playsInline />}
        <div className="modal-actions"><button className="rb" onClick={onClose}>Cancel</button></div>
      </div>
    </div>
  );
}
