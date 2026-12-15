# Overjoyed (new framework)

A from-scratch rebuild of Overjoyed, the Jett Foundation's accessible control app.
The goal is a **framework**: any input (on-screen dial, gamepad, Quadstick, blinks...) can drive any output
(keyboard, mouse, virtual Xbox pad, later Switch or a physical magnet board), using a layout per game.

The earlier versions ([classic](https://github.com/antable93/ClassicOverjoyedOpenSource),
[hub](https://github.com/antable93/OverjoyedAccessibleControlHub)) are treated as MVPs: reference, not a base.

## How it works (in one picture)

```
INPUT modules  ──Signal──▶  PROCESSORS  ──▶  LAYOUT (bindings)  ──▶  OUTPUT modules
"dial.north"                (optional)       dial.north → xbox         keyboard, mouse,
"gamepad.A"                 aim assist,      LeftStick.Up (Hold)       xbox, ...
                            dwell, ...
```

- An **input module** reports what the user did as a `Signal` (e.g. `dial.north` was pressed).
- **Processors** (optional) can change or drop signals: smoothing, aim assist, dwell.
- The **layout** says what each trigger does: which output, which control, and how (Hold / Tap / Toggle).
- An **output module** does it: presses a key, pushes a stick, clicks the mouse.

The `Engine` (in `src/Overjoyed.Core/Engine.cs`) connects all of these. It always releases held
buttons when you stop or switch layouts, so nothing gets stuck.

## Folders

| Folder | What's in it | Runs on |
|---|---|---|
| `src/Overjoyed.Core` | The engine, the module interfaces, layouts, dial logic. No UI. | Any OS |
| `src/Overjoyed.Modules.Windows` | Keyboard/mouse output, virtual Xbox output, gamepad input | Windows |
| `src/Overjoyed.App` | The settings window and the on-screen dial (WPF) | Windows |
| `tests/Overjoyed.Core.Tests` | Unit tests for Core | Any OS |
| `tests/Overjoyed.Modules.Windows.Tests` | Checks the Windows modules' names and the bundled layouts | Any OS (a few tests need Windows) |
| `layouts/` | The sample layouts that ship with the app (JSON, comments allowed; a misspelled property is an error). Your own layouts live in `%AppData%\Overjoyed\layouts` | |
| `docs/` | Stack decision, the winter-break work split, Person B's task specs, Person A's plan | |

## Getting started (Windows)

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Visual Studio 2026 with the
   **.NET desktop development** workload (Visual Studio 2022 can't build .NET 10 projects), or VS Code + C# Dev Kit.
2. Install the **ViGEmBus** driver (needed for the virtual Xbox controller): the latest installer (1.22.0) from
   https://github.com/nefarius/ViGEmBus/releases, then restart. The app still runs without it; only Xbox output is
   disabled.
3. Optional, for testing with a real gamepad and a game: **HidHide** (https://github.com/nefarius/HidHide/releases)
   hides the physical pad from the game, so the game only sees Overjoyed's virtual pad. Without it the game reads
   both, and one press can count twice.
4. Build and test:
   ```
   dotnet build Overjoyed.slnx
   dotnet test Overjoyed.slnx
   ```
5. Run `src/Overjoyed.App` (in Visual Studio, set Overjoyed.App as the startup project, then F5). Pick **Keyboard test (Notepad)**, press Start,
   open Notepad, and hover the dial in the bottom-right corner. You should see W/D/S/A typed.
6. To check each output by hand, press **Test outputs…** and follow [docs/OUTPUT_CHECKLIST.md](docs/OUTPUT_CHECKLIST.md).
7. To change the dial, use the **Dial** section of the main window: *Dial size*, *Move dial* (then the arrow keys
   move it, or drag it with the mouse; Esc to finish) and *Dwell time* (a slice only presses after the pointer has
   stayed on it that long). These, the theme, the text size and "Switch layouts automatically" are saved in
   `%AppData%\Overjoyed\settings.json`.
8. To make or change a layout without editing JSON, press **Edit layouts…** (Alt+E, only while stopped).

**On Mac/Linux** the whole solution builds and the tests run too (`dotnet build Overjoyed.slnx`,
`dotnet test Overjoyed.slnx`). The app itself only runs on Windows, and the few tests that load the ViGEm library
show as skipped.

> Status: the whole solution compiles with no warnings and the tests pass, checked on Linux.
> **It has not run on Windows yet.** Step 1 for whoever runs it first: do steps 1–4 above and tick this off.

## Where layouts are saved

- **Your layouts:** `%AppData%\Overjoyed\layouts` (e.g. `C:\Users\you\AppData\Roaming\Overjoyed\layouts`).
  Every save from the layout editor goes here, so it survives rebuilds and reinstalls.
- **Samples:** the `layouts/` folder of this repo, copied next to the app. They are never changed.
- Changing a sample saves your own copy with the same file name, which then replaces the sample in the list.
  Delete your copy and the sample comes back. Samples themselves can't be deleted.
- A file that can't be read (a typo in hand-edited JSON) is named in the status line; the other layouts still load.

## Known limits

- **Games running as administrator** ignore Overjoyed's keyboard and mouse output (Windows blocks input from a
  normal program into an elevated one), and Windows doesn't say so. Prefer the virtual Xbox controller, which isn't
  affected. Running Overjoyed as administrator also works, but then any program you run can trick it into writing
  files where only administrators should (through a link in its settings folder), so only do it when you need to.
- **Mouse clicks from the dial** land on the dial: the pointer is on it when a slice presses. Bind mouse buttons to
  another input (e.g. the gamepad), or use a key the game also accepts. The layout editor warns about this.
- **Two monitors with different scaling:** on the one that isn't the main display, Windows stretches the app and the
  dial, so text looks blurry. Keep the dial on the main display for now.
- **Start can pause for a moment** while the virtual Xbox controller connects (longer the very first time, while
  Windows installs it), and Windows may play its "device connected" sound each time.
- **Store (UWP) apps** all show up as `ApplicationFrameHost` to auto-switch. Most games are normal Windows programs
  and aren't affected.

## Adding a module

1. Create a class that implements `IInputModule` or `IOutputModule` (see `src/Overjoyed.Core/Modules.cs`).
   Use `KeyboardOutput` or `DialInput` as a small example. Two optional extras in `src/Overjoyed.Core/MoveControls.cs`
   tell sticks apart from presses:
   - an output whose controls only react to Move (a stick, a cursor) also implements `IHasMoveControls`;
   - an input whose triggers send Move signals (a stick) also implements `IHasMoveTriggers`.

   The layout editor uses them to offer a stick only stick controls, and a press only the others.
2. Add it to `AppModules.CreateInputs()` or `AppModules.CreateOutputs()` (in `src/Overjoyed.App/AppModules.cs`), and to
   the same lists in `tests/Overjoyed.Modules.Windows.Tests/BundledLayoutTests.cs` (which checks the bundled layouts).
3. Use its id in a layout file, e.g. `"output": "myModule", "control": "Fire"`.

Put any logic that doesn't need Windows (maths, state) in `Overjoyed.Core` and test it there.

## Accessibility rules (non-negotiable)

- Every screen is fully usable with the **keyboard alone** (Tab, arrows, Enter, Esc). Focus is always visible.
- Every control has a **name Narrator reads**: set `AutomationProperties.Name` (a `Label Target=` gives the access key
  but not the name). Items in lists are read by their `ToString()`, so override it on anything a list shows.
- **Colours only via theme brushes** (`{DynamicResource ...}`), never hard-coded. Every theme defines every brush.
- **Text scales** (the Text size slider) and layouts must still fit at the largest size.
- The dial never needs a precise click: hover works, dwell (Dwell time) waits before pressing, and short twitches
  across a slice's edge are forgiven.
- Check with **Narrator** and **Accessibility Insights for Windows** before pushing UI changes.

## Conventions

- Trigger ids: `moduleId.name` (`dial.north`, `gamepad.A`).
- Coordinates: `-1..1`, **+Y is down** (like the screen). Output modules convert if their device differs.
- Push straight to `main` when `dotnet test Overjoyed.slnx` is green. Don't change the interfaces in `Modules.cs` without telling the team.
