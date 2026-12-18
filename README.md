# Overjoyed: Accessible Play Hub (web interface)

The HTML/JavaScript side of Overjoyed, the Jett Foundation's accessible play platform. Any input (an on-screen dial,
a gamepad, a Quadstick, a switch, voice, eye gaze...) drives any game on the PC, through layouts the player designs.

**We build the website. Anthony's C# .NET MAUI app hosts it and presses the buttons.** The games run outside the
hub: Overjoyed's JavaScript decides what to press, and tells the C# app to press it.

## How it fits together

```
ACCESSIBLE INPUT SOURCES      mouse · switches · gamepads · voice · eye gaze · face gestures · game telemetry
          │
          ▼
OVERJOYED INPUT FRAMEWORK     input detection · trigger configuration · event normalization · conditions · mappings
          │                   (ours, in TypeScript)
          ▼
HTML / JAVASCRIPT INTERFACE   module system · controller designer · user settings and profiles
          │                   (ours: a website shown inside the MAUI app)
          ▼  bridge messages (docs/BRIDGE_API.md)
C# .NET MAUI HELPER APP       API bridge · input execution · hardware · device communication · storage
          │                   (Anthony's)
          ▼
GAME / PLAY EXPERIENCE        keyboard · gamepad (virtual Xbox) · Nintendo Switch · other outputs
```

- An **input module** (JavaScript) reports what the player did as a **signal**, e.g. `dial.north` pressed.
  Inputs the browser can't read (or can't read while a game has focus) come from the C# app as signals too.
- **Processors** can change or drop signals: dead zone, smoothing, tremor debounce, dwell.
- The **layout** (made in the controller designer) says what each trigger does: which output, which control, and
  how (Hold / Tap / Toggle).
- The **engine** turns that into bridge messages (`press xbox A`), and the **C# app** does them.
- On a Mac, a **mock bridge** stands in for the C# app and shows what would have been pressed, so all of this can
  be built and tested without Windows.

## Who owns what

| Part | Owner | Runs on |
|---|---|---|
| Input framework, engine, processors, layouts (`src/core`, no DOM) | us | anywhere, unit-tested in Node |
| Input modules that use browser APIs (`src/modules`) | us | the browser / WebView |
| Hub screens: Home, Modules, Controller Designer, Settings, Profiles, Help (`src/ui`) | us | the browser / WebView |
| The bridge's JavaScript side and the mock (`src/bridge`) | us | the browser / WebView |
| The bridge's C# side, key and mouse presses, the virtual Xbox pad, Switch output, storage, foreground-game detection | Anthony | Windows |

The message list between the two halves is a **draft for Anthony to agree**: [docs/BRIDGE_API.md](docs/BRIDGE_API.md).

## Status (Dec 18)

- **The plan changed on Dec 16.** We first built a full C# / WPF app. Anthony now wants the interface as a website in
  his MAUI app, so that app was removed from this repo. **It's kept at commit
  [`d229e3f`](https://github.com/SrimanRatnapu/overjoyed/tree/d229e3f417d3dd89c0c8b3860a8524d26120cf54)**:
  the reference for the port, and Anthony is welcome to reuse its Windows output code. It never ran on Windows.
- **The web hub runs** in a browser against the mock bridge: the engine, dial, gamepad and switch inputs, the module
  system, all six screens (Home, Modules, Controller designer, Settings, Profiles, Help), profiles with
  export/import, and auto-switching. 72 unit tests and 12 browser tests pass, with no axe failures in any theme.
- **Not done:** Person B's tasks (B1–B4, stubs in place), the Windows check (A2: `spikes/background.html`), screen
  reader checks by a person, and anything on Anthony's side. Details per task in
  [PERSON_A_PLAN.md](docs/PERSON_A_PLAN.md).
- **We have Windows only until Jan 4.** Anything that needs Windows happens before then.

## Folders

| Folder | What's in it |
|---|---|
| `src/core` | Signals, engine, layouts and their validator, processors, dial logic, profiles, the module registry. Plain TypeScript, no DOM, timers passed in, so it tests in Node. |
| `src/app` | `Hub`: ties the bridge, engine, modules, profiles and layouts together for the screens |
| `src/modules` | Input modules: on-screen dial, keyboard and switches, gamepad, inputs from the C# app; later voice and eye gaze |
| `src/bridge` | The bridge interface, the WebView transport and the mock bridge |
| `src/ui` | The hub screens (React) |
| `e2e/` | Playwright tests: keyboard-only journeys and axe-core accessibility scans |
| `layouts/` | Sample layouts (JSON with `//` comments allowed; a misspelled property is an error) |
| `spikes/` | Throwaway test pages, e.g. the Windows background-input check (A2) |
| `docs/` | Plans, the stack decision, the bridge API, ML ideas |

## Getting started (any OS)

1. Install Node.js 22 LTS or newer.
2. `npm install`, then `npm test` (unit tests) and `npm run e2e` (browser and accessibility tests). The first
   `npm run e2e` on a new machine needs `npx playwright install chromium`.
3. `npm run dev` and open the address it prints. Outside the MAUI app the mock bridge is used: the panel at the
   bottom shows what's held and every message that would go to C#, and can pretend a game came to the front.
4. `npm run build` makes the static site in `dist/` for Anthony's app (it works from any folder).
5. **The Windows check (A2):** on Windows, `npm run dev`, then open `/spikes/background.html` in Edge.

GitHub Actions runs the type check, unit tests and browser tests on every push.

## Accessibility rules (non-negotiable)

- Everything works with the **keyboard alone** (Tab, arrows, Enter, Esc). Focus is always visible.
- Every control has a **name a screen reader reads**. Use real elements (`button`, `label`, `select`) before ARIA;
  custom widgets (the dial, sliders, drag-and-drop) use React Aria or follow the ARIA Authoring Practices.
- **Colours only through theme variables** (CSS custom properties). Every theme defines every variable. Windows
  high contrast (`forced-colors`) must work.
- **Text scales**: the text size setting and browser zoom up to 200% never cut anything off.
- **Status changes are announced** through one live region ("Started", "Layout switched to Shotgun King").
- The dial never needs a precise click: hover works, dwell waits before pressing, and short twitches across a
  slice's edge are forgiven.
- **No interaction steals focus from the game.** The hub must be usable by hovering, without clicking into it,
  while a game is in front.
- `npm run e2e` runs axe-core on every screen. Also check with NVDA or Narrator (Windows, before Jan 4) and
  VoiceOver (Mac) before calling a screen done.

## Rules the engine keeps (learned the hard way in the C# version)

- **Nothing stays stuck.** Stop, a layout switch, a module error, or the page closing releases everything held.
  The C# side also releases everything if the page stops sending its heartbeat.
- **Taps are timed by the C# side**, not by JavaScript timers: browsers slow timers down in background windows, and
  a game reads input once a frame, so a tap must be held ~50 ms and spaced ~40 ms from the next.
- **Two triggers on the same control:** it stays down until both let go.
- **Switching layouts:** a control held in both stays down without a break; taps and toggles aren't repeated.

## Conventions

- Trigger ids: `moduleId.name` (`dial.north`, `gamepad.A`). Ids and control names ignore letter case.
- Coordinates: `-1..1`, **+Y is down** (like the screen). The C# side converts for devices that differ.
- Work goes on `main` when `npm run typecheck`, `npm test` and `npm run e2e` are green. Don't change `src/core/modules.ts` (the module
  interfaces) or the bridge messages without telling the team, and Anthony for the bridge.
