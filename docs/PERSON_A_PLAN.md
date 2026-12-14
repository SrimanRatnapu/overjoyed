# Person A: implementation plan

A plan for tasks A1–A8 in [WORK_SPLIT.md](WORK_SPLIT.md), written Dec 12.

## Where things stand

- **The whole solution compiles**, including the WPF app and the Windows modules: `dotnet build Overjoyed.slnx`
  on Linux gives 0 errors and 0 warnings. `dotnet test Overjoyed.slnx` passes; the 2 tests that load ViGEm are
  skipped off Windows.
- **Nothing has run on Windows yet.** Problems that only show up when the app runs are still possible: XAML errors
  at startup, the overlay's transparency, SendInput, ViGEm.

## How we split the work

Claude works in a Linux cloud session. It can write all the code, compile every project, and run the Core tests.
It can't run the app, use a controller, or play the game.

So each task goes like this:

1. **Claude** writes the code. Anything that isn't Windows-specific (dwell timing, the auto-switch rules, where the
   dial goes on screen, the editor's list operations) goes into `Overjoyed.Core` with unit tests, so most of it is
   tested before you open Windows.
2. **You (Windows)** pull `main`, run it, follow that task's checklist, and say what broke.
3. Claude fixes it. Everything goes straight to `main` once the tests pass; no task branches or pull requests.

Your ~15 h/week then goes into testing on Windows, playing the game and recording the demo, not into writing code.

Nothing here changes the interfaces in `Modules.cs`.

---

## A1. Get it building on Windows · Dec 11–14

**Claude** (done Dec 12)
- `EnableWindowsTargeting` in `Directory.Build.props`, so the full solution builds on Mac and Linux too.
- A new test project, `tests/Overjoyed.Modules.Windows.Tests`. It checks every binding in the bundled layouts
  against the real modules (unknown triggers, outputs and controls, presses bound to sticks), plus key names and
  Xbox control names.
- Layout files with a misspelled property name (`"contorl"`, `"behaviour"`) now fail to load with an error that
  names the file, instead of the binding silently falling back to defaults.
- Xbox control names moved into a strings-only `XboxControls` class, so they can be tested without loading ViGEm.
  The two tests that do need ViGEm run on Windows only.
- README: the status now says "compiles, not yet run on Windows".

**You**
- Install the .NET 10 SDK, VS with *.NET desktop development*, and ViGEmBus.
- Run `dotnet test Overjoyed.slnx`, then F5 the app.
- Notepad test: W/D/S/A should appear when you hover the dial. If something crashes, send Claude the exception
  text from VS's Output window.
- Invite B.

---

## A2. Verify outputs · Dec 15–17

**Claude** (done Dec 12)
- **Test outputs… window** (Alt+O in the main window, only while stopped).
  - Pick an output and a control, then Enter: buttons and keys are held for 1 second; sticks and the cursor move
    up, right, down and left.
  - An optional wait gives you time to switch to Notepad. Stop lets go of everything at once.
  - Every key and click Overjoyed sends is tagged, and the tester ignores tagged input, so its own keys can't
    press its buttons while yours (Stop, Esc) always work.
  - The logic is `OutputTester` in Core, unit-tested with a fake clock. The A6 editor will reuse it for "Try it".
- Outputs now say which of their controls only react to Move: the new optional `IHasMoveControls` interface,
  in its own file (`Modules.cs` is unchanged). It covers the Xbox sticks and the mouse cursor. **Tell B** it exists:
  B2's gamepad module doesn't need it, but the A6 editor will use it.
- **[OUTPUT_CHECKLIST.md](OUTPUT_CHECKLIST.md)**: every control, with what to expect, plus the Shotgun King risk
  check. A test fails if the checklist misses an Xbox or mouse control.

**You**
- Go through [OUTPUT_CHECKLIST.md](OUTPUT_CHECKLIST.md): keyboard in Notepad, mouse, and Xbox in `joy.cpl` or a
  gamepad tester. Pay attention to the stick Y direction: up on the dial should be up in the tester.
- **Test this risk early (15 min):** launch Shotgun King with the virtual pad connected, then move the mouse over
  the dial.
  - Does the game switch to mouse controls, or move its own cursor?
  - Does it lock the cursor inside its window?
  - Does the dial stay visible? It needs borderless/windowed mode, not exclusive fullscreen.

  If any of these happen, A3's design changes, so it's better to know now than on Dec 26.

---

## A3. Polish the dial overlay · Dec 17–21

**Claude**
- **Size and position:** a *Dial size* slider and a *Move dial* mode in the main window. In that mode, arrow keys
  nudge the dial and you can also drag it.
  - Dragging is never the only way, because hover-only users can't drag.
  - Saved to `%AppData%\Overjoyed\settings.json`.
  - On load, the dial is pulled back on screen if its monitor is gone. That's Core maths, unit-tested.
- **Dwell:** a *Dwell time* setting (off, or 200–1500 ms) in `DialInput`. A slice only presses after the pointer
  stays in it for that long, and the slice fills up to show progress. It uses `TimeProvider`, so tests use a fake
  clock. That needs the `Microsoft.Extensions.TimeProvider.Testing` package, which B4 also adds, so whoever is
  first adds it.
- The no-focus code is already there (`WS_EX_NOACTIVATE`).

**You**
- With Notepad focused, hover and click the dial. Notepad must keep focus: the caret keeps blinking and typing
  still goes to Notepad.
- Repeat in the game.
- Try 2 monitors and 150% display scaling if you have them.

---

## A4. Auto-switch per game · Dec 21–23

**Claude** (done Dec 14)
- **`ForegroundWatcher`** is filled in: every 500 ms it reads the process name of the window in front and reports
  it when it changes.
  - Overjoyed's own windows are ignored (by process id).
  - A process it can't read (exited, access denied) is skipped, never crashed on.
  - The timing and rules are `ForegroundPoller` in Core, unit-tested with a fake clock (no async code, like A2's
    `OutputTester`). Names are compared ignoring case, and nothing is reported after Stop.
- **`AutoSwitcher`** in Core holds the rules, unit-tested:
  - A program that a layout lists in `games` switches to that layout, unless it's already active.
  - Any other program keeps the current layout, so alt-tabbing to Discord doesn't drop the game's layout.
  - Overjoyed itself is ignored.
- **Main window:** a *Switch layouts automatically* checkbox (Alt+U, ticked by default) under the layout picker.
  - While running with the box ticked, each switch changes the layout, moves the layout picker to it and says why
    in the status line, e.g. "Notepad is in front: Keyboard test (Notepad)."
  - Unticking stops it straight away; ticking it while running starts it.
  - Check boxes now follow the theme (big box, thick focus ring).
  - The checkbox isn't saved yet: it gets wired to the settings file once that's on `main`.

**You**
- [ ] Pick **Shotgun King**, press Start, then click into Notepad: the layout picker and status switch to
      *Keyboard test (Notepad)* within half a second, with no clicks in Overjoyed. Hover the dial: W/D/S/A appear.
- [ ] Alt-tab to another program (Discord, a browser): the layout stays *Keyboard test (Notepad)*.
- [ ] Click back into Overjoyed's window: the layout stays too.
- [ ] Start with **Shotgun King** again, untick the checkbox with Alt+U, click into Notepad: the layout stays
      *Shotgun King*. Tick it again, click into Notepad: now it switches.
- [ ] Narrator reads the checkbox name and state, and the status after a switch.
- [ ] If Notepad doesn't switch, check its process name in Task Manager → Details (without `.exe`) and tell Claude.

---

## A5. Play Shotgun King · Dec 26–30

**You**
- Find the process name: Task Manager → Details, without `.exe`.
- Write down the game's controller mapping from its settings screen.
- Play.

**Claude**
- Rewrite `layouts/shotgun-king.json` from your mapping. The current bindings are guesses, and Claude won't guess
  the game's controls again.
- Adjust it after each session based on what felt awkward: Hold vs. Tap vs. Toggle, which actions go on the dial,
  and what goes on the gamepad.
- Wire in B's work if it's on `main`:
  - B3 and B4 as processors in the engine, with their settings in the main window.
  - B5's validator before Start, with problems shown in the status text.
- **If B2 (gamepad input) isn't on `main` by Dec 30**, Claude writes it (XInput polling plus a unit-tested `ButtonDiff`
  in Core), and you test it with a pad. The demo's second input can't depend on B.

---

## A6. Simple layout editor · Dec 29 – Jan 1

**Claude**
- **Fix found while planning:** layouts load from, and would save to, the app's own folder. That folder is
  read-only under Program Files and gets wiped on rebuild.
  - Change: user layouts go in `%AppData%\Overjoyed\layouts`, and the bundled samples load alongside them.
  - Saving a renamed layout should also remove the old file.
- **Editor:** in the main window, not a separate app.
  - A list of the layout's bindings, plus a form below it: Trigger, Output, Control, Behavior and Scale.
    The dropdowns are filled from the modules' `Triggers`/`Controls`, so typos are impossible.
  - Buttons: Add, Update, Remove, *Try it* (from A2), Save, and Save as new. Fields for the name and the
    game process names.
  - Uses a ListBox and normal fields, not a DataGrid: DataGrid is hard to use with the keyboard and Narrator.
  - Editing is disabled while the engine is running.
- The list operations and checks live in Core, with tests.

**You**
- With the keyboard only, make a new layout from scratch, save it, restart the app, and play with it.

---

## A7. Accessibility pass · Jan 1–4

**Already found by reading the code** (Claude fixes these first):
- **ComboBox and Slider aren't themed.** They use Windows' own colours, so they don't match Dark or High contrast,
  and the dropdown lists aren't themed either.
- **The dial has no automation peer.** Narrator can't name it or say which slice is active. Add one with a name
  and the current slice.
- **Windows high contrast is only checked once, at startup.** Turning it on while the app runs doesn't switch the
  theme.
- **Text size:** at the 36 pt maximum, the new A3/A4/A6 controls have to fit at the 360 px minimum width. Check
  this in every task, not only at the end.

**You**
- Run Accessibility Insights FastPass, a keyboard-only walkthrough, Narrator, all three themes, and the biggest
  text size. Send the findings and Claude fixes them.

**Optional:** if B hasn't done B6, Claude can add the Axe.Windows test so `dotnet test` on Windows catches regressions.

---

## A8. Demo · Jan 5–6

**Claude**
- Check that B's work is on `main` and its tests pass.
- Update the README: how to add a module, layouts in `%AppData%`, the settings.
- Write a short script for the 3-minute video that follows the five demo goals.
- Draft the message to Anthony.

**You**
- Record the video and send it.

---

## Order and timing

| Dates | Claude | You on Windows |
|---|---|---|
| Dec 12–14 | A1 build fixes | Set up, Notepad test |
| Dec 15–17 | A2 output tester | Check outputs, **Shotgun King risk check** |
| Dec 17–21 | A3 dial size, position, dwell | Focus tests |
| Dec 21–23 | A4 auto-switch | Notepad switch test |
| Dec 26–30 | A5 layout, wire B3–B5, B2 if needed | Play Shotgun King |
| Dec 29 – Jan 1 | A6 editor (+ layouts folder fix) | Make a layout keyboard-only |
| Jan 1–4 | A7 fixes | FastPass, Narrator |
| Jan 5–6 | A8 README, script | Record, send |

**If time runs short,** cut in the order WORK_SPLIT.md gives: A6 → A4 → dwell. With Claude writing the code, the
risk is less about coding time and more about Windows test time. A slow A2/A3 test loop is the thing to watch.

## Open questions

- **Windows PC:** is your Windows machine set up for Claude Code? If so, a session there could also run the app
   and the tests itself.
