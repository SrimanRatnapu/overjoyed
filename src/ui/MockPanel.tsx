import { useState, useSyncExternalStore } from "react";
import type { MockBridge } from "../bridge/mock";
import { OutputPreview } from "./OutputPreview";
import { useHub } from "./useHub";

/** Only in a normal browser: shows what the hub would send to the C# app, and lets you pretend to be it. */
export function MockPanel({ mock }: { mock: MockBridge }) {
  const [hubState] = useHub();
  const state = useSyncExternalStore(
    (l) => mock.subscribe(l),
    () => mock.getState(),
  );
  const games = [...new Set(hubState.layouts.flatMap((l) => l.layout.games ?? []))];
  const [process, setProcess] = useState(games[0] ?? "notepad");
  const xbox = state.outputs.find((o) => o.id === "xbox");

  return (
    <aside className="mock" aria-labelledby="mock-heading">
      <h2 id="mock-heading">Pretend Overjoyed app (mock bridge)</h2>
      <p className="help">This page isn't inside the Overjoyed app, so nothing is really pressed. This panel shows what would be.</p>
      <div className="mock-grid">
        <OutputPreview pressed={state.pressed} sticks={state.sticks} />
        <div>
          <h3>Pretend</h3>
          <div className="row">
            <label htmlFor="mock-process">Program in front</label>
            <select id="mock-process" value={process} onChange={(e) => setProcess(e.target.value)}>
              {[...games, "explorer"].map((g) => (
                <option key={g} value={g}>
                  {g}
                </option>
              ))}
            </select>
            <button onClick={() => mock.emit("foreground.changed", { process })}>Bring it to the front</button>
          </div>
          <label className="row">
            <input type="checkbox" checked={xbox?.available ?? false} onChange={(e) => mock.setOutputAvailable("xbox", e.target.checked, "Install ViGEmBus, then restart.")} />
            Virtual Xbox controller available
          </label>
        </div>
        <div>
          <div className="row">
            <h3 id="mock-log-heading" style={{ margin: 0 }}>
              Messages
            </h3>
            <button onClick={() => mock.clearLog()}>Clear</button>
          </div>
          <ol aria-labelledby="mock-log-heading" reversed tabIndex={0}>
            {[...state.log].reverse().slice(0, 60).map((e) => (
              <li key={e.id}>
                {e.direction === "out" ? "→ " : e.direction === "in" ? "← " : "• "}
                {e.text}
              </li>
            ))}
          </ol>
        </div>
      </div>
    </aside>
  );
}
