# Demo video script (task A8)

About 3 minutes. It follows the five demo goals in [WORK_SPLIT.md](WORK_SPLIT.md), in order.
Record with the Xbox Game Bar (Win+G → Capture) or OBS, at 1080p.

## Before recording

- Use the PC you tested on: ViGEmBus installed, a gamepad plugged in (standing in for a Quadstick), and Shotgun King
  installed and set to windowed or borderless mode.
- Close everything else. Have Notepad open but minimised.
- In Overjoyed: Dark theme, normal text size, and **Switch layouts automatically** ticked. The dial is where you want
  it, with dwell set the way you actually played.
- Do one practice run, so the layouts and settings files are already in `%AppData%\Overjoyed`.

## Script

| Time | Show | Say (roughly) |
|---|---|---|
| 0:00–0:20 | The main window | "This is the new Overjoyed: a framework where any input can drive any output. An on-screen dial, a gamepad or a Quadstick on one side; keyboard, mouse or a virtual Xbox controller on the other. Each game gets a layout." |
| 0:20–0:50 | **Goal 1: keyboard only.** Don't touch the mouse. Tab through the main window, change the theme to High contrast and back with the arrow keys, push the text size up and down, open **Edit layouts…** and close it with Esc. | "Everything works with the keyboard alone, and Narrator reads every control. Themes and text size follow straight away." |
| 0:50–1:10 | **Goal 4: auto-switch.** Pick the Shotgun King layout, press Start, then click into Notepad: the status shows the switch. Hover the dial: W/A/S/D appear. | "When Notepad comes to the front, Overjoyed switches to its layout by itself. No clicks." |
| 1:10–2:10 | **Goals 2 and 3: Shotgun King.** Switch to the game (the status shows it switched). Play a short stretch with the dial, then do something with the gamepad in the same layout. **Before recording:** hide the physical pad from the game with HidHide (or the game also reads it directly, which proves nothing and can double-press), and check the virtual pad isn't the slot the gamepad input reads. | "Now the dial drives a virtual Xbox controller, so the game thinks a normal pad is plugged in. The gamepad, standing in for a Quadstick, works in the same layout at the same time." |
| 2:10–2:35 | **Making a layout.** Edit layouts… → New → add two bindings with the dropdowns → Try it → Save. | "New layouts don't need any code or JSON: pick a trigger, an output and a control. Try it checks it straight away." |
| 2:35–2:50 | **Goal 5: the code.** The GitHub repo: README "Adding a module", then the test run (`dotnet test`). | "Adding a new input or output is one class. The core logic is covered by automated tests." |
| 2:50–3:00 | Back to the main window. | "Next: accessible aim, blink input, Quadstick profiles, and Switch output." |

## After recording

- Trim, and check the sound.
- Upload it unlisted (YouTube or Google Drive) and send the link together with the repo link.

## Message to send (draft)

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
