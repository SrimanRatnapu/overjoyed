import type { SettingField } from "../core/modules";
import { useHub } from "./useHub";

export function ModulesPage() {
  const [state, hub] = useHub();

  return (
    <>
      <p className="help">Inputs the hub listens to. Turn on the ones this player uses; each keeps its own settings in the profile.</p>
      {state.modules.map((m) => (
        <fieldset key={m.id}>
          <legend>{m.name}</legend>
          <p className="help">{m.description}</p>
          <label className="row">
            <input type="checkbox" checked={m.enabled} onChange={(e) => hub.setModuleEnabled(m.id, e.target.checked)} />
            On
          </label>
          <p>
            Status:{" "}
            <span className={m.status === "running" ? "state-running" : m.status === "failed" ? "state-failed" : ""}>
              {m.status === "running" ? "running" : m.status === "failed" ? `stopped with a problem: ${m.error}` : state.running ? "off" : "starts with Start"}
            </span>
          </p>
          {(m.module.settingsSchema ?? []).map((f) => (
            <SettingInput key={f.key} moduleId={m.id} field={f} value={m.settings[f.key]} onChange={(v) => hub.setModuleSetting(m.id, f.key, v)} />
          ))}
        </fieldset>
      ))}
    </>
  );
}

function SettingInput({ moduleId, field, value, onChange }: { moduleId: string; field: SettingField; value: unknown; onChange: (v: unknown) => void }) {
  const id = `${moduleId}-${field.key}`;
  const help = field.help ? <p id={`${id}-help`} className="help">{field.help}</p> : null;
  const describedBy = field.help ? `${id}-help` : undefined;
  if (field.type === "boolean") {
    return (
      <div className="field">
        <label className="row">
          <input type="checkbox" checked={value === true} onChange={(e) => onChange(e.target.checked)} aria-describedby={describedBy} />
          {field.label}
        </label>
        {help}
      </div>
    );
  }
  if (field.type === "number") {
    return (
      <div className="field">
        <label htmlFor={id}>{field.label}</label>
        <input id={id} type="number" min={field.min} max={field.max} step={field.step ?? 1} value={Number(value)} onChange={(e) => onChange(Number(e.target.value))} aria-describedby={describedBy} />
        {help}
      </div>
    );
  }
  return (
    <div className="field">
      <label htmlFor={id}>{field.label}</label>
      <select id={id} value={String(value)} onChange={(e) => onChange(e.target.value)} aria-describedby={describedBy}>
        {field.choices.map((c) => (
          <option key={c.value} value={c.value}>
            {c.label}
          </option>
        ))}
      </select>
      {help}
    </div>
  );
}
