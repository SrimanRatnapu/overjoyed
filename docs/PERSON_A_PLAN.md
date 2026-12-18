# Person A: plan (web version)

The details behind tasks A1–A8 in [WORK_SPLIT.md](WORK_SPLIT.md). Revised Dec 17; replaces the C# plan of Dec 12.

## Where things stand (Dec 18)

Claude's part of A1 and A3–A7 is written and tested in Chromium. What's left is mostly yours: things that need
Windows, a device, a screen reader, or Anthony.

| Task | Claude's part | Your part, still to do |
|---|---|---|
| A1 | ✅ Project, mock bridge, B's stubs, CI | Run it on your Mac; **send BRIDGE_API.md to Anthony**; tell B to start |
| A2 | ✅ `spikes/background.html` | **On Windows, before Jan 4.** Fill in the results table below |
| A3 | ✅ Engine, layouts, dial, auto-switch, with tests | Read the engine rules; say if anything should feel different |
| A4 | ✅ Module registry, dial, keys/switches, gamepad, inputs from C# | Try a real gamepad on your Mac (`npm run dev`) |
| A5 | ✅ All six screens, settings, profiles, export/import | Keyboard-only walkthrough |
| A6 | ✅ Controller designer (uses B3's validator once it exists) | Make a layout keyboard-only with a screen reader on |
| A7 | ✅ axe on every page in every theme and at 200% text; keyboard journeys | **NVDA or Narrator on Windows by Jan 4**, VoiceOver after |
| A8 | Not started: the script waits for A2 and Anthony | Record and send |

Not built yet, on purpose: the dial as its own always-on-top page for Anthony's overlay window (waits for his answer
to question 3), Windows high contrast checked by a person, and the processors from B1/B2 wired into the engine
(the hub adds them once they stop throwing "not done yet").

## How we split the work

Same as before: **Claude writes the code** in a cloud session, and **you** test what needs a person, a device or
Windows. The difference is that Claude can now run the whole hub in a real browser (Chromium, the engine inside
WebView2), run the axe scans and keyboard journeys, and take screenshots. So far fewer bugs wait for your testing.

Your time goes into:
- **A2 on Windows before Jan 4.** It's the one thing nobody can do after that.
- Real devices: a gamepad or Quadstick, switches, the camera later.
- Screen readers: NVDA or Narrator (Windows, before Jan 4) and VoiceOver (Mac).
- Talking to Anthony on Discord, and the demo.

---

## A1. Set up the web project and send the bridge draft · Dec 17–19

**Claude:**
- Vite + React + TypeScript (strict), Vitest, Playwright with `@axe-core/playwright`, ESLint with
  `eslint-plugin-jsx-a11y`. Scripts: `dev`, `build`, `test`, `e2e`, `lint`.
- The folders in the README. In `src/core`: `signal.ts`, `modules.ts`, `layout.ts`, `builtins.ts` (the known
  triggers and outputs, for the validator and the designer), and **B's stubs** (`processors/debounce.ts`,
  `processors/stickShaping.ts`, `layoutValidator.ts`, `src/ui/OutputPreview.tsx`) that compile and throw
  "not done yet".
- `src/bridge`: the `Bridge` interface (typed messages from [BRIDGE_API.md](BRIDGE_API.md)), `mock.ts` (records
  every message, answers like the C# app would, keeps the pressed state), and `webview.ts` (empty until Anthony picks
  the transport). The app uses the mock when it isn't inside the MAUI app.
- A placeholder Home screen with one axe test, so `npm run e2e` has something to check.
- `.gitignore` for Node, and a GitHub Actions workflow that runs `npm test` and `npm run e2e` on each push.

**You:**
- Clone on your Mac, `npm install`, `npm test`, `npm run dev`. Tell B they can start.
- **Send [BRIDGE_API.md](BRIDGE_API.md) to Anthony on Discord**, pointing at the questions at its end.

---

## A2. Windows check: what works in a background window · Dec 19–23 (must be before Jan 4)

The hub is a window **beside or behind** the game. This check decides which inputs JavaScript can read and which
the C# app must send.

**Claude** writes `spikes/background.html`: one page that logs, with timestamps, gamepad state, pointer moves, key
presses, timer accuracy (a 16 ms interval: how late does it fire?), `document.visibilityState` and `hasFocus()`,
camera frames per second, and whether `SpeechRecognition` exists. It shows a summary and can copy it as text.

**You, on Windows**, open it in **Microsoft Edge** (same engine as WebView2), and in Anthony's app if he has a
build. For each case, note what still works:

| Case | How |
|---|---|
| Focused | Click the page. Baseline. |
| Beside Notepad, Notepad focused | Two windows side by side, click into Notepad, then hover the page and use the gamepad. Does Notepad keep focus while you hover? |
| Behind a game, windowed | Shotgun King (or any game) windowed on top of part of the page. |
| Fully covered | A maximized window over the page. Wait 1 minute (browsers slow covered pages more over time). |
| Minimized | Minimize the page's window. |
| Virtual pad | If Anthony's app (or the old C# app at `d229e3f`) can create the virtual Xbox pad: how does it show up in the page's gamepad list next to a real pad? |

**Also while you're on Windows:** confirm Shotgun King's process name (Task Manager → Details, without `.exe`)
and its controller mapping, for the TODO in `layouts/shotgun-king.json`. After Jan 4 nobody can check it.

Write the results into a table at the end of this section, then Claude updates "Which inputs come from where" in
[BRIDGE_API.md](BRIDGE_API.md) and tells Anthony.

**If the gamepad or timers stop in the background** (likely when covered or minimized), that's fine: those inputs
come from C# as `input.signal`, and the heartbeat timeout is set to cover the slowdown. **If hovering takes focus
from the game**, the dial must be a no-activate window in Anthony's app (question 3 in BRIDGE_API.md).

Results: *(to fill in)*

---

## A3. Engine and layouts in TypeScript · Dec 20–27

**Claude** ports from the C# version (commit `d229e3f`, `src/Overjoyed.Core`), with its tests:

- **`layout.ts` / `layoutStore.ts`:** load layouts as JSON with `//` comments; a misspelled property is an error; a
  bad file is named and the others still load. User layouts come from the bridge's storage; samples from
  `layouts/`. Changing a sample saves the user's own copy.
- **`engine.ts`:** signals → processors → the active layout's bindings → bridge messages. The rules, all with
  tests:
  - Hold (default), Tap (`output.tap`, timed in C#), Toggle (first press holds, next releases).
  - Two triggers on one control: it's released only when both have let go.
  - Stick moves scaled by `scale`; several sources on one stick add up, clamped.
  - **Stop, a layout switch, a module error and `pagehide` release everything held**, and stop the heartbeat.
  - Switching layout: a control held in both stays down without a break; holds and sticks still active carry into
    the new layout; taps and toggles aren't repeated.
  - Signals after Stop are ignored. Bridge errors go to the status line; the other bindings keep working.
  - A heartbeat every 500 ms while running.
- **`dial.ts`:** slices from pointer position (4 named `dial.north`...`dial.west`, or `dial.sliceN`), the centre dead
  zone, dwell (0 = off, max 1 minute) with progress for drawing, grace time when the pointer briefly leaves,
  and 8° edge forgiveness so twitches across a slice's edge don't flip slices.
- **`autoSwitch.ts`:** on `foreground.changed`, switch to the layout whose `games` lists that process (ignoring case
  and `.exe`); never react to the hub itself; can be turned off.

Everything takes a `Clock`; tests use a fake one. Port the C# tests' cases (`EngineTests`, `DwellTests`,
`AutoSwitcherTests`, `LayoutStoreTests`), not their code.

**You:** read the engine rules and say if a rule doesn't match how you want the hub to feel.

---

## A4. Module system and first inputs · Dec 26–30

The "JavaScript API" in Anthony's poster: how modules plug in. **Claude** writes `src/core/modules.ts`:

```ts
export interface ModuleContext {
  emit(signal: Signal): void;            // inputs: report what the player did
  settings: Readonly<Record<string, unknown>>;
  onSettingsChanged(handler: () => void): () => void;
  report(message: string): void;         // a status message the player sees
}

export interface OverjoyedModule {
  id: string;                            // "dial", "gamepad"; the prefix of its triggers
  name: string;                          // shown to the player
  triggers(): KnownTrigger[];            // for the designer and the validator
  settingsSchema?: SettingField[];       // drawn by the Modules screen as an accessible form
  start(context: ModuleContext): void | Promise<void>;
  stop(): void;                          // no signals after this returns
}
```

- A **registry** that starts and stops modules, lets the player **enable or disable** each one, stores its
  settings in the profile, and **contains errors**: a module that throws is stopped, its held triggers released, and
  the player told; the rest keep running.
- **Native inputs** (from the bridge's `input.signal`) appear as modules like any other.
- First modules:
  - **On-screen dial** (`src/modules/dial`): draws the dial in SVG, feeds pointer positions to `dial.ts`, shows
    dwell progress. Keyboard: arrow keys choose a slice too, so it's testable and usable without a pointer.
  - **Keyboard and switches** (`src/modules/keys`): most adaptive switches type a key (Space, Enter, 1, 2). Triggers
    like `keys.Space`.
  - **Gamepad** (`src/modules/gamepad`): the browser Gamepad API, polled each animation frame; Y flipped so +Y is
    down; a release for everything held when the pad disconnects; LT/RT press above 50%, release below 40%. It must
    skip the virtual Xbox pad Anthony's app creates, or it reads its own output back and the stick locks on. A2
    finds out how that pad shows up in the Gamepad API.

**You:** a gamepad on your Mac with `npm run dev`: dial and pad in the same layout, watch the mock's messages.

---

## A5. Hub screens, settings and profiles · Dec 28 – Jan 1

**Claude**, matching the poster's window: a side navigation with **Home, Modules, Settings, Profiles, Help**.
- **Home:** Start/Stop, the current layout and profile, the status line (one polite live region), and the
  "experiences" tiles from the poster as placeholders for later.
- **Modules:** each module with an on/off switch, its availability ("No gamepad connected"), and its settings form.
- **Settings:** theme (Dark, Light, High contrast; follows Windows high contrast via `forced-colors`), text size,
  dwell time, dial size, "Switch layouts automatically".
- **Profiles:** several players on one PC. A profile holds settings, module settings and layouts. New, rename,
  delete (with confirmation), switch, **export/import** (one JSON file, through `file.save`/`file.open`, or a
  download/upload in a normal browser). An imported file is validated before anything is replaced.
- **Help:** keyboard shortcuts and how the dial works.
- Saved through the bridge's storage (the mock keeps it in `localStorage`).

**You:** a keyboard-only walkthrough of every screen; tell Claude what's awkward.

---

## A6. Controller designer · Dec 30 – Jan 2

**Claude:** the layout editor from the C# version, as a web screen.
- Pick a layout, list its bindings, add or remove one with drop-downs (trigger, output, control, behaviour), only
  offering controls that fit the trigger (a stick for a stick, a button for a press).
- Name and games (process names) for auto-switch.
- **Try it:** runs the binding once through the bridge after a 3 s countdown, so you can click into the game.
- Uses B3's validator; problems listed by binding number. Save, Save as, Delete (user layouts only), Revert.
- Dial options: slice count, size, position.

Later (after Jan 6): drag-and-drop on-screen controllers (buttons, sticks, the dial) that the player designs, as in
the poster.

**You:** make a new layout keyboard-only, with a screen reader on.

---

## A7. Accessibility pass · Jan 1–4

- **Claude:** axe on every screen and dialog, in every theme and at 200% text; keyboard journeys in Playwright
  (start and stop, switch layout, make a layout, export a profile); forced-colours screenshots.
- **You, on Windows by Jan 4:** NVDA (free) or Narrator through each screen in Edge; Windows high contrast on.
  **After Jan 4, on Mac:** VoiceOver.
- Fix what's found. The README's rules must all hold.

---

## A8. Demo · Jan 5–6

- **Claude** writes the script from the goals in WORK_SPLIT.md, once we know what Anthony's side can show.
- **You** record about 3 minutes (QuickTime on the Mac, or OBS) and send the video and repo link to Anthony.
  If his bridge worked end to end on Windows before Jan 4, include that clip.

---

## Order and timing

| Dates | Claude | You |
|---|---|---|
| Dec 17–19 | A1 project, mock bridge, B's stubs, the background test page | Run it on the Mac; send the bridge draft |
| Dec 19–23 | A3 engine port | **A2 on Windows** |
| Dec 24–25 | (break) | (break) |
| Dec 26–30 | A3 finish, A4 modules | Gamepad check on the Mac |
| Dec 28 – Jan 2 | A5 screens, A6 designer | Keyboard-only walkthroughs |
| Jan 1–4 | A7 fixes | **NVDA/Narrator on Windows**, end-to-end test if Anthony's bridge exists |
| Jan 5–6 | Demo script | Record, send |

**If time runs short,** cut in the order in WORK_SPLIT.md: designer → profile export/import → gamepad.

## Open questions

- **Anthony:** the five questions at the end of [BRIDGE_API.md](BRIDGE_API.md).
- **Experiences:** the poster's tiles ("Accessible FPS", "Board Games", "VR"). Who builds them, and do they run
  inside the hub (on the module API) or as outside games? Not needed for Jan 6; ask after the bridge is agreed.
- **Profiles across PCs:** is a profile only on one PC, or should it follow the player (an account, a server)?
