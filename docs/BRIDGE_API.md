# Bridge API (draft v0, for Anthony to review)

How the Overjoyed web interface (JavaScript) and Anthony's C# .NET MAUI helper app talk to each other.
**This is a proposal.** Nothing is final until Anthony agrees; then it becomes version 1 and changes go through both
sides.

## Transport

- Every message is **one JSON string**, both ways.
- We don't mind how it travels: WebView2's `window.chrome.webview.postMessage`, MAUI `HybridWebView` raw messages, or
  something else. **Anthony picks.** On our side it lives in one file (`src/bridge/webview.ts`).
- Outside the MAUI app (a normal browser on a Mac) the page uses a **mock bridge** that logs and shows each message.

## Message shape

```jsonc
// Request (JS → C#): has an id, gets exactly one reply.
{ "v": 1, "id": 12, "type": "output.press", "data": { "output": "xbox", "control": "A" } }

// Reply (C# → JS)
{ "v": 1, "id": 12, "type": "reply", "ok": true, "data": {} }
{ "v": 1, "id": 12, "type": "reply", "ok": false, "error": { "code": "unknown_control", "message": "xbox has no control 'AA'." } }

// Event (C# → JS): no id, no reply.
{ "v": 1, "type": "foreground.changed", "data": { "process": "ShotgunKing" } }
```

- `id` is a number the sender picks; replies copy it.
- An unknown `type` gets a reply with `ok: false`, code `unknown_type`. **Neither side ever crashes on a bad
  message.**
- Names (`output`, `control`, process names) compare **ignoring letter case**. Coordinates are `-1..1` with **+Y
  down**; C# converts for devices that differ (e.g. the Xbox pad's Y axis points up).

## JS → C# (requests)

| type | data | reply data | Notes |
|---|---|---|---|
| `hello` | `{ apiVersion, appVersion }` | `{ apiVersion, appVersion, outputs, inputs }` | First message after the page loads. **C# releases everything** on a new `hello` (the page reloaded). |
| `outputs.list` | `{}` | `{ outputs: Output[] }` | What can be pressed now. |
| `output.press` | `{ output, control }` | `{}` | Hold a button or key down. |
| `output.release` | `{ output, control }` | `{}` | Let it go. |
| `output.tap` | `{ output, control, holdMs?, gapMs? }` | `{}` | Press, hold `holdMs` (default 50), release. A second tap on the same control waits until `gapMs` (default 40) after the release. **Timed in C#**, because JS timers run late in background windows. |
| `output.move` | `{ output, control, x, y }` | `{}` | Set a stick (`LeftStick`) or move the cursor (`Cursor`, x/y as a step). |
| `output.releaseAll` | `{ output? }` | `{}` | Release everything (or everything on one output) and centre the sticks. |
| `heartbeat` | `{}` | `{}` | Every 500 ms while the engine is running. **If C# hears nothing for 2 s, it releases everything.** This stops keys getting stuck if the page hangs or crashes. |
| `storage.get` | `{ key }` | `{ value: string \| null }` | Settings, profiles, layouts. Keys like `settings`, `profile/<id>`, `layout/<id>`. |
| `storage.set` | `{ key, value: string }` | `{}` | |
| `storage.delete` | `{ key }` | `{}` | |
| `storage.list` | `{ prefix }` | `{ keys: string[] }` | |
| `file.save` | `{ suggestedName, content }` | `{ saved: boolean }` | Profile export: shows a Save dialog. |
| `file.open` | `{ extensions: string[] }` | `{ content: string \| null }` | Profile import: shows an Open dialog. |

**Press, release and move are sent often (up to ~125 a second for a stick).** If waiting for replies is slow, we
can drop the `id` on those and C# sends a `output.error` event only when one fails. Anthony's call.

## C# → JS (events)

| type | data | Notes |
|---|---|---|
| `foreground.changed` | `{ process, title? }` | The program in front changed (process name without `.exe`). Used to switch layouts automatically. Not sent for the hub itself. |
| `outputs.changed` | `{ outputs: Output[] }` | An output became available or not (driver missing, Switch adapter unplugged). |
| `input.signal` | `{ trigger, kind: "press" \| "release" \| "move", x?, y? }` | An input only C# can read (see below). Treated like any other input module's signal. |
| `inputs.changed` | `{ inputs: Input[] }` | Native inputs that appeared or went away. |
| `output.error` | `{ output, control?, message }` | Something failed that had no request to reply to. |

### Types

```ts
type Output = {
  id: string;                 // "keyboard", "mouse", "xbox", "switch"
  name: string;               // "Virtual Xbox controller"
  available: boolean;
  reason?: string;            // why not, in words a player understands: "Install ViGEmBus, then restart."
  controls: { name: string; kind: "button" | "stick" | "cursor" }[];
};

type Input = {
  id: string;                 // "xinput", "serial"
  name: string;
  triggers: { name: string; kind: "press" | "move" }[];   // full ids, e.g. "xinput.A", "xinput.LeftStick"
};
```

## Control names (from the C# version, to keep layouts working)

| Output | Controls |
|---|---|
| `keyboard` | `A`–`Z`, `0`–`9`, `F1`–`F12`, `Space`, `Enter`, `Escape`, `Tab`, `Backspace`, `Shift`, `Ctrl`, `Alt`, `Up`, `Down`, `Left`, `Right` (more can be added) |
| `mouse` | `Left`, `Right`, `Middle` (buttons; "Left" means the primary button), `Cursor` (moves) |
| `xbox` | `A`, `B`, `X`, `Y`, `LB`, `RB`, `LT`, `RT`, `LS`, `RS`, `Start`, `Back`, `Guide`, `Up`, `Down`, `Left`, `Right` (D-pad), `LeftStick`, `RightStick` (moves), `LeftStick.Up` / `.Down` / `.Left` / `.Right` and the same for `RightStick` (a press pushes the stick fully that way) |
| `switch` | To agree, when Switch output exists |

Several presses on one stick direction plus a stick move add up, clamped to the edge (e.g. `LeftStick.Up` held while
`LeftStick` moves right gives up-right).

## Which inputs come from where

Decided after task A2 checks what a background WebView can do on Windows. Our guess:

| Input | Read by | Why |
|---|---|---|
| On-screen dial (mouse hover) | JS | It's our page. |
| Keyboard-style switches | JS while the hub is focused; **C#** while a game is | A page only gets keys while it's focused. |
| Gamepad, Quadstick | JS (Gamepad API) if A2 shows it works in the background, otherwise **C#** (XInput) | |
| Voice | **C#** if the Web Speech API doesn't work in WebView2 | |
| Eye gaze, face gestures (webcam) | JS (in-browser tracking) | Needs the MAUI app to allow camera access. |
| Game telemetry | **C#** | Reads game memory or files. |

## Questions for Anthony

1. Which transport, and which MAUI version (is it `HybridWebView`)?
2. Is the page bundled with the app or loaded from a URL?
3. The on-screen dial must float over the game without taking focus. Can the MAUI app open a small always-on-top,
   no-activate window that shows our dial page?
4. Do you already have output code (keys, ViGEm, Switch), or would the C# version's code help?
5. When could a first version answer `hello` and `output.press`, so we can test end to end?
