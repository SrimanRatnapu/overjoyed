import { dialTriggers } from "../core/builtins";
import { DialLogic } from "../core/dial";
import type { ModuleContext, OverjoyedModule } from "../core/modules";
import { realTimers } from "../core/signal";

/**
 * The on-screen dial. The view (src/ui/DialView.tsx) feeds it pointer positions or keyboard choices; DialLogic turns
 * them into dial.north... signals. Dwell and grace come from the player's settings, set by the hub.
 */
export class DialModule implements OverjoyedModule {
  readonly id = "dial";
  readonly name = "On-screen dial";
  readonly description = "Hover a slice of the dial to press it. Works with any pointer: mouse, head mouse, eye gaze.";
  readonly enabledByDefault = true;
  readonly settingsSchema = [
    {
      key: "slices",
      label: "Number of slices",
      type: "choice" as const,
      default: "4",
      choices: [
        { value: "4", label: "4 (north, east, south, west)" },
        { value: "8", label: "8" },
      ],
    },
  ];

  logic: DialLogic | null = null;
  private dwellMs = 0;
  private graceMs = 0;
  private readonly listeners = new Set<() => void>();

  triggers(settings: Readonly<Record<string, unknown>>) {
    return dialTriggers(Number(settings.slices ?? 4));
  }

  start(context: ModuleContext): void {
    this.logic = new DialLogic(realTimers, context.emit, {
      sliceCount: Number(context.settings.slices ?? 4),
      dwellMs: this.dwellMs,
      graceMs: this.dwellMs > 0 ? this.graceMs : 0,
    });
    this.logic.onChange = () => this.changed();
    this.changed();
  }

  stop(): void {
    this.logic?.letGo();
    this.logic = null;
    this.changed();
  }

  /** Dwell and grace from the player's settings. Grace only applies with dwell on, as in the C# version. */
  setTiming(dwellMs: number, graceMs: number): void {
    this.dwellMs = dwellMs;
    this.graceMs = graceMs;
    if (this.logic) {
      this.logic.letGo();
      this.logic.dwell = dwellMs;
      this.logic.grace = dwellMs > 0 ? graceMs : 0;
    }
  }

  /** For the view: redraw when the dial changes or starts and stops. */
  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  private changed(): void {
    for (const l of this.listeners) l();
  }
}
