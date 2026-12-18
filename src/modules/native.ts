import type { KnownTrigger } from "../core/layout";
import type { ModuleContext, OverjoyedModule } from "../core/modules";
import type { Bridge, BridgeInput } from "../bridge/messages";

/**
 * Inputs only the C# app can read (a pad while a game has focus, serial switches, game telemetry), passed on from
 * the bridge's input.signal events. Their triggers come from the C# app's hello / inputs.changed.
 */
export class NativeInputsModule implements OverjoyedModule {
  readonly id = "native";
  readonly name = "Inputs from the Overjoyed app";
  readonly description = "Devices the Overjoyed app on Windows reads for us, e.g. while a game is in front.";
  readonly enabledByDefault = true;
  private inputs: BridgeInput[] = [];
  private cleanup: (() => void) | null = null;

  constructor(private readonly bridge: Bridge) {
    bridge.on("inputs.changed", (d) => (this.inputs = d.inputs));
  }

  setInputs(inputs: BridgeInput[]): void {
    this.inputs = inputs;
  }

  triggers(): KnownTrigger[] {
    return this.inputs.flatMap((i) => i.triggers.map((t) => ({ id: t.name, kind: t.kind })));
  }

  start(context: ModuleContext): void {
    this.cleanup = this.bridge.on("input.signal", (d) => context.emit({ trigger: d.trigger, kind: d.kind, x: d.x, y: d.y }));
  }

  stop(): void {
    this.cleanup?.();
    this.cleanup = null;
  }
}
