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
| A5 | **Play Shotgun King** with the dial plus B's layout. Fix what's awkward. Try an `IProcessor` for "hold a direction = keep moving" if needed. | Dec 26–30 | One full run of the game played with the dial |
| A6 | **Simple layout editor.** A list of bindings in the main window. Add/remove a binding with dropdowns (trigger, output, control, behavior), then save. Fully keyboard-usable. | Dec 29 – Jan 1 | A new layout made without editing JSON |
| A7 | **Accessibility pass.** Keyboard-only walkthrough, Narrator, high contrast, biggest text size, Accessibility Insights FastPass. Fix issues. | Jan 1–2 | No FastPass failures; checklist in the README holds |
| A8 | **Demo.** Merge B's work, record a 3-minute video, update the README, send it to Anthony. | Jan 3–4 | Video and repo link sent |

### Person B

| # | Task | When | Size | Done when |
|---|---|---|---|---|
| B0 | **Get set up.** Clone, read `README.md` and `src/Overjoyed.Core/Modules.cs`, run `dotnet test tests/Overjoyed.Core.Tests` (works on a Mac too). | Before leaving / first free evening | ~1 h | Tests run on your machine |
| B1 | **Shotgun King layout.** Find the game's controller controls (in the game's settings or by testing with a real pad) and its process name (Task Manager → Details). Fix `layouts/shotgun-king.json` and write the controls in a comment at the top. | By **Dec 23** | ~1–2 h | PR merged; A can play using it |
| B2 | **Gamepad / Quadstick input module.** Follow the TODO in `src/Overjoyed.Modules.Windows/GamepadInput.cs`. Put the dead-zone maths in Core with a unit test. Needs Windows plus any Xbox-style controller. | By **Dec 30** (else A takes it) | ~3–4 h | Pressing A on a real pad presses A on the virtual pad |
| B3 | *(Stretch)* **Automated accessibility test.** An xUnit test that opens MainWindow and runs Axe.Windows on it. | Any time | ~2 h | The test fails if a control has no name |

## How we work together

- **One branch + PR per task** (`b1-shotgun-king-layout`, `a3-dial-overlay`...). A reviews B's PRs within a day.
- **Don't change `Modules.cs` (the interfaces)** without a message to the other person first. Everything plugs into them.
- **One async check-in a week.** Three bullets in the group chat: done, next, stuck on.
- **Short on time? Cut in this order:** A6 editor (edit JSON instead) → A4 auto-switch → dwell in A3.
  Never cut: keyboard-only use (A7), tests, or the Shotgun King run (A5).

## After the break (winter/spring, for planning only)

Accessible-aim processor · blink input (webcam) · Quadstick-specific profiles · Switch output (8BitDo Micro, port from the classic app) ·
serial output for the magnet board · loading modules from a folder · testing sessions with the gaming club.
