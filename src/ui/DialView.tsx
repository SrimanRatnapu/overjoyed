import { useEffect, useReducer, useRef, type KeyboardEvent, type PointerEvent } from "react";
import { dialSliceNames } from "../core/builtins";
import { useHub } from "./useHub";

const VIEW = 200; // the SVG's own units; it's drawn at the player's dial size
const R = 96;
const DEAD = 40 * (VIEW / 280); // the dead zone in view units at the default size

/**
 * The dial on screen. Hover a slice to press it (no click needed); hold an arrow key while it has focus to do the
 * same from the keyboard. Pointer positions go to DialLogic in units of the default 280 px dial, so the dead zone matches the drawing.
 */
export function DialView() {
  const [state, hub] = useHub();
  const dial = hub.dial;
  const [, redraw] = useReducer((n: number) => n + 1, 0);
  const svg = useRef<SVGSVGElement>(null);
  const size = state.profile.settings.dialSize;
  const logic = dial.logic;
  const sliceCount = logic?.sliceCount ?? Number(state.modules.find((m) => m.id === "dial")?.settings.slices ?? 4);
  const names = dialSliceNames(sliceCount);

  useEffect(() => dial.subscribe(redraw), [dial]);
  // Leaving the page (or the dial being hidden) lets go: nothing stays pressed in the game.
  useEffect(() => () => dial.logic?.letGo(), [dial]);

  // While a dwell is waiting, redraw each frame to fill its progress ring.
  const pending = logic?.pendingDwell;
  useEffect(() => {
    if (!pending) return;
    let frame = requestAnimationFrame(function tick() {
      redraw();
      frame = requestAnimationFrame(tick);
    });
    return () => cancelAnimationFrame(frame);
  }, [pending?.slice, pending?.startedAt]);

  const onMove = (e: PointerEvent) => {
    if (!logic || !svg.current) return;
    const box = svg.current.getBoundingClientRect();
    // In units of the default 280 px dial, so the dead zone matches the drawing at any size.
    const scale = 280 / box.width;
    logic.pointer((e.clientX - (box.left + box.width / 2)) * scale, (e.clientY - (box.top + box.height / 2)) * scale);
  };

  const arrowSlice = (key: string): number | null => {
    const step = sliceCount / 4;
    const quarter = { ArrowUp: 0, ArrowRight: 1, ArrowDown: 2, ArrowLeft: 3 }[key];
    return quarter === undefined || !Number.isInteger(step) ? null : quarter * step;
  };

  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === "Escape") {
      logic?.letGo();
      return;
    }
    const slice = arrowSlice(e.key);
    if (slice === null) return;
    e.preventDefault();
    if (!e.repeat) logic?.select(slice);
  };

  const onKeyUp = (e: KeyboardEvent) => {
    if (arrowSlice(e.key) !== null) logic?.select(null);
  };

  const pressed = logic?.currentSlice ?? null;
  const progress = logic?.dwellProgress() ?? null;
  const pressedName = pressed === null ? null : names[pressed];
  const span = 360 / sliceCount;

  return (
    <div className="dial-wrap">
      <div
        data-switch-area
        tabIndex={0}
        role="group"
        aria-label="Dial"
        aria-describedby="dial-help dial-state"
        onKeyDown={onKeyDown}
        onKeyUp={onKeyUp}
        onBlur={() => logic?.letGo()}
        style={{ borderRadius: "50%", width: size, height: size }}
      >
        <svg
          ref={svg}
          className="dial"
          width={size}
          height={size}
          viewBox={`${-VIEW / 2} ${-VIEW / 2} ${VIEW} ${VIEW}`}
          onPointerMove={onMove}
          onPointerLeave={() => logic?.leave()}
          aria-hidden="true"
          style={{ opacity: logic ? 1 : 0.55 }}
        >
          {names.map((name, i) => {
            const mid = i * span;
            const label = polar(mid, (R + DEAD) / 2);
            const cls = pressed === i ? "pressed" : pending?.slice === i ? "waiting" : "";
            return (
              <g key={name}>
                <path className={cls} d={slicePath(mid - span / 2, mid + span / 2)} />
                <text x={label.x} y={label.y} textAnchor="middle" dominantBaseline="middle">
                  {sliceCount === 4 ? name[0]!.toUpperCase() + name.slice(1) : String(i + 1)}
                </text>
              </g>
            );
          })}
          <circle className="centre" r={DEAD} />
          {progress !== null && <circle className="progress" r={DEAD - 6} pathLength={1} strokeDasharray={`${progress} 1`} transform="rotate(-90)" />}
        </svg>
      </div>
      <div>
        <p id="dial-help" className="help">
          {logic
            ? "Hover a slice to press it. With the dial focused, hold an arrow key instead; Escape lets go."
            : "Press Start to use the dial."}
        </p>
        <p id="dial-state">{pressedName ? `Pressed: ${pressedName}.` : "Nothing pressed."}</p>
      </div>
    </div>
  );
}

function polar(deg: number, r: number) {
  const a = ((deg - 90) * Math.PI) / 180;
  return { x: r * Math.cos(a), y: r * Math.sin(a) };
}

function slicePath(from: number, to: number): string {
  const o1 = polar(from, R);
  const o2 = polar(to, R);
  const i1 = polar(to, DEAD);
  const i2 = polar(from, DEAD);
  const large = to - from > 180 ? 1 : 0;
  if (to - from >= 360) return `M ${-R} 0 A ${R} ${R} 0 1 1 ${R} 0 A ${R} ${R} 0 1 1 ${-R} 0 Z`;
  return `M ${o1.x} ${o1.y} A ${R} ${R} 0 ${large} 1 ${o2.x} ${o2.y} L ${i1.x} ${i1.y} A ${DEAD} ${DEAD} 0 ${large} 0 ${i2.x} ${i2.y} Z`;
}
