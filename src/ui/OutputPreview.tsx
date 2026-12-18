/**
 * What the mock bridge is holding right now, for the demo and for testing on a Mac.
 *
 * TODO (Person B, task B4, stretch): draw an Xbox-style controller in SVG that lights up, as specced in
 * docs/PERSON_B_TASKS.md. Until then this is a plain list, so the demo still shows what's pressed.
 */
export function OutputPreview({ pressed, sticks }: { pressed: ReadonlySet<string>; sticks: Readonly<Record<string, { x: number; y: number }>> }) {
  const held = [...pressed];
  const pushed = Object.entries(sticks).filter(([, s]) => s.x !== 0 || s.y !== 0);
  return (
    <div>
      <h3>Held now</h3>
      {held.length === 0 && pushed.length === 0 ? (
        <p>Nothing.</p>
      ) : (
        <ul className="held">
          {held.map((k) => (
            <li key={k}>{k}</li>
          ))}
          {pushed.map(([k, s]) => (
            <li key={k}>
              {k} ({s.x.toFixed(2)}, {s.y.toFixed(2)})
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
