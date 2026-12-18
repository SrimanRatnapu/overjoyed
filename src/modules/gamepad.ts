import { GAMEPAD_TRIGGERS } from "../core/builtins";
import { GamepadTracker, type PadSnapshot } from "../core/gamepadTracker";
import type { ModuleContext, OverjoyedModule } from "../core/modules";

const POLL_MS = 8;

/**
 * Gamepads and the Quadstick, through the browser's Gamepad API. Read on a timer, not animation frames (those stop
 * in hidden windows). Whether this still works while a game has focus is what task A2 checks; if not, the C# app
 * sends the pad as input.signal instead.
 *
 * Watch out: the virtual Xbox pad the C# app creates also shows up here. Reading it would feed our own output back
 * in. Pick the real pad in the module's settings when there's more than one.
 */
export class GamepadModule implements OverjoyedModule {
  readonly id = "gamepad";
  readonly name = "Gamepad or Quadstick";
  readonly description = "A controller plugged into this computer: buttons, triggers and both sticks.";
  readonly enabledByDefault = true;
  readonly settingsSchema = [
    {
      key: "pad",
      label: "Which controller",
      type: "choice" as const,
      default: "auto",
      choices: [
        { value: "auto", label: "The first one connected" },
        ...[0, 1, 2, 3].map((i) => ({ value: String(i), label: `Controller ${i + 1}` })),
      ],
      help: "If the virtual Xbox controller is listed too, pick the real one.",
    },
  ];
  private timer: ReturnType<typeof setInterval> | null = null;
  private tracker = new GamepadTracker();

  triggers() {
    return GAMEPAD_TRIGGERS;
  }

  start(context: ModuleContext): void {
    if (typeof navigator === "undefined" || !navigator.getGamepads) throw new Error("This browser can't read controllers.");
    this.tracker = new GamepadTracker();
    const choice = String(context.settings.pad ?? "auto");
    let connectedId: string | null = null;
    this.timer = setInterval(() => {
      const pads = [...navigator.getGamepads()].filter((p): p is Gamepad => p !== null && p.connected);
      const pad = choice === "auto" ? pads[0] : pads.find((p) => p.index === Number(choice));
      if ((pad?.id ?? null) !== connectedId) {
        connectedId = pad?.id ?? null;
        context.report(pad ? `using "${pad.id}"${pad.mapping === "standard" ? "" : " (its buttons may be in an unusual order)"}.` : "no controller connected.");
      }
      const snapshot: PadSnapshot | null = pad ? { buttons: pad.buttons.map((b) => b.value), axes: [...pad.axes] } : null;
      for (const signal of this.tracker.update(snapshot)) context.emit(signal);
    }, POLL_MS);
  }

  stop(): void {
    if (this.timer) clearInterval(this.timer);
    this.timer = null;
  }
}
