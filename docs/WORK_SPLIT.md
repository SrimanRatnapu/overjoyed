# Winter break work split (Dec 11 – Jan 4)

**Goal for Jan 4:** a working demo of the *framework*. That means:
1. The app opens and works **with the keyboard only**: pick a layout, change the theme, change the text size.
2. Hovering the **on-screen dial** plays **Shotgun King** through the virtual Xbox controller.
3. A **gamepad** (standing in for a Quadstick) works as a second input in the same layout.
4. Switching to Notepad switches to the keyboard-test layout **automatically**.
5. Core tests pass, the README explains how to add a module, and there's a short demo video.

## Who does what

**Person A** (around all break, ~15 h/week) owns the critical path. The demo must not depend on Person B.
**Person B** (mostly on vacation, ~6 h total) gets self-contained tasks that are done in short sessions and
don't block anyone. If a B task isn't merged by its deadline, A picks it up. That's planned for, not a failure.

### Person A

| # | Task | When | Done when |
|---|---|---|---|
| A1 | **Get it building on Windows.** Install the .NET 10 SDK, VS and ViGEmBus. Fix compile errors, run tests, run the Notepad test. Push and invite B. | Dec 11–14 | `dotnet test` is green and W/D/S/A appear in Notepad |
| A2 | **Verify outputs.** Keyboard into Notepad, mouse clicks, and the virtual Xbox pad (check it in Windows' "Set up USB game controllers" or a gamepad tester site). | Dec 15–17 | Every control in `XboxOutput` checked by hand |
| A3 | **Polish the dial overlay.** Let the user move and resize it and remember where. Add a dwell option. Test that it never steals focus from a game. | Dec 17–21 | The dial can be used while the game keeps focus |
| A4 | **Auto-switch per game** (`ForegroundWatcher` TODO). | Dec 21–23 | Focusing Notepad switches layouts with no clicks |
| A5 | **Play Shotgun King.** Confirm its controller mapping and process name, then fix `layouts/shotgun-king.json`. Play it with the dial and fix what's awkward. Wire in B's processors if they're merged. | Dec 26–30 | One full run of the game played with the dial |
| A6 | **Simple layout editor.** A list of bindings in the main window. Add/remove a binding with dropdowns (trigger, output, control, behavior), then save. Fully keyboard-usable. | Dec 29 – Jan 1 | A new layout made without editing JSON |
| A7 | **Accessibility pass.** Keyboard-only walkthrough, Narrator, high contrast, biggest text size, Accessibility Insights FastPass. Fix issues. | Jan 1–2 | No FastPass failures; checklist in the README holds |
| A8 | **Demo.** Merge B's work, record a 3-minute video, update the README, send it to Anthony. | Jan 3–4 | Video and repo link sent |

### Person B

| # | Task | When | Size | Done when |
|---|---|---|---|---|
Full specs, including the exact behaviour and the tests to write, are in **[PERSON_B_TASKS.md](PERSON_B_TASKS.md)**.
Stubs already exist, so each task starts with a file to fill in. Do them in order and stop whenever you run out of time.

| # | Task | Runs on | Size | Deadline |
|---|---|---|---|---|
| B0 | **Get set up.** Clone, read the README and `Modules.cs`, run the Core tests | Any OS | ~1 h | Before leaving |
| B1 | **CI:** a GitHub Actions build + test on every PR | Any OS | ~1 h | Dec 18 |
| B2 | **Gamepad / Quadstick input module** (XInput), plus a unit-tested button-diff class in Core | Windows + pad | ~3–4 h | Dec 30 (else A takes it) |
| B3 | **Stick shaping processor**: dead zone, response curve, smoothing (accessible aim v1) | Any OS, offline | ~2 h | Jan 2 |
| B4 | **Debounce processor**: tremor filter with a fake clock in tests | Any OS, offline | ~1.5 h | Jan 2 |
| B5 | **Layout validator**: clear errors for typos in layout files | Any OS, offline | ~1.5 h | Jan 2 |
| B6 | *(Stretch)* **Automated accessibility test** with Axe.Windows, added to CI | Windows | ~2 h | Any time |

If B gets past B2, A wires the processors (B3, B4) and the validator (B5) into `MainWindow` during A5/A6. They make
the demo stronger but aren't required for it.

## How we work together

- **One branch + PR per task** (`b3-stick-shaping`, `a3-dial-overlay`...). A reviews B's PRs within a day.
- **Don't change `Modules.cs` (the interfaces)** without a message to the other person first. Everything plugs into them.
- **One async check-in a week.** Three bullets in the group chat: done, next, stuck on.
- **Short on time? Cut in this order:** A6 editor (edit JSON instead) → A4 auto-switch → dwell in A3.
  Never cut: keyboard-only use (A7), tests, or the Shotgun King run (A5).

## After the break (winter/spring, for planning only)

Accessible aim v2 (aim assist, slow-down near targets, building on B3) · blink input (webcam) · Quadstick-specific profiles · Switch output (8BitDo Micro, port from the classic app) ·
serial output for the magnet board · loading modules from a folder · testing sessions with the gaming club.
