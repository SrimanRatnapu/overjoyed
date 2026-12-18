export function HelpPage() {
  return (
    <>
      <section className="card">
        <h3>Keyboard</h3>
        <dl>
          <dt>Alt+S</dt>
          <dd>Start or stop, from anywhere.</dd>
          <dt>Tab, Shift+Tab</dt>
          <dd>Move between controls. Focus always shows a bright outline.</dd>
          <dt>Arrow keys on the dial</dt>
          <dd>Hold an arrow to press that slice; let go to release it.</dd>
          <dt>Escape on the dial</dt>
          <dd>Let go of the slice.</dd>
        </dl>
      </section>
      <section className="card">
        <h3>The dial</h3>
        <p>
          Move the pointer into a slice to press it, out of it (or into the middle) to let go. No clicking: clicking
          would take focus away from the game. With a <strong>dwell time</strong> (Settings), a slice only presses
          after the pointer has stayed on it that long, and short twitches out of a slice are forgiven.
        </p>
      </section>
      <section className="card">
        <h3>Layouts and games</h3>
        <p>
          A layout says what each input does. Make one in the Controller designer. List a game's program name in a
          layout's games, and the hub switches to it when that game comes to the front.
        </p>
      </section>
    </>
  );
}
