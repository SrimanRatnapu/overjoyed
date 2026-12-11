# Stack decision

**Decision: C# on .NET 10, WPF for all UI, one process.** WebView2 is embedded only later, for the webcam eye tracker.

## How we decided

Two reviewers argued opposite sides: a fully native .NET UI against a web UI (Tauri, Electron, or .NET + WebView2).
After a rebuttal round **both recommended all-WPF** for this project.

| Question | Outcome |
|---|---|
| Core language | **C# / .NET 10** (both sides agreed). The key libraries are .NET: ViGEm, SendInput, HID, serial. It also matches the previous versions, so they can be reviewed. |
| Tauri (Rust) | Rejected. It means learning Rust mid-sprint, the Rust ViGEm crate hasn't been released since 2022, and it uses the same WebView2 focus problems. |
| Electron (Node) | Rejected. There are no maintained ViGEm/SendInput bindings, it's heavy, and the input path would go through JS. |
| .NET + WebView2 settings UI | Deferred. The overlay has to be native anyway, so a web UI means two UI stacks plus a message bridge. That's too much for a 3-week demo with one person mostly away. |
| WPF vs WinUI 3 vs Avalonia | **WPF.** It has the most proven screen-reader (UIA) support, transparent no-focus overlays are easy, and deployment is simple. WinUI 3 has awkward transparent windows and packaging churn. Avalonia only makes sense if cross-platform becomes a must. |

## What the web side won (worth remembering)

- Prototyping visuals (dial and joystick designs, drag-and-drop editors) is faster in HTML/SVG.
- axe-core has deeper automated accessibility rules. The WPF answer is **Axe.Windows**, the engine behind Accessibility Insights, run from xUnit, plus **FlaUI** for keyboard-only walkthroughs.

Because the Core has no UI code, the settings screen could move to a web UI in spring if XAML turns out to be a bottleneck.

## Known risks

- **ViGEmBus was archived in Nov 2023.** The signed driver still installs and works. It sits behind `IOutputModule`, so a successor (e.g. VIIPER) or the 8BitDo hardware route can replace it.
- **Reading a gamepad while also creating a virtual one:** the app can see its own virtual pad, and games can see both. Let the user pick the input slot, and look at HidHide later.
- **Elevated games:** SendInput can't reach games running as administrator. Add a "run as admin" option if needed.
- **Custom controls need custom accessibility code** (an AutomationPeer for the dial and joystick). Budget time for it.

## Libraries (planned)

| Need | Library |
|---|---|
| Keyboard/mouse output | `SendInput` (P/Invoke; CsWin32 later if it grows) |
| Virtual Xbox pad | `Nefarius.ViGEm.Client` |
| Gamepad / Quadstick input | XInput (P/Invoke); SDL3-CS if we need DS4 or Switch Pro mode |
| Switch output (later) | HidSharp, porting the classic app's 8BitDo Micro code |
| Arduino / magnet board (later) | `System.IO.Ports` |
| Tests | xUnit; Axe.Windows + FlaUI for accessibility |
| Eye tracking (later) | `Microsoft.Web.WebView2`, reusing the hub MVP's TypeScript tracker |
