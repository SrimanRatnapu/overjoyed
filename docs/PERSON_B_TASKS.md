# Person B: task specs

Every task is **real app code** with a spec and the tests it should pass.

- **B3–B5 live in `Overjoyed.Core`.** They work on any OS (Mac is fine) and offline once packages are restored, so they suit short sessions while traveling.
- **B2 needs Windows** and a controller.

Do them in order and stop whenever you run out of time. Each one is independent: push it straight to `main` once its tests pass.

Before you start (B0, ~1 h): clone, read `README.md` and `src/Overjoyed.Core/Modules.cs`, then run
`dotnet test Overjoyed.slnx`. It works on a Mac too: a few Windows-only tests show as skipped.

---

## B2. Gamepad / Quadstick input module (~3–4 h, Windows + controller) · by Dec 30 (else A takes it)

**Why:** the Quadstick appears to Windows as a normal Xbox-style gamepad, so this module gives the demo its "second input".

**Do:** follow the TODO in `src/Overjoyed.Modules.Windows/GamepadInput.cs`:
- Poll XInput (`xinput1_4.dll`, P/Invoke) about 125 times a second on a background thread.
- Raise `Press`/`Release` signals for buttons, and a `Move` signal for each stick on **every poll** (not only when it
  changes: B3's smoothing and the mouse cursor output need the steady stream).
- Signal names are `gamepad.A`, `gamepad.LeftStick` and so on, already listed in `Triggers`.
- **Don't** do dead-zone maths here. B3 does that as a processor. Send raw -1..1 values, with Y flipped so +Y is down.
- `Start()` mustn't throw when there's no pad: the engine would report the gamepad as unavailable. Prefer to keep
  polling and pick the pad up when it's plugged in. `Start()` returns at once (the polling runs on its own thread),
  and after `Stop()` returns no more signals are sent (see `IInputModule.Stop`).
- **When the pad is unplugged,** send a Release for every button still down and a (0, 0) Move for each stick, or a
  held key stays down in the game.
- **LT and RT** are analog (0–255) but are presses here: Press above about 50% and Release below about 40%, so a
  trigger resting near the line doesn't flicker.

**Tests:** move the "compare old and new button state → list of Press/Release" logic into a small Core class
(e.g. `ButtonDiff`) and unit-test it. Test the rest by hand: the bundled layouts have no gamepad-to-keyboard binding,
so first add two in Edit layouts on the *Keyboard test* layout (`gamepad.A → keyboard A, Tap` and
`gamepad.LeftStick → mouse Cursor`), then press A in Notepad and move the stick.

**Watch out:** our own `XboxOutput` creates a virtual pad that XInput also sees, and it may take slot 0 (always when no
real pad is plugged in at Start). **Never read the slot `XboxOutput.XInputSlot` reports**, or the app reads its own
output back and the stick locks on. Default to the first connected slot that isn't that one; let the user pick if
there are several. Note in the commit message which slot the virtual pad landed on.
How to get the slot: in `AppModules`, give `GamepadInput` a `Func<int?>` that reads `XboxOutput.XInputSlot`, and call
it on every poll (outputs start before inputs, but the slot can change if the driver restarts). `null` means there's no
virtual pad (ViGEmBus missing), so any connected slot is fine.

**Expect cursor creep** until B3 is in: a real stick never rests at exactly (0, 0), so `gamepad.LeftStick → mouse
Cursor` drifts slowly. That's B3's dead zone's job, not a bug in B2.

---

## B3. Stick shaping: "accessible aim" v1 (~2 h, any OS)

**Why:** players with limited motor control need sticks that ignore small tremors and give fine control near the centre.
This is the first version of the "accessible aim" feature from the meeting.

**File:** `src/Overjoyed.Core/Processors/StickShapingProcessor.cs` (stub exists).

**Behaviour.** Only `Move` signals are changed; `Press`/`Release` pass through untouched. For a Move with (x, y):
0. A NaN or infinite x or y counts as 0.
1. `m = length(x, y)`. If `m > 1`, scale (x, y) down to length 1 (and use `m = 1`).
2. **Dead zone:** if `m < DeadZone` (this includes `m == 0`: never divide by it), the result is (0, 0).
3. **Rescale** so the edge of the dead zone becomes 0: `m' = (m - DeadZone) / (1 - DeadZone)`.
4. **Response curve:** `m'' = m' ^ Exponent`. Exponent 1 is linear; 2 is gentler near the centre.
5. Keep the direction: output `(x, y) / m * m''`.
6. **Smoothing:** keep the last output *per TriggerId* (starting at (0, 0)). Output
   `previous * Smoothing + current * (1 - Smoothing)`, **always**, also when step 2 gave (0, 0), so a stick let go
   glides back. Smoothing 0 means off. Snap values under 0.001 to exactly 0: otherwise smoothing never quite reaches
   the centre, and the engine thinks the stick is still pushed.

Settings, as `init` properties: `DeadZone = 0.15f`, `Exponent = 1.5f`, `Smoothing = 0f`. Throw
`ArgumentOutOfRangeException` unless `0 <= DeadZone < 1`, `Exponent > 0` and `0 <= Smoothing < 1` (Smoothing 1 would
freeze the stick).

**Tests** in `tests/Overjoyed.Core.Tests/StickShapingTests.cs`:
- Press and Release signals come out unchanged.
- (0.1, 0) with DeadZone 0.15 gives (0, 0).
- Full tilt (1, 0) stays (1, 0). (2, 0) is clamped to (1, 0).
- Half tilt with Exponent 2 comes out smaller than with Exponent 1.
- A diagonal (0.7, 0.7) keeps its direction (x equals y).
- With Smoothing 0.5, a jump from 0 to 1 gives 0.5, then 0.75.
- Smoothing state for `gamepad.LeftStick` doesn't affect `gamepad.RightStick`.
- (0, 0) gives (0, 0) (no NaN); NaN gives (0, 0); bad settings throw.
- With Smoothing 0.5, letting go after full tilt reaches exactly (0, 0) after a few signals.

---

## B4. Debounce: tremor filter (~1.5 h, any OS)

**Why:** a tremor can "double press" a slice or button. Drop presses that come too soon after the last one.

**File:** `src/Overjoyed.Core/Processors/DebounceProcessor.cs` (stub exists). It takes a `TimeProvider` in the
constructor (`TimeProvider.System` in the app, a fake clock in tests). Measure time with `GetTimestamp()` /
`GetElapsedTime()`, not `GetUtcNow()`: the wall clock can jump. Make a new processor for each engine (it keeps
per-trigger state).

**Behaviour:**
- `Press` for trigger T: if T's last *accepted* press was less than `MinimumGap` ago (default 150 ms), **drop it**,
  and also drop the `Release` that goes with it. Otherwise accept it and remember the time.
- `Release` for T: pass it on, unless its Press was dropped.
- `Move`: always pass through.
- Triggers are independent: a press on `dial.north` never blocks `dial.east`.
- An accepted Press clears any "drop the next Release" left over for that trigger, so a lost Release can't swallow
  a real one later.
- Only `gamepad.*` triggers by default (a `TriggerPrefix` init property, `"gamepad."`): the dial already has dwell
  and hysteresis, and debouncing it again would only slow dwell users down.

**Tests:** the test project already references `Microsoft.Extensions.TimeProvider.Testing`: use `FakeTimeProvider`
(`fake.Advance(TimeSpan.FromMilliseconds(100))`). Cover these cases:
- The first press is accepted.
- A second press 100 ms later is dropped, and so is its release.
- A press 200 ms later is accepted.
- Different triggers don't block each other.
- Move signals are never dropped.
- A dial trigger is never dropped with the default prefix.
- After a dropped press and its dropped release, the next accepted press's release gets through.

---

## B5. Layout validator (~1.5 h, any OS)

**Why:** a typo in a layout file currently fails silently. The app should say exactly what's wrong before starting.

**File:** `src/Overjoyed.Core/LayoutValidator.cs` (stub exists).
`Validate(layout, inputs, outputs)` returns a list of human-readable problems; an empty list means the layout is valid.

Report these problems. Compare every name **ignoring letter case**, as the engine does.
- The layout has an empty name (only spaces counts as empty).
- A binding with an empty `trigger`, `output` or `control`: say which is empty, and skip the other checks for it.
- A binding's `trigger` isn't in any input module's `Triggers`. Message: `"Binding 1: unknown trigger 'dial.nrth'."`
  (the same "Binding N: ..." style as the layout editor).
- A binding's `output` isn't an output module id.
- A binding's `control` isn't in that output's `Controls`.
- A stick trigger bound to a control that doesn't move, or a press bound to one that only moves. Use the optional
  interfaces in `src/Overjoyed.Core/MoveControls.cs`: `IHasMoveTriggers` (inputs) and `IHasMoveControls` (outputs).
  `OutputTester.IsMoveControl` shows how. Such a binding silently does nothing today.
- `scale` is 0 or less, or not a normal number, **on stick bindings only**: a press binding's scale isn't used (and
  the editor doesn't let you change it).
- The same trigger + output + control appears twice.

Number bindings from 1 in messages, so users can find them. `LayoutDraft.Check` (the editor's checks, in
`src/Overjoyed.Core/LayoutEditor.cs`) covers some of the same ground: keep the two consistent, or have the editor call
yours once it exists.

**Tests:** reuse `FakeInput`/`FakeOutput` from `EngineTests.cs`. Change them first: make `Id`, `Triggers` and
`Controls` settable with `init`, and have them implement `IHasMoveTriggers`/`IHasMoveControls` (with `init` lists)
so the stick checks can be tested. Then switch `tests/Overjoyed.Modules.Windows.Tests/BundledLayoutTests.cs` to call
`Validate`, so the bundled layouts are checked the same way.
- A valid layout returns no problems.
- One test per problem type.
- Bad layouts with several problems list all of them, not just the first.

A will call it from `MainWindow` before starting, and when auto-switch changes layout, and show the problems in the
status text.

---

## B6. *(Stretch)* Automated accessibility test (~2 h, Windows)

An xUnit test project, `tests/Overjoyed.App.Tests`, that opens `MainWindow` on an STA thread and scans it with **Axe.Windows**
(the engine behind Accessibility Insights). The test fails if any control has no accessible name or other errors.

It can only run on Windows, and a WPF test project can't even start on a Mac (the test host needs the Windows
desktop runtime), so skipping single tests isn't enough:
- **Keep it out of `Overjoyed.slnx`**, so `dotnet test Overjoyed.slnx` stays green on a Mac (the rule for pushing to
  `main`). Run it on Windows with `dotnet test tests/Overjoyed.App.Tests`.
- Create and initialise the `App` first (`new App(); app.InitializeComponent();` on the STA thread): `MainWindow`
  applies a theme from the app's resources and fails without it.
- `MainWindow` reads and writes your real `%AppData%\Overjoyed` settings and layouts. Back them up, or ask A to make
  the folders configurable first.
