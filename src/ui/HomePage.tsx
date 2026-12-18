import { DialView } from "./DialView";
import { useHub } from "./useHub";

export function HomePage({ onOpen }: { onOpen: (page: "designer" | "modules") => void }) {
  const [state] = useHub();
  const layout = state.layouts.find((l) => l.id === state.layoutId);
  const dial = state.modules.find((m) => m.id === "dial");

  return (
    <>
      <section className="card" aria-labelledby="now-heading">
        <h3 id="now-heading">Now</h3>
        <p>
          Profile <strong>{state.profile.name}</strong>, layout <strong>{layout?.layout.name ?? "none"}</strong>.{" "}
          {state.running ? <span className="state-running">Running.</span> : "Stopped: press Start (Alt+S) to play."}
          {state.foreground ? ` In front: ${state.foreground}.` : ""}
        </p>
        {state.layoutProblems.length > 0 && (
          <ul className="problems">
            {state.layoutProblems.map((p) => (
              <li key={p}>{p}</li>
            ))}
          </ul>
        )}
        <div className="row">
          <button onClick={() => onOpen("designer")}>Edit this layout</button>
          <button onClick={() => onOpen("modules")}>Choose inputs</button>
        </div>
      </section>

      <section className="card" aria-labelledby="dial-heading">
        <h3 id="dial-heading">On-screen dial</h3>
        {dial?.enabled ? <DialView /> : <p>The dial is off. Turn it on in Modules.</p>}
      </section>

      <section className="card" aria-labelledby="exp-heading">
        <h3 id="exp-heading">Play experiences (coming later)</h3>
        <ul className="tiles">
          {["Play experiments", "Accessible FPS", "Click to move", "Board games", "VR experiences"].map((t) => (
            <li key={t}>{t}</li>
          ))}
        </ul>
      </section>
    </>
  );
}
