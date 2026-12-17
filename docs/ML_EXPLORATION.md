# Machine learning and RL in Overjoyed: options (exploration)

Written Dec 14 for the C# version. **Since Dec 17 the interface is a website** ([STACK_DECISION.md](STACK_DECISION.md)):
the ideas carry over unchanged, but the class names and code sketches below refer to the C# code at commit
[`d229e3f`](https://github.com/SrimanRatnapu/overjoyed/tree/d229e3f417d3dd89c0c8b3860a8524d26120cf54). In the web
version, "Core" is `src/core`, `settings.json` is the player's profile, and an API key for Option B would live in
Anthony's C# app, never in the page.

Nothing here is built yet. This is a map of where a model could help, what each option would take,
and which ones are worth doing.

## Short answer

| Option | What it does | Kind of ML | Worth it? | Size |
|---|---|---|---|---|
| **A. Adaptive dwell** | Learns how long *this* player needs to hover before a slice presses: fewer accidental presses, less waiting | Reinforcement learning, as a small "bandit" (see Option A) | **Yes, first.** Small, local, explainable, testable without Windows | ~1 day |
| **B. "Describe your game" layouts** | The player (or a helper) describes the game's controls and their abilities; Claude suggests a layout, which opens in the editor | A large language model (Claude API) | **Yes, second.** A strong demo and a real time-saver, but it needs the network and an API key | ~1–2 days |
| C. Learned tremor filter | Learns the player's own tremor and filters it out of sticks and the dial | Online estimation (a Kalman filter); later a small trained model | Later. B3/B4 are the hand-tuned first version | 2–4 days |
| D. Aim assist / RL agent | Nudges aim towards targets, or an RL agent plays to test layouts | Computer vision + deep RL | Not now: needs game-specific vision, lots of data and safety work | Weeks |

**Recommendation:** don't put any of this in the Jan 6 demo's critical path. Build **A** after the demo, behind a
setting that's off by default. Try **B** as a stretch if the demo is otherwise done.

## Where a model would plug in

The framework already has the right seams. None of the options needs a change to `Modules.cs`.

- **Processors** (`IProcessor`, between inputs and the layout) see every signal and can change or drop it. A learned
  filter (C) is a processor.
- **The dial** (`DialInput`) owns dwell. An adaptive dwell (A) watches the dial's presses and sets `DwellTime`,
  within limits.
- **Layout files and the editor** (`LayoutStore`, `LayoutDraft`, `LayoutEditorOptions`) already validate everything.
  A generated layout (B) only has to produce JSON that passes the same checks, and then the person reviews it.
- **Settings** (`settings.json`) is where anything learned is stored, locally.

## Guardrails (for every option)

These matter more here than in most apps, because the person using it may not be able to fix a surprise quickly.

- **The player stays in control.** Off by default, one switch to turn it off, and "reset to what I had" always works.
- **No surprises.** Changes are small and gradual, never mid-press. The status line says what changed and why
  ("Dwell is now 500 ms: fewer accidental presses lately").
- **Local by default.** Learned data stays in `settings.json` on the PC. Nothing leaves the machine unless the
  person asks (only B does, and only the text they type).
- **Works without it.** If the model, network or key is missing, the app behaves exactly as it does today.
- **Tested like the rest.** Logic lives in Core with unit tests and simulated players, so it's checked without
  Windows.

---

## Option A: adaptive dwell (start here)

**The problem.** Dwell time is a trade-off. Too short, and a tremor or a pass across a slice presses it by mistake.
Too long, and every press is slow and tiring. The right value differs per person, per day, and even per slice (a
slice in an awkward direction needs longer). Today the player has to find it by trial and error in the main window.

**The idea.** Treat each dwell choice as an option to try, and learn which one gives this player the best balance.
This is a *multi-armed bandit*, the simplest kind of reinforcement learning. It fits well here because each press is
one quick trial, and there's no long chain of actions to plan.

**What counts as success, from signals the app already has:**
- **Probably a mistake:** a slice pressed and released within about 300 ms, followed by a press on a neighbouring
  slice. That's an overshoot or a tremor press.
- **Probably slow:** the pointer sat in a slice for the full dwell, and the player had been holding still for most of
  it. The press was intended, but the wait was longer than needed.
- **Strong signal:** the player changes the dwell setting by hand. That's a correction, and also a new starting
  point.

Score each press as `reward = −(mistake ? 1 : 0) − λ × dwell seconds`. λ says how much waiting costs compared with a
mistake; start with λ = 0.5.

**Algorithm.** Thompson sampling over the existing `DwellChoices` (300/500/800/1200 ms; never 0, which is "off"):
- Keep a Beta(mistakes, good presses) count for each choice. The waiting cost is known, so only the mistake rate is
  learned.
- Every 20 presses, sample a mistake rate for each choice, pick the one with the best expected reward, and move at
  most **one step** towards it.
- Later, per slice: the same counts kept per slice.

**Shape in code** (Core, no Windows, about 100 lines plus tests):

```csharp
/// Learns a good dwell time for one player from how their presses go. Off unless the user turns it on.
public sealed class DwellTuner
{
    public DwellTuner(DialInput dial, Random random, double waitCost = 0.5) { ... }

    /// Feed it every press the dial sends (subscribe to SignalRaised) with the time it happened.
    public void Observe(Signal signal, TimeSpan at) { ... }

    /// The dwell it would use now, and why, for the status line.
    public (TimeSpan Dwell, string Reason) Suggest() { ... }

    /// What it has learned, for settings.json, so learning carries over between sessions.
    public DwellStats Stats { get; }
}
```

**Testing it without a person.** Build *simulated players* in the tests: a pointer path towards a target slice, with
tremor (random jitter of a given size) and overshoot. Then check that:
- a steady player is moved to a short dwell;
- a player with a strong tremor is moved to a longer dwell;
- it never moves more than one step at a time, and never goes outside the choices;
- it settles, without flip-flopping between two values.

The simulated players can also measure the effect: mistakes per 100 presses and seconds per press, before and after.

**In the app.** In the Dial section, add a check box "Let Overjoyed adjust dwell time" (off by default). The status
line says each change, and turning the box off returns to the value you picked by hand.

---

## Option B: "describe your game", with Claude

**The idea.** In Edit layouts, add a **Suggest a layout…** button. The person types something like *"Shotgun King:
move with the left stick, aim with the right stick, A to shoot, B to reload. I can use the dial and one gamepad
button. I can't hold buttons for long."* Claude replies with a layout. It opens as a **new, unsaved layout** in the
editor, where the person checks it, uses Try it, and saves. Nothing is applied without their review.

**Why it fits.** Making a layout is the hardest part for a new user. The model only fills in a form the app already
validates, so a wrong suggestion costs a review, not a broken game.

**How:**
- **SDK:** the official Anthropic C# SDK (NuGet package `Anthropic`) in a small `LayoutSuggester` class in the App.
  Not in Core: Core stays offline.
- **Model:** `claude-opus-5-5`.
- **Structured outputs:** the request includes a JSON schema whose `trigger`, `output` and `behavior` fields are
  *enums*, filled from the real modules at runtime (`LayoutEditorOptions`). The model can't invent a trigger. The
  reply is still parsed with `LayoutStore.Parse` (strict) and checked with `LayoutDraft.Check`, and any control that
  doesn't fit its output is shown as a problem in the editor.
- **Treat the reply as untrusted.** The description can contain anything, including text copied from a web page
  that tells the model what to do. So the schema leaves out `games` (the person types those, or auto-switch would
  start using the layout by itself), makes `control` an enum too (all controls of all outputs), and caps `bindings`
  with `maxItems` (say 40). Scale stays within `Binding.MaxScale`. Keys such as Alt and F4 on one trigger get the
  editor's usual shortcut note, and nothing is saved or started without the person.
- **Prompt:** the system prompt explains bindings, Hold/Tap/Toggle and the accessibility goals (fewer simultaneous
  presses, Toggle for long holds, the dial for directions). The user message is what they typed. Keep the system
  prompt and schema fixed, so prompt caching applies.

```csharp
using Anthropic;
using Anthropic.Models.Messages;

AnthropicClient client = new(); // credentials from `ant auth login`, or the ANTHROPIC_API_KEY environment variable

var reply = await client.Messages.Create(new MessageCreateParams
{
    Model = "claude-opus-5-5",
    MaxTokens = 4096,
    System = systemPrompt,                       // fixed: what layouts are, what helps players with limited motor control
    Messages = [new UserMessageParam { Content = description }],
    OutputConfig = new OutputConfig
    {
        Format = new JsonOutputFormat { Schema = LayoutSchema.Build(options) }, // enums from the real modules
    },
});
// If reply.StopReason is "refusal" or "max_tokens", there's no usable layout: say so and leave the editor as it was.
// Otherwise the JSON text in the reply → LayoutStore.Parse → LayoutDraft → shown in the editor, unsaved.
```

**Cost and time.** One suggestion is about 3,000 input and 1,000 output tokens, which is about **$0.03** at Opus 5.5
prices ($4 / $20 per million tokens). It takes a few seconds, so the editor shows "Asking Claude…" (announced to
Narrator) and stays usable meanwhile. Cancel and network failures leave the editor as it was.

**Privacy and keys.**
- Only the typed description and the list of control names are sent: no screen, no files, no usage data.
- It's opt-in, and the window says what is sent and where.
- Never put an API key in the repo or the app. For the demo, set the key up on the demo PC only (`ant auth login`,
  or `ANTHROPIC_API_KEY`). A shipped version would need a proper way for users or the Jett Foundation to supply a
  key, such as a small server that holds it. Decide that before going beyond a demo. Such a server would spend the
  key's money for anyone who can reach it, so it needs its own sign-in and a per-user rate limit, and it should only
  pass on requests in this one shape (the fixed prompt and schema), not act as a general proxy.

**Testing.**
- The parsing and checking path is tested with saved example replies, no network needed.
- A handful of real descriptions (Shotgun King, a platformer, a menu game) make a small *eval*: does the suggested
  layout load, does it use only the abilities described, would a person keep it? Run it by hand when the prompt
  changes.

---

## Option C: learned tremor filter (later)

B3 (stick shaping) and B4 (debounce) are hand-tuned filters with fixed settings. The next step is to learn the
settings per player:
- **Kalman filter** with the noise level estimated from the player's own resting stick or pointer. This is a
  classic, robust approach, needs no training data, and adapts within seconds. It's an `IProcessor`.
- **Small trained model**, later: record raw movement (opt-in, local) while the player does guided targets, then
  train a model that predicts the intended direction. Run it in the app through ONNX Runtime (NuGet
  `Microsoft.ML.OnnxRuntime`) as a processor.

The simulated players from Option A are also the test bench for this.

## Option D: aim assist and RL agents (not now)

- **Aim assist** (the plan's "accessible aim v2") needs to know where targets are. That means screen capture plus an
  object detector per game, then gently steering the stick. Possible for single-player games, but it's game-specific
  work. Some multiplayer games also treat it as cheating, so it should be single-player only and clearly labelled.
- **An RL agent that plays the game** to test layouts needs a simulator or thousands of real runs. It's a research
  project.
- The useful, cheap version of RL here is **offline**: use the simulated players as an environment, and let an
  optimiser search the dial's settings (dead zone, slice count, dwell) for each kind of player. That can come
  straight after Option A.

## Suggested order

1. After Jan 6: **Option A**, Core class and simulated-player tests first, then the check box. About a day.
2. If the demo work finishes early, or after A: **Option B** as an experiment on the demo PC, behind a button that
   only appears when a key is configured.
3. Spring: **Option C** (Kalman filter) together with B3/B4's processors, then the offline tuning from **Option D**.
