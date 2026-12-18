import type { KnownOutput, KnownTrigger } from "./layout";

// The outputs the C# app offers (names from docs/BRIDGE_API.md) and the triggers of the built-in input modules.
// The validator and the controller designer use these; once the bridge answers `outputs.list`, its answer wins.

const KEY_NAMES = [
  ..."ABCDEFGHIJKLMNOPQRSTUVWXYZ",
  ..."0123456789",
  ...Array.from({ length: 12 }, (_, i) => `F${i + 1}`),
  "Space", "Enter", "Escape", "Tab", "Backspace", "Shift", "Ctrl", "Alt", "Up", "Down", "Left", "Right",
];

const XBOX_BUTTONS = ["A", "B", "X", "Y", "LB", "RB", "LT", "RT", "LS", "RS", "Start", "Back", "Guide", "Up", "Down", "Left", "Right"];
const DIRECTIONS = ["Up", "Down", "Left", "Right"];

export const BUILTIN_OUTPUTS: KnownOutput[] = [
  { id: "keyboard", name: "Keyboard", controls: KEY_NAMES.map((name) => ({ name, kind: "button" as const })) },
  {
    id: "mouse",
    name: "Mouse",
    controls: [
      { name: "Left", kind: "button" },
      { name: "Right", kind: "button" },
      { name: "Middle", kind: "button" },
      { name: "Cursor", kind: "cursor" },
    ],
  },
  {
    id: "xbox",
    name: "Virtual Xbox controller",
    controls: [
      ...XBOX_BUTTONS.map((name) => ({ name, kind: "button" as const })),
      ...["LeftStick", "RightStick"].flatMap((stick) => DIRECTIONS.map((d) => ({ name: `${stick}.${d}`, kind: "button" as const }))),
      { name: "LeftStick", kind: "stick" },
      { name: "RightStick", kind: "stick" },
    ],
  },
];

/** Gamepad buttons in the browser's "standard" mapping order (index = button number). */
export const GAMEPAD_BUTTONS = [
  "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "Back", "Start", "LS", "RS", "Up", "Down", "Left", "Right", "Guide",
] as const;

export const GAMEPAD_TRIGGERS: KnownTrigger[] = [
  ...GAMEPAD_BUTTONS.map((b) => ({ id: `gamepad.${b}`, kind: "press" as const })),
  { id: "gamepad.LeftStick", kind: "move" },
  { id: "gamepad.RightStick", kind: "move" },
];

/** Keys a switch (or a keyboard) can send to the hub while it's focused. */
export const KEY_TRIGGER_NAMES = [..."ABCDEFGHIJKLMNOPQRSTUVWXYZ", ..."0123456789", "Space", "Enter", "Up", "Down", "Left", "Right"];

export const KEY_TRIGGERS: KnownTrigger[] = KEY_TRIGGER_NAMES.map((k) => ({ id: `keys.${k}`, kind: "press" as const }));

/** The dial's triggers for a slice count: 4 slices are named, others are numbered. */
export function dialTriggers(sliceCount: number): KnownTrigger[] {
  return dialSliceNames(sliceCount).map((name) => ({ id: `dial.${name}`, kind: "press" as const }));
}

export function dialSliceNames(sliceCount: number): string[] {
  if (sliceCount === 4) return ["north", "east", "south", "west"];
  return Array.from({ length: sliceCount }, (_, i) => `slice${i}`);
}
