# Stack decision

**Decision (Dec 17): a TypeScript website, built with Vite and React, shown inside Anthony's C# .NET MAUI app.**
All Windows work (pressing keys, the virtual Xbox pad, Switch output, files, knowing which game is in front) is done
by the MAUI app, which we talk to through bridge messages ([BRIDGE_API.md](BRIDGE_API.md)).

## What changed

On Dec 11 we picked C# / WPF for everything ([the old decision](https://github.com/SrimanRatnapu/overjoyed/blob/178ade7e964c0d25dfe321955a0933ca5e44d448/docs/STACK_DECISION.md)).
On Dec 16 Anthony asked for the interface as an HTML/JS website that his C# app embeds, and sent the architecture
in the README: input framework → HTML/JS interface → C# MAUI helper app → game. Games run **outside** the hub, and
"the API tells C# to press buttons".

This suits us: nobody on the team has Windows after Jan 4, and a website can be built and tested on a Mac.

## Choices

| Question | Choice | Why |
|---|---|---|
| Language | **TypeScript** | Types catch broken signal and layout shapes before runtime, and the bridge messages get one typed definition. Builds to plain JS for Anthony's app. |
| Build | **Vite** | Fast dev server, builds a static folder the MAUI app can serve from its package or a URL. |
| UI | **React** with **React Aria** for custom widgets | React Aria gives keyboard and screen-reader behaviour that's already right for sliders, list boxes, tabs and drag-and-drop, which the controller designer needs. React is the most documented option for a student team. |
| Unit tests | **Vitest** | Same config as Vite; runs `src/core` in Node with a fake clock. |
| Browser and accessibility tests | **Playwright** + **@axe-core/playwright** | Keyboard-only journeys and axe scans of every screen, in Chromium (the engine behind WebView2, which MAUI uses on Windows). Runs on a Mac and in CI. |
| Layout files | JSON with `//` comments (`jsonc-parser`) | The same format as the C# version, so the samples still load. |

## How the code is split

- **`src/core` has no DOM and no timers of its own.** The engine, layouts, processors and dial maths take a clock
  as an argument, so they're tested in Node, fast and exactly, like the C# Core was.
- **Only `src/bridge` knows how messages reach C#.** The transport (WebView2 `postMessage`, MAUI `HybridWebView`, or
  whatever Anthony picks) lives in one file. Everything else talks to a `Bridge` interface, which the mock bridge also
  implements.

## Risks

- **Input while a game has focus (biggest).** The hub is a window behind or beside the game. Browsers may stop
  reading gamepads, pause the camera, or slow timers in a window that isn't focused or isn't visible. Task A2 checks
  this on Windows before Jan 4. Whatever the browser can't do in the background, the C# app sends as input signals
  (the bridge already allows it).
- **The on-screen dial over a game.** It must stay on top and never take focus. That's a window Anthony's app would
  create (always on top, no activate); it can show our dial page. Agree this with Anthony.
- **Timing.** JavaScript timers in a background window can fire late (up to a second when hidden). So taps are
  timed in C# (`output.tap`), and the C# app releases everything if our heartbeat stops.
- **Unknowns on Anthony's side:** the MAUI version, how the page is loaded (packaged files or a hosted URL), and
  when a first version of the bridge will be ready. Until then we build against the mock.
- **Voice and eye gaze in WebView2.** The Web Speech API may not work inside WebView2. Camera-based eye gaze and face
  gestures (e.g. MediaPipe in the browser) should, but need camera permission handled by the MAUI app.

## What we keep from the C# version

The engine's rules (README, "Rules the engine keeps"), the dial with dwell, grace time and edge forgiveness, the
layout format, the processor specs, the accessibility rules, and the ML ideas in [ML_EXPLORATION.md](ML_EXPLORATION.md).
The C# code and its ~4,900 lines of tests are the reference when porting: see commit
[`178ade7`](https://github.com/SrimanRatnapu/overjoyed/tree/178ade7e964c0d25dfe321955a0933ca5e44d448).
