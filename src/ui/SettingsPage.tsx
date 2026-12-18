import { DIAL_SIZE, DWELL_CHOICES, TEXT_SIZE, THEMES } from "../core/profile";
import { useHub } from "./useHub";

const GRACE_CHOICES = [0, 100, 150, 250, 400];

export function SettingsPage() {
  const [state, hub] = useHub();
  const s = state.profile.settings;

  return (
    <>
      <p className="help">Settings belong to the profile <strong>{state.profile.name}</strong> and are saved as you change them.</p>

      <fieldset>
        <legend>Theme</legend>
        {THEMES.map((t) => (
          <label key={t.id} className="row">
            <input type="radio" name="theme" checked={s.theme === t.id} onChange={() => hub.updateSettings({ theme: t.id })} />
            {t.name}
          </label>
        ))}
        <p className="help">Windows high contrast is followed automatically, whichever theme is picked.</p>
      </fieldset>

      <fieldset>
        <legend>Text</legend>
        <div className="field">
          <label htmlFor="text-size">Text size</label>
          <div className="row">
            <input
              id="text-size"
              type="range"
              min={TEXT_SIZE.min}
              max={TEXT_SIZE.max}
              step={TEXT_SIZE.step}
              value={s.textSize}
              aria-valuetext={`${s.textSize}%`}
              onChange={(e) => hub.updateSettings({ textSize: Number(e.target.value) })}
            />
            <output htmlFor="text-size">{s.textSize}%</output>
          </div>
        </div>
      </fieldset>

      <fieldset>
        <legend>Dial</legend>
        <div className="field">
          <label htmlFor="dwell">Dwell time</label>
          <select id="dwell" value={s.dwellMs} onChange={(e) => hub.updateSettings({ dwellMs: Number(e.target.value) })} aria-describedby="dwell-help">
            {DWELL_CHOICES.map((ms) => (
              <option key={ms} value={ms}>
                {ms === 0 ? "Off: press at once" : `${ms} ms`}
              </option>
            ))}
          </select>
          <p id="dwell-help" className="help">A slice only presses after the pointer has stayed on it this long.</p>
        </div>
        <div className="field">
          <label htmlFor="grace">Forgive twitches shorter than</label>
          <select id="grace" value={s.graceMs} disabled={s.dwellMs === 0} onChange={(e) => hub.updateSettings({ graceMs: Number(e.target.value) })} aria-describedby="grace-help">
            {GRACE_CHOICES.map((ms) => (
              <option key={ms} value={ms}>
                {ms === 0 ? "Don't forgive" : `${ms} ms`}
              </option>
            ))}
          </select>
          <p id="grace-help" className="help">Only with a dwell time. A short slip out of a slice doesn't let go of it.</p>
        </div>
        <div className="field">
          <label htmlFor="dial-size">Dial size</label>
          <div className="row">
            <input
              id="dial-size"
              type="range"
              min={DIAL_SIZE.min}
              max={DIAL_SIZE.max}
              step={DIAL_SIZE.step}
              value={s.dialSize}
              aria-valuetext={`${s.dialSize} pixels`}
              onChange={(e) => hub.updateSettings({ dialSize: Number(e.target.value) })}
            />
            <output htmlFor="dial-size">{s.dialSize} px</output>
          </div>
        </div>
      </fieldset>

      <fieldset>
        <legend>Games</legend>
        <label className="row">
          <input type="checkbox" checked={s.autoSwitch} onChange={(e) => hub.updateSettings({ autoSwitch: e.target.checked })} />
          Switch layouts automatically when a game comes to the front
        </label>
      </fieldset>
    </>
  );
}
