# Output checklist (task A2)

Check every output by hand on Windows. You need about 30 minutes, Notepad, and the ViGEmBus driver.
Tick each box, and note anything that's wrong (send it to Claude, or put it in the group chat).

**How:** in Overjoyed's main window, press **Test outputs…** (Alt+O; only while stopped). Pick an output and a control,
then **Try it** (Enter).
- Buttons and keys are held for 1 second.
- Sticks and the mouse cursor move **up, right, down, left**, then stop.
- **Wait first** gives you time to switch to another program. It's preset to 3 seconds for the keyboard and mouse,
  because keys and clicks go to whatever program is in front.
- The tester ignores the keys and clicks it sends itself, so they can't press its own buttons. Your own keys and
  clicks always get through: **Stop** (Alt+P) lets go of everything straight away, and Esc closes the tester.

`tests/Overjoyed.Modules.Windows.Tests` checks that this list names every Xbox and mouse control, so it can't fall
behind the code.

## Keyboard (in Notepad)

Wait 3 seconds, click into Notepad, and watch. The keyboard output has 60 keys; these cover every kind.

- [ ] `W`: types `w` (Notepad shows lower case unless Shift is held)
- [ ] `A`, `S`, `D`: same
- [ ] `0` and `9`: type digits
- [ ] `Space`, `Enter`, `Tab`, `Backspace`: do what they say
- [ ] `Up`, `Down`, `Left`, `Right`: move the caret. These are "extended" keys; if they type digits instead, the
      extended-key flag in `NativeInput.Key` is wrong.
- [ ] `Shift`: hold it with a real key: Try `Shift`, then press a real letter within the second. It comes out upper case.
- [ ] `Ctrl`: same with a real `A`, which selects all.
- [ ] `Alt`: Notepad's menu shortcuts light up.
- [ ] `Escape`: in Notepad, press Alt yourself so the menu shortcuts light up, then Try `Escape` from the tester
      with a 5-second wait and click back into Notepad's text: the shortcuts go away. (Or check it with Esc closing
      an open menu in a browser.)
- [ ] `F1`: opens Notepad's help (close it again).
- [ ] `F5`: inserts the time and date.

## Mouse

Use 3 seconds' wait, and put the pointer somewhere harmless first (Notepad's text, or the desktop).

- [ ] `Left`: a 1-second click. In Notepad, the caret moves to the pointer.
- [ ] `Right`: opens Notepad's right-click menu (press Esc).
- [ ] `Middle`: in a browser, middle-click on a link opens it in a new tab. (Notepad ignores it.)
- [ ] `Cursor`: the pointer draws a small square: up, right, down, left. Roughly 15–30 pixels each way,
      depending on Windows' timer and your pointer speed settings; the point is that it moves the right way.

## Virtual Xbox controller

Use **No wait**. Open Windows' **Set up USB game controllers** (Win+R, `joy.cpl`), select the controller that
appeared when the tester opened, and press **Properties**. Or use a gamepad tester website.

**Watch the direction:** "up" on Overjoyed must be "up" in the tester. Overjoyed uses +Y = down and flips it for
the Xbox pad. If up and down are swapped, the flip in `XboxOutput.Move` is wrong.

Buttons:
- [ ] `A`
- [ ] `B`
- [ ] `X`
- [ ] `Y`
- [ ] `LB` (left bumper)
- [ ] `RB` (right bumper)
- [ ] `LS` (left stick click)
- [ ] `RS` (right stick click)
- [ ] `Start`
- [ ] `Back`
- [ ] `Guide`: the Xbox button. **It may open the Xbox Game Bar**; that counts as working.
- [ ] `Up` (D-pad)
- [ ] `Down` (D-pad)
- [ ] `Left` (D-pad)
- [ ] `Right` (D-pad)

Triggers (pressed = fully pulled):
- [ ] `LT`
- [ ] `RT`

Sticks (moves up, right, down, left, then centres):
- [ ] `LeftStick`
- [ ] `RightStick`

Stick directions (pushed fully one way for 1 second, then centred):
- [ ] `LeftStick.Up`
- [ ] `LeftStick.Down`
- [ ] `LeftStick.Left`
- [ ] `LeftStick.Right`
- [ ] `RightStick.Up`
- [ ] `RightStick.Down`
- [ ] `RightStick.Left`
- [ ] `RightStick.Right`

Also check:
- [ ] **Without ViGEmBus** (or with it stopped), the tester says "Virtual Xbox controller is unavailable" and the
      keyboard and mouse still work.
- [ ] **Close the tester while a control is held:** nothing stays pressed. The tester and `joy.cpl` show nothing
      held, and Notepad doesn't keep typing.
- [ ] **Stop mid-try with the keyboard:** Try `LeftStick` (No wait), then press Alt+P straight away. The stick
      centres at once. Do the same with Esc: the tester closes and the stick centres.
- [ ] **The tester ignores its own keys:** Try `Enter` and then `Space` with **No wait**, so they land in the tester
      itself. Neither should start another try or press a button. Try `Escape` the same way: the tester stays open.

## Shotgun King: early risk check (15 minutes)

This decides how the dial has to work in A3, so it's worth doing now rather than on Dec 26.

1. Open the tester (it connects the virtual pad), start Shotgun King, and set it to **windowed** or
   **borderless** mode.
2. Try `A` and `LeftStick` with a 3-second wait while the game is in front. Does the game react to the virtual pad?
3. Close the tester. Untick **Switch layouts automatically** (Alt+U), so the app doesn't switch to the Shotgun King
   layout, and make an empty layout in Edit layouts (New, a name, no bindings, Save), so hovering sends nothing to the
   game. Pick it, press **Start** so the dial shows, switch to the game, and move the real mouse over the dial.
   Write down:
   - [ ] Does the dial stay on top of the game?
   - [ ] Does the game **switch to mouse controls** (button prompts change, or a mouse cursor appears in the game)?
   - [ ] Does the game **lock the mouse** inside its window, so the pointer can't reach the dial?
   - [ ] Does the game still have focus afterwards (keys you press still reach it)?
4. Write down the game's process name: Task Manager → Details, the name without `.exe`. A5 needs it.
5. Tick **Switch layouts automatically** again (Alt+U), and delete the empty layout: the setting is saved, and the
   demo needs it on.

If the game switches to mouse controls or locks the pointer, tell Claude before A3 starts. The dial may need to be
driven differently, for example by a gamepad stick or by dwell without moving the game's pointer.
