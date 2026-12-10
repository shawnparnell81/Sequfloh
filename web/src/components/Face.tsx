import { initials } from "../lib/wo";
import { PRESENCE, photoUrl, useFace } from "../lib/faces";

/** The inside of an avatar circle: the person's photo, or their initials, plus their status dot. */
export function Face({ id, name }: { id?: string | null; name: string }) {
  const f = useFace(id);
  return (
    <>
      {f?.photoAt ? <img className="face-img" src={photoUrl(f)} alt="" loading="lazy" /> : initials(name)}
      {f?.presence && <span className={`face-dot ${f.presence}`} title={PRESENCE[f.presence]} aria-label={PRESENCE[f.presence]} role="img" />}
    </>
  );
}
