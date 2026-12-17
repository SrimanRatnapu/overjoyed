# Winter break work split (Dec 17 – Jan 6), revised

Revised Dec 17, after Anthony asked for the interface as a website inside his C# .NET MAUI app (see
[STACK_DECISION.md](STACK_DECISION.md)). The C# / WPF plan from Dec 11 is replaced; its code is kept at commit
[`d229e3f`](https://github.com/SrimanRatnapu/overjoyed/tree/d229e3f417d3dd89c0c8b3860a8524d26120cf54) as a
reference.

**Two dates matter:**
- **Jan 4:** we go back to school and **lose Windows**. Anything that needs Windows (A2, the Windows screen reader
  checks in A7) is done by then.
- **Jan 6:** the demo to Anthony.

## Goal for Jan 6

A working demo of the **web hub**, running in a browser with the mock bridge (and in Anthony's app, if his bridge
is ready by then):

1. The hub works with the **keyboard alone**: Home, Modules, Settings (theme, text size), Profiles, Help.
2. Hovering the **on-screen dial** with the Shotgun King layout sends the right presses, shown by the mock bridge
   (as a controller lighting up if B4 is done, otherwise as its message log).
3. A **gamepad** works as a second input in the same layout.
4. A layout switches **automatically** when the game in front changes (from the bridge's `foreground.changed`;
   the mock has a button to pretend).
5. A new layout is made in the **controller designer**, and a profile is exported and imported again.
6. `npm test` and `npm run e2e` pass, with no axe failures, and the README explains how to add a module.

**Not on our critical path:** Anthony's C# side. We build against the mock. If his bridge answers `hello` and
`output.press` before Jan 4, we test end to end on Windows.

## Who does what

**Person A** (around all break, ~15 h/week) owns the critical path. As before, Claude writes most of the code in a
cloud session (which can now run the whole app and its browser tests itself), and A's time goes into the Windows
checks, real devices, screen readers, talking to Anthony, and the demo. Details:
[PERSON_A_PLAN.md](PERSON_A_PLAN.md).

**Person B** (mostly on vacation, ~6 h total) gets small, self-contained tasks in `src/core` that work on any
laptop and need no Windows and no controller. Specs and tests: [PERSON_B_TASKS.md](PERSON_B_TASKS.md). If a B task
isn't on `main` by its deadline, A picks it up. That's planned for, not a failure.

### Person A

| # | Task | When | Done when |
|---|---|---|---|
| A1 | **Set up the web project and send the bridge draft.** Vite + React + TypeScript, Vitest, Playwright + axe, the folders in the README, the `Signal`/`Processor` types and B's stub files, the mock bridge. Send [BRIDGE_API.md](BRIDGE_API.md) to Anthony. | Dec 17–19 | `npm test` and `npm run e2e` green on a Mac; B can start; Anthony has the draft |
| A2 | **Windows check: what works in a background window.** In Edge (and Anthony's app, if it exists), with Notepad in front: do gamepad, hover, timers, camera and keyboard still reach our page? Does hovering steal focus? | Dec 19–23 | A short results table in this doc; [BRIDGE_API.md](BRIDGE_API.md) says which inputs C# sends |
| A3 | **Engine and layouts in TypeScript.** Port the engine, layout loading and the dial logic (dwell, grace, edge forgiveness) from the C# version, with its tests. | Dec 20–27 | Ported tests pass; the sample layouts load |
| A4 | **Module system and first inputs.** The module API (enable/disable, per-module settings, errors contained), plus the dial, keyboard/switch and gamepad inputs. | Dec 26–30 | Dial and gamepad drive the mock bridge in one layout |
| A5 | **Hub screens, settings and profiles.** Home, Modules, Settings, Profiles, Help; themes, text size, high contrast; profiles saved through the bridge, export/import; auto-switch. | Dec 28 – Jan 1 | Goals 1, 4 and the profile half of 5 work keyboard-only |
| A6 | **Controller designer.** Make and edit layouts: bindings with drop-downs, the dial's slices, Try it. Uses B3's validator. | Dec 30 – Jan 2 | A new layout made without editing JSON |
| A7 | **Accessibility pass.** Keyboard-only, axe on every screen, 200% zoom, forced colours; NVDA or Narrator on Windows by **Jan 4**, VoiceOver after. | Jan 1–4 | No axe failures; README rules hold |
| A8 | **Demo.** Write the script, record ~3 minutes, send it with the repo link. | Jan 5–6 | Video and repo link sent |

### Person B

| # | Task | Size | Deadline |
|---|---|---|---|
| B0 | **Get set up.** Clone, `npm install`, `npm test`, read the README and `src/core/signal.ts` | ~0.5 h | After A1 lands (Dec 19) |
| B1 | **Debounce processor** (tremor filter), with a fake clock in tests | ~1.5 h | Jan 4 |
| B2 | **Stick shaping processor**: port B's own C# version (done Dec 16) and its tests | ~1 h | Jan 4 |
| B3 | **Layout validator**: clear errors for typos in layouts | ~1.5 h | Jan 2 (A6 uses it) |
| B4 | *(Stretch)* **Output preview** for the mock bridge: a controller picture that lights up | ~2 h | Any time |

B1–B3 were B's tasks in the C# plan too. Stick shaping was finished in C# on Dec 16 (PR #1), so B2 is a port;
the other specs carry over almost unchanged.

## What we need from Anthony

| What | By | If late |
|---|---|---|
| Answers to the questions at the end of [BRIDGE_API.md](BRIDGE_API.md), and agreement (or changes) to the messages | Dec 23 | We keep building on the draft; only `src/bridge/webview.ts` changes later |
| A MAUI build that loads our page and answers `hello` and `output.press` | Jan 3 (our last Windows day) | The demo uses the mock bridge; end-to-end testing moves to whoever has Windows |

## How we work together

- **Push straight to `main`** when `npm test` and `npm run e2e` pass. Pull first.
- **Don't change `src/core/modules.ts` or `src/core/signal.ts`** (the module interfaces) without a message to the
  others first. Bridge messages: tell Anthony too.
- **One async check-in a week** in the Discord: done, next, stuck on. Include Anthony.
- **Short on time? Cut in this order:** A6 designer (edit the JSON instead) → profile export/import → gamepad
  input. **Never cut:** A2 before Jan 4, keyboard-only use, the "nothing stays stuck" rules, tests.

## After the break (for planning only)

Voice, eye gaze and face-gesture inputs · Switch output (with Anthony) · conditions in layouts ("only while X is
held", "only in this game") · adaptive dwell and Claude-suggested layouts ([ML_EXPLORATION.md](ML_EXPLORATION.md)) ·
play experiences built on the module API · testing sessions with the gaming club.
