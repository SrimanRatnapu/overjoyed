import { KEY_TRIGGERS, KEY_TRIGGER_NAMES } from "../core/builtins";
import type { ModuleContext, OverjoyedModule } from "../core/modules";

/**
 * Keyboard-style switches: most adaptive switches type a key (Space, Enter, 1, 2...). Raises keys.Space and so on.
 *
 * A page only gets keys while it's focused, and the hub itself is used with the keyboard. So this module only
 * listens while focus is on the "switch area" (the dial, or nothing in particular), never while a button, list or
 * text box has focus. Keys from a switch while a game is in front have to come from the C# app (input.signal).
 */
export class KeysModule implements OverjoyedModule {
  readonly id = "keys";
  readonly name = "Keyboard and switches";
  readonly description = "Switches and keys pressed while the dial or the page itself has focus.";
  readonly enabledByDefault = false;
  private cleanup: (() => void) | null = null;

  triggers() {
    return KEY_TRIGGERS;
  }

  start(context: ModuleContext): void {
    const handle = (e: KeyboardEvent, kind: "press" | "release") => {
      if (e.ctrlKey || e.altKey || e.metaKey || !isSwitchArea(e.target)) return;
      const name = keyName(e);
      if (!name) return;
      e.preventDefault();
      if (kind === "press" && e.repeat) return;
      context.emit({ trigger: `keys.${name}`, kind });
    };
    const down = (e: KeyboardEvent) => handle(e, "press");
    const up = (e: KeyboardEvent) => handle(e, "release");
    window.addEventListener("keydown", down);
    window.addEventListener("keyup", up);
    this.cleanup = () => {
      window.removeEventListener("keydown", down);
      window.removeEventListener("keyup", up);
    };
  }

  stop(): void {
    this.cleanup?.();
    this.cleanup = null;
  }
}

const ARROWS: Record<string, string> = { ArrowUp: "Up", ArrowDown: "Down", ArrowLeft: "Left", ArrowRight: "Right" };

export function keyName(e: Pick<KeyboardEvent, "key" | "code">): string | null {
  let name: string | undefined;
  if (e.key === " ") name = "Space";
  else if (e.key === "Enter") name = "Enter";
  else if (ARROWS[e.key]) name = ARROWS[e.key];
  else if (/^Key[A-Z]$/.test(e.code)) name = e.code.slice(3);
  else if (/^(Digit|Numpad)[0-9]$/.test(e.code)) name = e.code.slice(-1);
  return name && KEY_TRIGGER_NAMES.includes(name) ? name : null;
}

/** The body, or an element marked data-switch-area (the dial). Never a control the player is using. */
function isSwitchArea(target: EventTarget | null): boolean {
  if (!(target instanceof Element)) return true;
  if (target === document.body) return true;
  return target.closest("[data-switch-area]") !== null;
}
