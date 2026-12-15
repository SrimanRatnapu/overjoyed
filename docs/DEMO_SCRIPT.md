# Demo video script (task A8)

About 3 minutes. It follows the five demo goals in [WORK_SPLIT.md](WORK_SPLIT.md), in order.
Record with OBS (**Display Capture**, the whole screen) at 1080p. The Xbox Game Bar records one app at a time, so it
misses the dial (a separate window) and every switch between Overjoyed, Notepad and the game.

## Before recording

- Use the PC you tested on: ViGEmBus installed, a gamepad plugged in (standing in for a Quadstick), and Shotgun King
  installed and set to windowed or borderless mode.
- Close everything else. Have Notepad open but minimised.
- In Overjoyed: Dark theme, normal text size, and **Switch layouts automatically** ticked. The dial is where you want
  it, with dwell set the way you actually played, but at least 300 ms, so viewers can see the slice fill before it
  presses.
- Do one practice run, so the settings file is already in `%AppData%\Overjoyed`. Then delete the practice layouts
  you made (Edit layouts → Delete), or the "Making a layout" part shows a name that's already taken.
- **Turn off interruptions:** Windows Do Not Disturb (notifications), system sounds, Narrator (unless you're showing
  it), and Steam if it's running (Steam Input can grab the gamepad). In Settings → Gaming → Xbox Game Bar, turn off
  "Open Xbox Game Bar using this button on a controller", or the virtual pad's Guide button opens it mid-recording.
- **Decide by Jan 4** whether the gamepad part is recorded in the game or in Notepad (see goal 3 below). If the
  game doesn't work with both pads by then, use the Notepad version: it shows the same thing.

## Script

| Time | Show | Say (roughly) |
|---|---|---|
| 0:00–0:20 | The main window | "This is the new Overjoyed: a framework where any input can drive any output. An on-screen dial, a gamepad or a Quadstick on one side; keyboard, mouse or a virtual Xbox controller on the other. Each game gets a layout." |
| 0:20–0:50 | **Goal 1: keyboard only.** Don't touch the mouse. Tab through the main window, change the theme to High contrast and back with the arrow keys, push the text size up and down, open **Edit layouts…** and close it with Esc. | "Everything works with the keyboard alone, and Narrator reads every control. Themes and text size follow straight away." |
| 0:50–1:10 | **Goal 4: auto-switch.** Pick the Shotgun King layout, press Start, then click into Notepad: the status shows the switch. Hover the dial: w, d, s, a appear in Notepad. | "When Notepad comes to the front, Overjoyed switches to its layout by itself. No clicks." |
| 1:10–2:10 | **Goals 2 and 3: Shotgun King.** Switch to the game (the status shows it switched). Play a short stretch with the dial, then do something with the gamepad in the same layout. **Before recording:** hide the physical pad from the game with HidHide (or the game also reads it directly, which proves nothing and can double-press), and check the virtual pad isn't the slot the gamepad input reads. **Notepad version of goal 3** (if the game won't cooperate): add `gamepad.A → keyboard A, Tap` and `gamepad.LeftStick → mouse Cursor` to the *Keyboard test* layout beforehand, then in Notepad press A on the pad and steer the pointer with the stick while the dial types. | "Now the dial drives a virtual Xbox controller, so the game thinks a normal pad is plugged in. The gamepad, standing in for a Quadstick, works in the same layout at the same time." |
| 2:10–2:35 | **Making a layout.** Press **Stop** (Alt+S: layouts can only be edited while stopped), then Edit layouts… → New → add two bindings with the dropdowns → Try it, and click into Notepad within the 3 seconds so the key lands there → Save. | "New layouts don't need any code or JSON: pick a trigger, an output and a control. Try it checks it straight away." |
| 2:35–2:50 | **Goal 5: the code.** The GitHub repo: README "Adding a module", then the test run (`dotnet test`). | "Adding a new input or output is one class. The core logic is covered by automated tests." |
| 2:50–3:00 | Back to the main window. | "Next: accessible aim, blink input, Quadstick profiles, and Switch output." |

## After recording

- Trim, and check the sound.
- Upload it unlisted (YouTube or Google Drive) and send the link together with the repo link.

## Message to send (draft)

Change it to match what the video really shows: if goal 3 was the Notepad version, say "a gamepad working alongside
the dial" without the game.

> Hi Anthony,
>
> Here's the winter-break demo of the new Overjoyed framework: [video link]. The code is here: [repo link].
>
> In the video: the app used with the keyboard alone, the on-screen dial playing Shotgun King through a virtual
> Xbox controller, a gamepad working alongside it in the same layout, layouts switching by themselves when a game
> comes to the front, and a new layout made without any code.
>
> Next up: accessible aim, blink input, Quadstick profiles, and Switch output. Happy to walk you through it.
>
> [your name]
