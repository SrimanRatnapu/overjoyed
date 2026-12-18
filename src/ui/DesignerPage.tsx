import { useEffect, useMemo, useRef, useState } from "react";
import { BEHAVIORS, cloneLayout, type Behavior, type Binding, type ControlKind, type KnownTrigger, type Layout } from "../core/layout";
import { validateLayout } from "../core/layoutValidator";
import { useHub } from "./useHub";

/**
 * The controller designer (task A6): make and change layouts without editing JSON. Every binding is a row of
 * drop-downs that only offer what fits: a stick for a stick, a button for a press.
 */
export function DesignerPage() {
  const [state, hub] = useHub();
  const [selectedId, setSelectedId] = useState<string | null>(state.layoutId);
  const selected = state.layouts.find((l) => l.id === selectedId) ?? state.layouts[0];
  const [draft, setDraft] = useState<Layout>(() => cloneLayout(selected?.layout ?? { name: "New layout", bindings: [] }));
  const [draftId, setDraftId] = useState<string | null>(selected?.id ?? null);
  const [gamesText, setGamesText] = useState((draft.games ?? []).join(", "));
  const cancelTry = useRef<(() => void) | null>(null);

  const triggers = useMemo(() => hub.triggers(false), [hub, state.modules]);
  const outputs = state.outputs;
  const saved = draftId ? state.layouts.find((l) => l.id === draftId) : undefined;
  const dirty = !saved || JSON.stringify(normalized(saved.layout)) !== JSON.stringify(normalized({ ...draft, games: parseGames(gamesText) }));

  useEffect(() => () => cancelTry.current?.(), []);

  const open = (id: string | null) => {
    if (dirty && !window.confirm("Discard your changes to this layout?")) return;
    const stored = state.layouts.find((l) => l.id === id);
    const layout = stored ? cloneLayout(stored.layout) : { name: "New layout", games: [], bindings: [] };
    setSelectedId(id);
    setDraftId(stored?.id ?? null);
    setDraft(layout);
    setGamesText((layout.games ?? []).join(", "));
  };

  const update = (i: number, change: Partial<Binding>) => setDraft((d) => ({ ...d, bindings: d.bindings.map((b, j) => (j === i ? fit({ ...b, ...change }, triggers, outputs) : b)) }));
  const remove = (i: number) => setDraft((d) => ({ ...d, bindings: d.bindings.filter((_, j) => j !== i) }));
  const add = () => {
    const trigger = triggers[0]?.id ?? "dial.north";
    setDraft((d) => ({ ...d, bindings: [...d.bindings, fit({ trigger, output: outputs[0]?.id ?? "keyboard", control: "" }, triggers, outputs)] }));
  };

  const current = (): Layout => ({ ...draft, name: draft.name.trim(), games: parseGames(gamesText) });

  let problems: string[] | null;
  try {
    problems = validateLayout(current(), triggers, outputs);
  } catch {
    problems = null; // B3's validator isn't done yet
  }
  if (!draft.name.trim()) problems = [...(problems ?? []), "The layout needs a name."];

  const save = (asNew: boolean) => {
    const layout = current();
    if (!layout.name) return;
    const id = hub.saveLayout(asNew ? null : draftId, layout);
    setDraftId(id);
    setSelectedId(id);
  };

  return (
    <>
      <div className="row">
        <label htmlFor="designer-layout">Layout to edit</label>
        <select id="designer-layout" value={draftId ?? ""} onChange={(e) => open(e.target.value || null)}>
          {!draftId && <option value="">(new, not saved yet)</option>}
          {state.layouts.map((l) => (
            <option key={l.id} value={l.id}>
              {l.layout.name}
              {l.isUser ? (l.hasSample ? " (your changes to a sample)" : " (yours)") : " (sample)"}
            </option>
          ))}
        </select>
        <button onClick={() => open(null)}>New layout</button>
      </div>

      <fieldset>
        <legend>About this layout</legend>
        <div className="field">
          <label htmlFor="layout-name">Name</label>
          <input id="layout-name" type="text" value={draft.name} maxLength={60} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
        </div>
        <div className="field">
          <label htmlFor="layout-games">Games that switch to it</label>
          <input id="layout-games" type="text" value={gamesText} onChange={(e) => setGamesText(e.target.value)} aria-describedby="layout-games-help" />
          <p id="layout-games-help" className="help">
            Program names, separated by commas, e.g. <code>ShotgunKing, notepad</code> (Task Manager, Details tab, without .exe).
          </p>
        </div>
      </fieldset>

      <fieldset>
        <legend>Bindings</legend>
        {draft.bindings.length === 0 ? (
          <p>No bindings yet. Add one: pick what the player does, and what it presses.</p>
        ) : (
          <table className="bindings">
            <thead>
              <tr>
                <th scope="col">#</th>
                <th scope="col">When this happens</th>
                <th scope="col">Output</th>
                <th scope="col">Control</th>
                <th scope="col">How</th>
                <th scope="col">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {draft.bindings.map((b, i) => {
                const n = i + 1;
                const kind = triggerKind(b.trigger, triggers);
                const controls = controlsFor(b.output, kind, outputs);
                return (
                  <tr key={i}>
                    <td>{n}</td>
                    <td>
                      <select aria-label={`Binding ${n}: when this happens`} value={b.trigger} onChange={(e) => update(i, { trigger: e.target.value })}>
                        {!triggers.some((t) => t.id.toLowerCase() === b.trigger.toLowerCase()) && <option value={b.trigger}>{b.trigger} (unknown)</option>}
                        {groupByModule(triggers).map(([module, list]) => (
                          <optgroup key={module} label={module}>
                            {list.map((t) => (
                              <option key={t.id} value={t.id}>
                                {t.id}
                              </option>
                            ))}
                          </optgroup>
                        ))}
                      </select>
                    </td>
                    <td>
                      <select aria-label={`Binding ${n}: output`} value={b.output} onChange={(e) => update(i, { output: e.target.value })}>
                        {outputs.map((o) => (
                          <option key={o.id} value={o.id}>
                            {o.name ?? o.id}
                          </option>
                        ))}
                      </select>
                    </td>
                    <td>
                      <select aria-label={`Binding ${n}: control`} value={b.control} onChange={(e) => update(i, { control: e.target.value })}>
                        {!controls.some((c) => c.name.toLowerCase() === b.control.toLowerCase()) && <option value={b.control}>{b.control || "(pick one)"} (doesn't fit)</option>}
                        {controls.map((c) => (
                          <option key={c.name} value={c.name}>
                            {c.name}
                          </option>
                        ))}
                      </select>
                    </td>
                    <td>
                      {kind === "move" ? (
                        <label>
                          <span className="sr-only">Binding {n}: </span>Speed{" "}
                          <input type="number" min={-10} max={1000} step={0.1} value={b.scale ?? 1} onChange={(e) => update(i, { scale: Number(e.target.value) })} style={{ width: "6rem" }} />
                        </label>
                      ) : (
                        <select aria-label={`Binding ${n}: how`} value={b.behavior ?? "hold"} onChange={(e) => update(i, { behavior: e.target.value as Behavior })}>
                          {BEHAVIORS.map((x) => (
                            <option key={x} value={x}>
                              {BEHAVIOR_NAMES[x]}
                            </option>
                          ))}
                        </select>
                      )}
                    </td>
                    <td>
                      <div className="row">
                        <button
                          onClick={() => {
                            cancelTry.current?.();
                            cancelTry.current = hub.tryBinding(b);
                          }}
                          aria-label={`Try it: binding ${n}`}
                        >
                          Try it
                        </button>
                        <button className="danger" onClick={() => remove(i)} aria-label={`Remove binding ${n}`}>
                          Remove
                        </button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        )}
        <div className="row">
          <button onClick={add}>Add a binding</button>
        </div>
      </fieldset>

      <section className="card" aria-labelledby="check-heading">
        <h3 id="check-heading">Check</h3>
        {problems === null ? (
          <p>The full check isn't available yet (Person B's task B3).</p>
        ) : problems.length === 0 ? (
          <p className="state-running">No problems found.</p>
        ) : (
          <ul className="problems">
            {problems.map((p) => (
              <li key={p}>{p}</li>
            ))}
          </ul>
        )}
      </section>

      <div className="row">
        <button className="primary" onClick={() => save(false)} disabled={!draft.name.trim() || !dirty}>
          {draftId ? "Save" : "Save new layout"}
        </button>
        {draftId && (
          <button onClick={() => save(true)} disabled={!draft.name.trim()}>
            Save as a new layout
          </button>
        )}
        <button onClick={() => open(draftId)} disabled={!dirty || !draftId}>
          Undo changes
        </button>
        {saved?.isUser && (
          <button
            className="danger"
            onClick={() => {
              if (!window.confirm(saved.hasSample ? `Go back to the sample ${saved.layout.name}?` : `Delete ${saved.layout.name}?`)) return;
              hub.deleteLayout(saved.id);
              const back = hub.getState().layouts.find((l) => l.id === saved.id);
              setDraft(cloneLayout(back?.layout ?? { name: "New layout", bindings: [] }));
              setGamesText((back?.layout.games ?? []).join(", "));
              setDraftId(back?.id ?? null);
            }}
          >
            {saved.hasSample ? "Go back to the sample" : "Delete layout"}
          </button>
        )}
        <span role="note">{dirty ? "Unsaved changes." : "Saved."}</span>
      </div>
    </>
  );
}

const BEHAVIOR_NAMES: Record<Behavior, string> = { hold: "Hold while active", tap: "Tap once", toggle: "Toggle on/off" };

function parseGames(text: string): string[] {
  return text.split(",").map((g) => g.trim()).filter(Boolean);
}

function normalized(layout: Layout) {
  return { name: layout.name.trim(), games: layout.games ?? [], bindings: layout.bindings.map((b) => ({ ...b, behavior: b.behavior ?? "hold", scale: b.scale ?? 1 })) };
}

function triggerKind(trigger: string, triggers: KnownTrigger[]): "press" | "move" {
  return triggers.find((t) => t.id.toLowerCase() === trigger.toLowerCase())?.kind ?? "press";
}

function controlsFor(output: string, kind: "press" | "move", outputs: { id: string; controls: { name: string; kind: ControlKind }[] }[]) {
  const o = outputs.find((x) => x.id.toLowerCase() === output.toLowerCase());
  return (o?.controls ?? []).filter((c) => (kind === "move" ? c.kind !== "button" : c.kind === "button"));
}

/** After a change, keep the control if it still fits, else pick the first that does; drop fields that don't apply. */
function fit(b: Binding, triggers: KnownTrigger[], outputs: { id: string; controls: { name: string; kind: ControlKind }[] }[]): Binding {
  const kind = triggerKind(b.trigger, triggers);
  const controls = controlsFor(b.output, kind, outputs);
  const control = controls.find((c) => c.name.toLowerCase() === b.control.toLowerCase())?.name ?? controls[0]?.name ?? "";
  const out: Binding = { trigger: b.trigger, output: b.output, control };
  if (kind === "move") {
    if (b.scale !== undefined && b.scale !== 1) out.scale = b.scale;
  } else if (b.behavior && b.behavior !== "hold") out.behavior = b.behavior;
  return out;
}

function groupByModule(triggers: KnownTrigger[]): [string, KnownTrigger[]][] {
  const groups = new Map<string, KnownTrigger[]>();
  for (const t of triggers) {
    const m = t.id.split(".")[0] ?? "";
    groups.set(m, [...(groups.get(m) ?? []), t]);
  }
  return [...groups.entries()];
}
