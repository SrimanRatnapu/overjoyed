# Person A: implementation plan

A plan for tasks A1–A8 in [WORK_SPLIT.md](WORK_SPLIT.md), written Dec 12.

## Where things stand

- **Dec 14: Claude's part of A1–A4, A6 and A7 is written, tested and on `main`.** A8's README and video script
  are done too. A5 is waiting for you (the game's mapping) and for B's processors.
- **The whole solution compiles**, including the WPF app and the Windows modules: `dotnet build Overjoyed.slnx`
  on Linux gives 0 errors and 0 warnings. `dotnet test Overjoyed.slnx` passes; the few tests that need Windows are
  skipped off Windows.
- **Nothing has run on Windows yet.** Every "You" checklist below is still to do. Problems that only show up when
  the app runs are possible: XAML errors at startup, the overlay, SendInput, ViGEm. Start with A1.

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

**Claude** (done Dec 14)
- **Settings file** (`AppSettings` and `SettingsStore` in Core): dial position and size, dwell time, theme, text size,
  and an `AutoSwitch` flag for A4. Saved to `%AppData%\Overjoyed\settings.json` half a second after a change, and when
  the app closes.
  - A missing file gives the defaults. So does a broken one: the status line says so, and the broken file is kept
    as `settings.json.bad` so a hand-edit typo can be fixed.
  - Settings from a newer version (unknown properties, an unknown theme) are kept and saved again, not lost.
    Values out of range are clamped.
- **Dial section** in the main window, under *Text size*. The theme and text size are now remembered too.
  - *Dial size* slider (Alt+Z), 160–480. The dial changes at once while it shows (running or moving). It's never
    bigger than the screen without the taskbar.
  - *Move dial* toggle (Alt+M). While it's on, the dial shows a dashed ring and the word "Move", and hovering
    doesn't press anything.
    - With the toggle focused, the arrow keys move the dial 10 px (Ctrl+arrow: 1 px) and the status line says where
      it is. Esc ends move mode, wherever the focus is. You can also drag the dial, but you never have to.
    - It works before Start: the dial shows up to be placed, and goes away again when move mode ends.
  - *Dwell time* (Alt+W): Off, 300, 500, 800 or 1200 ms.
- **Placement** (`DialPlacement` in Core, unit-tested). The default is the bottom-right corner of the primary screen,
  24 px from the edges. A saved position is pulled back on screen at startup and when a monitor is plugged in or out.
  The saved position is kept, so the dial returns to the second monitor when it's back (unless you move or resize
  the dial meanwhile).
  - Known limit: "on screen" means inside the box around all monitors. With monitors of different sizes, the dial
    can end up in a corner of that box that no monitor shows. The arrow keys can still bring it back.
- **Dwell** in `DialInput`. Off by default, so nothing changes for existing users.
  - A slice presses only if the pointer is still in it when the dwell time is up. Leaving it first sends nothing.
  - The waiting slice gets an outline and fills from the centre outwards.
  - The timer is a one-shot `TimeProvider` timer, so the tests use a fake clock. The press comes from a timer thread
    and goes through the engine's lock.
- The dial's dead zone now grows and shrinks with the dial.
- The no-focus code is unchanged (`WS_EX_NOACTIVATE`, `ShowActivated="False"`). Dragging is done by hand with mouse
  capture, not `DragMove`, so there's no move loop that could activate the window.

**You (Windows)**
- **Focus test:** focus Notepad, then hover the dial, click it, and drag it in move mode. The caret must keep blinking
  in Notepad, and typing must still go there. Then repeat in Shotgun King.
- With the keyboard only:
  - Start first (or turn on Move dial, so the dial shows), then Alt+Z and the arrow keys: the dial grows and shrinks.
  - Alt+M: the dial shows "Move". The arrow keys and Ctrl+arrow move it, and the status line says where it is.
    Esc ends move mode. Try it once before Start and once while running (hovering must not press anything).
- Drag the dial in move mode.
- Set *Dwell time* to 800 ms, Start, and hover a slice in Notepad. Nothing should type until the slice has filled.
  Leaving early should type nothing, and nothing should stay held.
- Close and reopen the app: the dial's size, place and dwell, the theme and the text size should all be kept.
- All three themes, the smallest dial and the biggest text size: is "Move" readable?
- If you have them: 2 monitors (put the dial on the second one, then unplug it) and 150% display scaling.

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
  - The checkbox is saved in the settings file (wired after the A3 merge).

**You**
- [ ] Pick **Shotgun King**, press Start, then click into Notepad: the layout picker and status switch to
      *Keyboard test (Notepad)* within half a second, with no clicks in Overjoyed. Hover the dial: w, d, s, a appear (lowercase).
- [ ] Alt-tab to another program (Discord, a browser): the layout stays *Keyboard test (Notepad)*.
- [ ] Click back into Overjoyed's window: the layout stays too.
- [ ] Start with **Shotgun King** again, untick the checkbox with Alt+U, click into Notepad: the layout stays
      *Shotgun King*. Tick it again, click into Notepad: now it switches.
- [ ] Narrator reads the checkbox name and state, and the status after a switch.
- [ ] Finish with the checkbox ticked: the setting is saved, and the demo needs it on.
- [ ] If Notepad doesn't switch, check its process name in Task Manager → Details (without `.exe`) and tell Claude.

---

## A5. Play Shotgun King · Dec 26–30

**Status (Dec 14):** waiting. Nothing more to build until you've sent the game's mapping and process name (see the
last section of [OUTPUT_CHECKLIST.md](OUTPUT_CHECKLIST.md)), and B's processors are on `main`. Auto-switch already
ignores ".exe" and spaces in the games list, and the editor (A6) can make the layout without JSON.

**Must decide for the dial to play the game (found by the bug hunt):** the dial has 4 slices, and the shipped
Shotgun King layout uses all 4 for moving, so the dial alone can't shoot. Once the mapping is known, pick one:
- let a layout choose 8 slices (diagonals plus up to 4 actions; needs a `dialSlices` setting in layouts, `DialInput`
  and the dial drawing);
- or play with dial + gamepad (the dial moves, the Quadstick shoots), which the demo already shows;
- or put shooting on a dial slice and move with the gamepad.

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

**Claude** (done Dec 14)
- **Layouts folder fix.** Layouts used to load from the app's own folder, which is read-only under Program Files and
  wiped on rebuild.
  - Your layouts now live in `%AppData%\Overjoyed\layouts`, and every save goes there. The bundled samples next to
    the app still load.
  - A user file with the same file name overrides the sample, so changing a sample saves your own copy. Deleting
    that copy brings the sample back. Samples can't be deleted.
  - Renaming a layout moves it to a file named after its new name and removes the old file (if that fails, it's
    saved anyway and the status line says so). If the file name is taken, by another layout, a broken file or a
    sample, the layout gets "-2", "-3"..., so nothing is ever overwritten. File names are safe on Windows (no "CON",
    no forbidden characters, at most 60 characters). Changing only the capitals of a sample's name keeps one layout.
  - Review fixes: Try it is stopped before any Yes/No question (a key it sends can't answer it), saving with no
    changes does nothing, and the editor fits on the screen.
  - A broken file no longer stops the others loading: the main window names it in the status line.
  - This is all `LayoutStore` in Core, tested with temporary folders.
- **Editor model in Core, unit-tested.**
  - `LayoutDraft` works on a copy of the layout. It has the name, the games as "notepad, ShotgunKing" text (trimmed,
    `.exe` dropped, no repeats), and Add / Update / Remove / Move up / Move down.
  - It knows whether anything changed, and lists the checks before saving: no empty name, no name another layout
    uses (any letter case), scale above 0, and no two bindings with the same trigger, output and control.
  - `LayoutEditorOptions` fills the dropdowns from the real modules. A stick trigger only gets controls that react to
    Move, and a press only gets the others.
  - Inputs now say which triggers are sticks: the new optional `IHasMoveTriggers` (next to `IHasMoveControls`),
    implemented by `GamepadInput`. `BundledLayoutTests` uses it instead of its own list.
- **Edit layouts… window** (Alt+E in the main window, only while stopped).
  - **Change from the plan:** a separate window (like Test outputs) instead of an editor inside the main window. That
    keeps the main window short at big text sizes, and the main window's code stays small.
  - Contents: pick a layout, plus New, Duplicate and Delete. Then the Name and Games fields, and the bindings list
    (rows read like "1. dial.north → keyboard W, Tap").
  - Below that, a form with Trigger, Output, Control, Behavior and Scale, and the buttons Add, Update, Remove,
    Move up, Move down, Try it, Save and Close.
  - Try it reuses the output tester. Keyboard and mouse wait 3 seconds, so you can switch programs. The editor's own
    outputs start on the first Try, and its own keys and clicks are ignored, like in Test outputs.
  - Keys: Enter in the form adds the binding, Delete in the list removes one, Ctrl+S saves and Esc closes.
    Unsaved changes ask Yes / No / Cancel.
  - Problems show in a live status line. After the editor closes, the main window reloads the layouts and keeps
    your layout, following a rename.
  - Added a themed TextBox style.

**You**
- Keyboard only, no mouse:
  - Alt+E. Press New, name the layout, leave Games empty (the *Keyboard test* sample already lists notepad, and
    auto-switch would pick whichever comes first by name), and add 4 dial bindings with the form (Enter adds).
  - Save, close, restart the app, pick your layout, untick "Switch layouts automatically" (Alt+U), Start, and play it
    in Notepad. Tick it again afterwards (the setting is saved).
- Change the *Keyboard test* sample and save it. Delete it in the editor: the original sample should come back.
- Check that the files appear in `%AppData%\Overjoyed\layouts`, and that nothing in the app's folder changed.
- Rename a layout and save: the old file is gone. Close with unsaved changes: you get Yes / No / Cancel.
- Try it with a keyboard key (switch to Notepad within 3 s) and with an Xbox stick (`joy.cpl`).
- Narrator: the list rows, the fields and the status line are read. Then try all three themes and 36 pt text.
- Break a file in the AppData folder by hand: the main window names it, and the other layouts still load.

---

## A7. Accessibility pass · Jan 1–4

**Claude** (done Dec 14: the issues found by reading the code)
- **Drop-down lists and sliders follow the theme.** Windows' own ones stayed light in Dark and High contrast. New
  templates use the theme colours, the thick focus ring and 44 px rows, and keep the normal keyboard behaviour.
  The filled part of a slider shows its value.
- **Narrator can find the dial.** It's called "Overjoyed dial", and its status says what it's doing ("North pressed",
  "Waiting on East", "Move mode"). The dial still never takes focus.
- **Windows high contrast is followed while the app runs,** not only at startup. Turning it off brings back the
  theme you picked. This isn't saved as your choice.
- Lists, check boxes, toggle buttons and text boxes were themed in A2–A6.

**You**
- Run Accessibility Insights FastPass on the main window, Test outputs and Edit layouts. Then a keyboard-only
  walkthrough, Narrator, all three themes, and the biggest text size (36 pt) in each window. Send the findings and
  Claude fixes them.
- Specifically check the new templates, which can only be checked on Windows:
  - Drop-down lists: they open with Alt+Down or F4, the arrows move, the open list is themed, and Narrator reads the
    chosen item.
  - Sliders: the arrow keys move them, they can be dragged, and the value is visible in every theme.
- Narrator: with the dial showing, use scan mode (Caps Lock + Space) to find "Overjoyed dial" and hear its status.
- Turn Windows' high contrast on and off (Left Alt + Left Shift + Print Screen) while the app is open.
  With it on, the app should use *your* Windows high contrast colours (try HC White and HC Black), and follow a
  switch between them.
- Added by the second bug hunt, to check on Windows:
  - The status line is a strip at the bottom of every window, always visible, at every text size.
  - Push the text size up with the arrow keys: the slider stays in view. Add 5 bindings with Enter in the editor:
    the focused field stays in view.
  - At 200 % display scaling, every window fits on the screen.
  - Start a second copy of Overjoyed: it says the first is already open, and closes.
  - Narrator: "There are no layouts yet..." is read when the editor first opens with no layouts; auto-switch
    messages are read while the game is in front.

**Optional:** if B hasn't done B6, Claude can add the Axe.Windows test so `dotnet test` on Windows catches regressions.

---

## A8. Demo · Jan 5–6

**Claude**
- Check that B's work is on `main` and its tests pass. *(Jan 5)*
- Done Dec 14: the README covers adding a module, where layouts and settings are saved, and the new windows.
  [DEMO_SCRIPT.md](DEMO_SCRIPT.md) has the 3-minute script and a draft of the message to Anthony.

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
