# Person B: task specs (web version)

Revised Dec 17. Every task is real app code with a spec and the tests it should pass. **All of them run on any
laptop** (Mac is fine), offline once `npm install` has run, so they suit short sessions while traveling. No Windows,
no controller.

Do them in order and stop whenever you run out of time. Each one is independent: push it straight to `main` once
`npm test` passes.

These are B3, B4 and B5 from the C# plan, moved to TypeScript. **Stick shaping (now B2) you already wrote in C# on
Dec 16** ([PR #1](https://github.com/SrimanRatnapu/overjoyed/pull/1)): porting your own code and tests is quicker
than starting over. The C# code is kept at commit
[`d229e3f`](https://github.com/SrimanRatnapu/overjoyed/tree/d229e3f417d3dd89c0c8b3860a8524d26120cf54/src/Overjoyed.Core).

## B0. Get set up (~0.5 h) · once A1 is on `main` (Dec 19)

1. Install Node.js 22 LTS or newer.
2. Clone, then `npm install` and `npm test`. Everything should pass.
3. Read the README, then `src/core/signal.ts` and `src/core/modules.ts`. The two types you need:

```ts
// src/core/signal.ts
export type SignalKind = "press" | "release" | "move";

/** One thing the player did. trigger is "moduleId.name", e.g. "dial.north". For "move", x and y are -1..1, +y down. */
export interface Signal {
  trigger: string;
  kind: SignalKind;
  x?: number;
  y?: number;
}

/** A step between inputs and the layout. Returns the (possibly changed) signal, or null to drop it. */
export interface Processor {
  process(signal: Signal): Signal | null;
}

/** The time in milliseconds, from a clock that never jumps back. performance.now() in the app; a fake in tests. */
export type Clock = () => number;
```

Write tests with Vitest (`describe`, `it`, `expect`), next to the code: `debounce.test.ts` beside `debounce.ts`.
Compare trigger ids **ignoring letter case** everywhere (`a.toLowerCase() === b.toLowerCase()`).

---

## B1. Debounce: tremor filter (~1.5 h)

**Why:** a tremor can "double press" a button. Drop presses that come too soon after the last one.

**File:** `src/core/processors/debounce.ts` (stub exists).

```ts
export class DebounceProcessor implements Processor {
  constructor(clock: Clock, options?: { minimumGapMs?: number; triggerPrefix?: string });
  process(signal: Signal): Signal | null;
}
```

**Behaviour:**
- `press` for trigger T: if T's last *accepted* press was less than `minimumGapMs` ago (default 150), **drop it**,
  and also drop the `release` that goes with it. Otherwise accept it and remember the time.
- `release` for T: pass it on, unless its press was dropped.
- `move`: always pass through.
- Triggers are independent: a press on `gamepad.A` never blocks `gamepad.B`.
- An accepted press clears any "drop the next release" left over for that trigger, so a lost release can't swallow
  a real one later.
- Only triggers starting with `triggerPrefix` (default `"gamepad."`) are filtered; others pass through. The dial
  already has dwell and edge forgiveness, and debouncing it again would only slow dwell users down.
- Throw a `RangeError` if `minimumGapMs` is negative or not a finite number.

**Tests** (`debounce.test.ts`), with a fake clock: `let now = 0; const clock = () => now;` then `now += 100`.
- The first press is accepted.
- A second press 100 ms later is dropped, and so is its release.
- A press 200 ms later is accepted.
- Different triggers don't block each other.
- Move signals are never dropped.
- A `dial.north` press is never dropped with the default prefix.
- After a dropped press and its dropped release, the next accepted press's release gets through.
- `GAMEPAD.A` and `gamepad.a` count as the same trigger.

---

## B2. Stick shaping: "accessible aim" v1 (~1 h: a port of your C# version)

**Why:** players with limited motor control need sticks that ignore small tremors and give fine control near the
centre.

**File:** `src/core/processors/stickShaping.ts` (stub exists). Port `StickShapingProcessor.cs` and
`StickShapingTests.cs` from your PR; the spec below is the same one.

```ts
export class StickShapingProcessor implements Processor {
  constructor(options?: { deadZone?: number; exponent?: number; smoothing?: number });
  process(signal: Signal): Signal | null;
}
```

**Behaviour.** Only `move` signals change; `press` and `release` pass through untouched (return the same object).
For a move with (x, y):
0. A missing, `NaN` or infinite x or y counts as 0.
1. `m = Math.hypot(x, y)`. If `m > 1`, scale (x, y) down to length 1 (and use `m = 1`).
2. **Dead zone:** if `m < deadZone` (this includes `m === 0`: never divide by it), the result is (0, 0).
3. **Rescale** so the edge of the dead zone becomes 0: `m1 = (m - deadZone) / (1 - deadZone)`.
4. **Response curve:** `m2 = m1 ** exponent`. Exponent 1 is linear; 2 is gentler near the centre.
5. Keep the direction: output `(x, y) / m * m2`.
6. **Smoothing:** keep the last output *per trigger* (starting at (0, 0)). Output
   `previous * smoothing + current * (1 - smoothing)`, **always**, also when step 2 gave (0, 0), so a stick let go
   glides back. Smoothing 0 means off. Snap values under 0.001 to exactly 0: otherwise smoothing never quite reaches
   the centre, and the engine thinks the stick is still pushed.

Return a new signal (`{ ...signal, x, y }`), never change the one passed in.

Defaults: `deadZone = 0.15`, `exponent = 1.5`, `smoothing = 0`. Throw a `RangeError` unless `0 <= deadZone < 1`,
`exponent > 0` and `0 <= smoothing < 1` (smoothing 1 would freeze the stick).

**Tests** (`stickShaping.test.ts`). Compare numbers with `toBeCloseTo`.
- Press and release signals come out unchanged.
- (0.1, 0) with deadZone 0.15 gives (0, 0).
- Full tilt (1, 0) stays (1, 0). (2, 0) is clamped to (1, 0).
- Half tilt with exponent 2 comes out smaller than with exponent 1.
- A diagonal (0.7, 0.7) keeps its direction (x equals y).
- With smoothing 0.5, a jump from 0 to 1 gives 0.5, then 0.75.
- Smoothing for `gamepad.LeftStick` doesn't affect `gamepad.RightStick`.
- (0, 0) gives (0, 0) (no NaN); NaN gives (0, 0); bad options throw.
- With smoothing 0.5, letting go after full tilt reaches exactly (0, 0) after a few signals.

---

## B3. Layout validator (~1.5 h) · by Jan 2 (the controller designer uses it)

**Why:** a typo in a layout fails silently today. The hub should say exactly what's wrong before starting.

**File:** `src/core/layoutValidator.ts` (stub exists). The types (in `src/core/layout.ts`, from A1):

```ts
export type Behavior = "hold" | "tap" | "toggle";
export interface Binding { trigger: string; output: string; control: string; behavior?: Behavior; scale?: number; }
export interface Layout { name: string; games?: string[]; bindings: Binding[]; }

/** What the validator needs to know about the modules that exist right now. */
export interface KnownTrigger { id: string; kind: "press" | "move"; }      // "dial.north", "gamepad.LeftStick"
export interface KnownOutput { id: string; controls: { name: string; kind: "button" | "stick" | "cursor" }[]; }

export function validateLayout(layout: Layout, triggers: KnownTrigger[], outputs: KnownOutput[]): string[];
```

It returns a list of messages a player can understand; an empty list means the layout is fine. Report all
problems, not just the first. Number bindings from 1, in the style `"Binding 2: unknown trigger 'dial.nrth'."`
Compare every name **ignoring letter case**.

Problems to report:
- The layout's name is empty (only spaces counts as empty).
- A binding's `trigger`, `output` or `control` is empty: say which, and skip the other checks for that binding.
- The `trigger` isn't one of `triggers`.
- The `output` isn't one of `outputs`.
- The `control` isn't one of that output's controls.
- **Kind mismatch:** a `move` trigger bound to a `button` control, or a `press` trigger bound to a `stick` or
  `cursor` control. Such a binding silently does nothing. (`LeftStick.Up` is a `button`: a press pushes the stick.)
- `scale` is 0 or less, or not a finite number, **on move bindings only** (a press ignores scale).
- `behavior` is set but isn't `hold`, `tap` or `toggle`.
- The same trigger + output + control appears twice.

**Tests** (`layoutValidator.test.ts`): build small `triggers`/`outputs` lists in the test file.
- A valid layout returns no problems.
- One test per problem type.
- A layout with several problems lists all of them.
- Both files in `layouts/` pass against the built-in triggers and outputs (A1 exports the lists from
  `src/core/builtins.ts`).

---

## B4. *(Stretch)* Output preview (~2 h)

**Why:** on a Mac, the mock bridge is the only way to see what the hub would press. A picture of a controller that
lights up makes that obvious, and it's the centrepiece of the demo.

**File:** `src/ui/OutputPreview.tsx` (stub exists). It receives the mock bridge's current state:
`{ pressed: Set<string>, sticks: Record<string, { x: number; y: number }> }`, with keys like `"xbox.A"` and
`"keyboard.W"`.

- Draw an Xbox-style controller in SVG: face buttons, bumpers, triggers, D-pad, two sticks whose dots move with
  `sticks`. A pressed control is filled with the theme's accent colour.
- Under it, a row of keyboard keys and mouse buttons currently held (`W`, `Space`, `Left click`).
- **Colours only from theme variables** (`var(--accent)`, `var(--text)`...), so it works in every theme, including
  Windows high contrast.
- It's a picture of state, not a control: give the SVG `role="img"` and an `aria-label` that lists what's held
  ("Pressed: A, Left stick up-right"). Updates must not be announced on every change (no live region here: the
  hub's status line handles announcements).
- A Playwright test in `e2e/` that presses a fake `xbox.A` in the mock and checks the label says "A".
