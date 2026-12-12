# Person B: task specs

Every task is **real app code** with a spec and the tests it should pass.

- **B1 and B3–B5 live in `Overjoyed.Core`.** They work on any OS (Mac is fine) and offline once packages are restored, so they suit short sessions while traveling.
- **B2 needs Windows** and a controller.

Do them in order and stop whenever you run out of time. Each one is independent: one branch, one PR.

Before you start (B0, ~1 h): clone, read `README.md` and `src/Overjoyed.Core/Modules.cs`, then run
`dotnet test tests/Overjoyed.Core.Tests`.

---

## B1. Continuous integration (~1 h, any OS) · by Dec 18

**Why:** every PR should prove it builds and passes the tests. Right now nobody can tell without running it locally.

**Do:** add `.github/workflows/ci.yml`:
- Run on `push` to `main` and on every `pull_request`.
- `runs-on: windows-latest`, because the app and Windows modules only build on Windows.
- Steps: `actions/checkout`, `actions/setup-dotnet` with `dotnet-version: 10.0.x`, `dotnet build Overjoyed.slnx -c Release`, `dotnet test Overjoyed.slnx -c Release --no-build`.

**Done when:** your PR shows a check. If it's red because the scaffold doesn't compile yet, that's useful: tell A, who's fixing that in A1.

---

## B2. Gamepad / Quadstick input module (~3–4 h, Windows + controller) · by Dec 30 (else A takes it)

**Why:** the Quadstick appears to Windows as a normal Xbox-style gamepad, so this module gives the demo its "second input".

**Do:** follow the TODO in `src/Overjoyed.Modules.Windows/GamepadInput.cs`:
- Poll XInput (`xinput1_4.dll`, P/Invoke) about 125 times a second on a background thread.
- Raise `Press`/`Release` signals for buttons and `Move` signals for sticks.
- Signal names are `gamepad.A`, `gamepad.LeftStick` and so on, already listed in `Triggers`.
- **Don't** do dead-zone maths here. B3 does that as a processor. Send raw -1..1 values, with Y flipped so +Y is down.

**Tests:** move the "compare old and new button state → list of Press/Release" logic into a small Core class
(e.g. `ButtonDiff`) and unit-test it. Test the rest by hand: press A on a real pad and check that the Notepad layout fires.

**Watch out:** our own `XboxOutput` creates a virtual pad that XInput also sees. Read a user-chosen slot (default 0)
and note in the PR which slot the virtual pad landed on.

---

## B3. Stick shaping: "accessible aim" v1 (~2 h, any OS)

**Why:** players with limited motor control need sticks that ignore small tremors and give fine control near the centre.
This is the first version of the "accessible aim" feature from the meeting.

**File:** `src/Overjoyed.Core/Processors/StickShapingProcessor.cs` (stub exists).

**Behaviour.** Only `Move` signals are changed; `Press`/`Release` pass through untouched. For a Move with (x, y):
1. `m = length(x, y)`. If `m > 1`, scale (x, y) down to length 1.
2. **Dead zone:** if `m < DeadZone`, output (0, 0).
3. **Rescale** so the edge of the dead zone becomes 0: `m' = (m - DeadZone) / (1 - DeadZone)`.
4. **Response curve:** `m'' = m' ^ Exponent`. Exponent 1 is linear; 2 is gentler near the centre.
5. Keep the direction: output `(x, y) / m * m''`.
6. **Smoothing:** keep the last output *per TriggerId*. Output `previous * Smoothing + current * (1 - Smoothing)`.
   Smoothing 0 means off.

Settings, as `init` properties: `DeadZone = 0.15f`, `Exponent = 1.5f`, `Smoothing = 0f`.

**Tests** in `tests/Overjoyed.Core.Tests/StickShapingTests.cs`:
- Press and Release signals come out unchanged.
- (0.1, 0) with DeadZone 0.15 gives (0, 0).
- Full tilt (1, 0) stays (1, 0). (2, 0) is clamped to (1, 0).
- Half tilt with Exponent 2 comes out smaller than with Exponent 1.
- A diagonal (0.7, 0.7) keeps its direction (x equals y).
- With Smoothing 0.5, a jump from 0 to 1 gives 0.5, then 0.75.
- Smoothing state for `gamepad.LeftStick` doesn't affect `gamepad.RightStick`.

---

## B4. Debounce: tremor filter (~1.5 h, any OS)

**Why:** a tremor can "double press" a slice or button. Drop presses that come too soon after the last one.

**File:** `src/Overjoyed.Core/Processors/DebounceProcessor.cs` (stub exists). It takes a `TimeProvider` in the
constructor (`TimeProvider.System` in the app, a fake clock in tests).

**Behaviour:**
- `Press` for trigger T: if T's last *accepted* press was less than `MinimumGap` ago (default 150 ms), **drop it**,
  and also drop the `Release` that goes with it. Otherwise accept it and remember the time.
- `Release` for T: pass it on, unless its Press was dropped.
- `Move`: always pass through.
- Triggers are independent: a press on `dial.north` never blocks `dial.east`.

**Tests:** add the package `Microsoft.Extensions.TimeProvider.Testing` to the test project and use `FakeTimeProvider`
(`fake.Advance(TimeSpan.FromMilliseconds(100))`). Cover these cases:
- The first press is accepted.
- A second press 100 ms later is dropped, and so is its release.
- A press 200 ms later is accepted.
- Different triggers don't block each other.
- Move signals are never dropped.

---

## B5. Layout validator (~1.5 h, any OS)

**Why:** a typo in a layout file currently fails silently. The app should say exactly what's wrong before starting.

**File:** `src/Overjoyed.Core/LayoutValidator.cs` (stub exists).
`Validate(layout, inputs, outputs)` returns a list of human-readable problems; an empty list means the layout is valid.

Report these problems:
- The layout has an empty name.
- A binding's `trigger` isn't in any input module's `Triggers`. Message: `"Unknown trigger 'dial.nrth' (binding 1)"`.
- A binding's `output` isn't an output module id.
- A binding's `control` isn't in that output's `Controls` (case-insensitive).
- `scale` is 0 or less.
- The exact same trigger + output + control appears twice.

Number bindings from 1 in messages, so users can find them.

**Tests:** reuse `FakeInput`/`FakeOutput` from `EngineTests.cs`, giving them real `Triggers`/`Controls` lists.
- A valid layout returns no problems.
- One test per problem type.
- Bad layouts with several problems list all of them, not just the first.

A will call it from `MainWindow` before starting and show the problems in the status text.

---

## B6. *(Stretch)* Automated accessibility test (~2 h, Windows)

An xUnit test project, `tests/Overjoyed.App.Tests`, that opens `MainWindow` on an STA thread and scans it with **Axe.Windows**
(the engine behind Accessibility Insights). The test fails if any control has no accessible name or other errors.
Add it to CI.
