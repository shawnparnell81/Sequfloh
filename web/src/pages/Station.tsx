import { Hero } from "../components/Hero";
import type { Station as S } from "../lib/stations";

/** A station that a later phase builds. It shows what's coming and no data. */
export function Station({ station }: { station: S }) {
  return (
    <>
      <Hero title={station.title} kicker={station.label === "Floor" ? "Live board" : station.label} />
      <section className="content">
        <div className="phase-note">
          <span className="phase-stamp">Phase {station.phase}</span>
          <p>{station.blurb}</p>
        </div>
      </section>
    </>
  );
}
