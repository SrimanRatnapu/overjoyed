using System.Globalization;

namespace Overjoyed.Core;

/// <summary>
/// The layout editor's working copy of one layout (task A6). Changes happen on a copy, so the original layout is never
/// touched: ToLayout() gives the result to save. Knows whether anything changed since it was opened or last saved,
/// and what's wrong before saving. The editor window only shows this; the logic lives here so it can be tested.
/// </summary>
public sealed class LayoutDraft
{
    private readonly List<Binding> _bindings;
    private string _saved;

    /// <param name="layout">The layout to edit. It's copied, never changed.</param>
    /// <param name="isNew">True for a layout that isn't saved anywhere yet: it counts as changed until it's saved.</param>
    public LayoutDraft(Layout layout, bool isNew = false)
    {
        ArgumentNullException.ThrowIfNull(layout);
        Name = layout.Name;
        GamesText = FormatGames(layout.Games);
        _bindings = layout.Bindings.Select(b => b.Clone()).ToList();
        IsNew = isNew;
        _saved = Snapshot();
    }

    public string Name { get; set; }

    /// <summary>The game process names as the user types them: "notepad, ShotgunKing".</summary>
    public string GamesText { get; set; }

    /// <summary>GamesText as a list (see ParseGames).</summary>
    public IReadOnlyList<string> Games => ParseGames(GamesText);

    /// <summary>Copies of the bindings, in order. Change them with Add, Update, Remove and Move.</summary>
    public IReadOnlyList<Binding> Bindings => _bindings.Select(b => b.Clone()).ToList();

    /// <summary>True until the first save of a layout made with New or Duplicate.</summary>
    public bool IsNew { get; private set; }

    /// <summary>True if saving would change something (or it's a new layout). Ignores spaces around names and commas.</summary>
    public bool IsDirty => IsNew || Snapshot() != _saved;

    /// <summary>Call after a successful save: what's here now is the new "unchanged" state.</summary>
    public void MarkSaved()
    {
        IsNew = false;
        _saved = Snapshot();
    }

    /// <summary>A new layout with the name trimmed, the games parsed and copies of the bindings.</summary>
    public Layout ToLayout() => new()
    {
        Name = Name.Trim(),
        Games = ParseGames(GamesText).ToList(),
        Bindings = _bindings.Select(b => b.Clone()).ToList(),
    };

    /// <summary>Add a copy of the binding at the end. Returns its index.</summary>
    public int Add(Binding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _bindings.Add(binding.Clone());
        return _bindings.Count - 1;
    }

    /// <summary>Replace the binding at index with a copy of this one.</summary>
    public void Update(int index, Binding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        CheckIndex(index);
        _bindings[index] = binding.Clone();
    }

    public void Remove(int index)
    {
        CheckIndex(index);
        _bindings.RemoveAt(index);
    }

    /// <summary>Swap the binding with the one above it. Returns its new index (the same if it's already first).</summary>
    public int MoveUp(int index)
    {
        CheckIndex(index);
        if (index == 0) return 0;
        (_bindings[index - 1], _bindings[index]) = (_bindings[index], _bindings[index - 1]);
        return index - 1;
    }

    /// <summary>Swap the binding with the one below it. Returns its new index (the same if it's already last).</summary>
    public int MoveDown(int index)
    {
        CheckIndex(index);
        if (index == _bindings.Count - 1) return index;
        (_bindings[index + 1], _bindings[index]) = (_bindings[index], _bindings[index + 1]);
        return index + 1;
    }

    /// <summary>
    /// What's wrong with adding this binding (replacing: the index it would replace), or null if it's fine:
    /// an empty field, a scale of 0 or less, or another binding with the same trigger, output and control.
    /// </summary>
    public string? ProblemWith(Binding binding, int? replacing = null)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (string.IsNullOrWhiteSpace(binding.Trigger) || string.IsNullOrWhiteSpace(binding.Output) || string.IsNullOrWhiteSpace(binding.Control))
            return "Pick a trigger, an output and a control.";
        if (!(binding.Scale > 0) || binding.Scale > Binding.MaxScale)
            return $"Scale must be a number above 0 and up to {Binding.MaxScale}.";

        for (int i = 0; i < _bindings.Count; i++)
        {
            if (i != replacing && SameAction(_bindings[i], binding))
                return $"Binding {i + 1} already does that.";
        }
        return null;
    }

    /// <summary>
    /// Everything that stops this layout from being saved; empty means it can be saved.
    /// otherLayoutNames: the names of all the other layouts (not this one), to catch a name that's already used.
    /// </summary>
    /// <param name="isMoveTrigger">Says which triggers send Move. Scale only matters for those, so it's only checked
    /// there (a press binding's scale can't even be edited). Null = check every binding's scale.</param>
    public IReadOnlyList<string> Check(IEnumerable<string> otherLayoutNames, Func<string, bool>? isMoveTrigger = null)
    {
        ArgumentNullException.ThrowIfNull(otherLayoutNames);
        var problems = new List<string>();
        var name = Name.Trim();

        if (name.Length == 0)
            problems.Add("Give the layout a name.");
        else if (otherLayoutNames.Any(other => string.Equals(other.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            problems.Add($"Another layout is already called {name}.");

        for (int i = 0; i < _bindings.Count; i++)
        {
            var b = _bindings[i];
            if (string.IsNullOrWhiteSpace(b.Trigger) || string.IsNullOrWhiteSpace(b.Output) || string.IsNullOrWhiteSpace(b.Control))
                problems.Add($"Binding {i + 1}: pick a trigger, an output and a control.");
            if ((isMoveTrigger is null || isMoveTrigger(b.Trigger)) && (!(b.Scale > 0) || b.Scale > Binding.MaxScale))
                problems.Add($"Binding {i + 1}: scale must be a number above 0 and up to {Binding.MaxScale}.");

            var first = _bindings.FindIndex(0, i, b => SameAction(b, _bindings[i]));
            if (first >= 0)
                problems.Add($"Binding {i + 1} does the same as binding {first + 1}.");
        }
        return problems;
    }

    /// <summary>
    /// "notepad, ShotgunKing.exe, Notepad" → ["notepad", "ShotgunKing"]: split at commas, spaces trimmed, a trailing
    /// ".exe" dropped (Windows names processes without it), empty entries and repeats (any letter case) left out.
    /// </summary>
    public static IReadOnlyList<string> ParseGames(string? text)
    {
        var games = new List<string>();
        foreach (var part in (text ?? "").Split(','))
        {
            var game = part.Trim();
            if (game.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) game = game[..^4].TrimEnd();
            if (game.Length > 0 && !games.Contains(game, StringComparer.OrdinalIgnoreCase)) games.Add(game);
        }
        return games;
    }

    public static string FormatGames(IEnumerable<string> games) => string.Join(", ", games);

    /// <summary>Read a scale typed by the user: "1.5" always works, and so does "1,5" where that's the decimal mark.</summary>
    public static bool TryParseScale(string? text, out float scale)
    {
        text = text?.Trim() ?? "";
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out scale) && float.IsFinite(scale)
            || float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out scale) && float.IsFinite(scale))
            return true;
        scale = 0;
        return false;
    }

    // "R": the shortest text that reads back as the same number, so showing and saving a scale never changes it
    // (0.0004 used to show as "0", which then couldn't be saved).
    public static string FormatScale(float scale) => scale.ToString("R", CultureInfo.CurrentCulture);

    // Two bindings that drive the same control from the same trigger. Behavior and scale don't matter: two of them
    // would fight over the control (and the engine tracks held controls by output and control only).
    private static bool SameAction(Binding a, Binding b) =>
        string.Equals(a.Trigger, b.Trigger, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.Output, b.Output, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.Control, b.Control, StringComparison.OrdinalIgnoreCase);

    private void CheckIndex(int index) => ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_bindings.Count, nameof(index));

    // Everything that would be saved, as one string (not JSON: that can't hold a scale such as NaN).
    private string Snapshot()
    {
        var layout = ToLayout();
        return string.Join("\n", layout.Bindings
            .Select(b => string.Join("\u001f", b.Trigger, b.Output, b.Control, b.Behavior, b.Scale.ToString("R", CultureInfo.InvariantCulture)))
            .Prepend(string.Join("\u001f", layout.Games))
            .Prepend(layout.Name));
    }
}

/// <summary>One entry of the editor's Trigger list. ToString is what the list shows and Narrator reads.</summary>
public sealed record TriggerOption(string Id, bool IsMove)
{
    public override string ToString() => IsMove ? $"{Id} (stick)" : Id;
}

/// <summary>
/// The choices the layout editor's dropdowns offer, taken from the real modules, so a typo is impossible.
/// A stick trigger (IHasMoveTriggers) only gets the controls its output lists in IHasMoveControls; a press only
/// gets the others. That stops bindings that would silently do nothing.
/// </summary>
public sealed class LayoutEditorOptions
{
    private readonly HashSet<string> _moveTriggers;

    public LayoutEditorOptions(IEnumerable<IInputModule> inputs, IEnumerable<IOutputModule> outputs)
    {
        var inputList = inputs.ToList();
        _moveTriggers = inputList.OfType<IHasMoveTriggers>().SelectMany(i => i.MoveTriggers).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Triggers = inputList.SelectMany(i => i.Triggers)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(t => new TriggerOption(t, _moveTriggers.Contains(t)))
            .ToList();
        Outputs = outputs.ToList();
    }

    /// <summary>Every input's triggers, in module order.</summary>
    public IReadOnlyList<TriggerOption> Triggers { get; }

    public IReadOnlyList<IOutputModule> Outputs { get; }

    public static IReadOnlyList<Behavior> Behaviors { get; } = Enum.GetValues<Behavior>();

    public bool IsMoveTrigger(string trigger) => _moveTriggers.Contains(trigger);

    public TriggerOption? FindTrigger(string? id) =>
        Triggers.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public IOutputModule? FindOutput(string? id) =>
        Outputs.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The output's controls that this trigger can drive: for a stick, the ones that react to Move; for a press,
    /// the rest. Empty if the output is unknown, or it has nothing for this kind of trigger (a keyboard has no sticks).
    /// </summary>
    public IReadOnlyList<string> ControlsFor(string? outputId, string? trigger)
    {
        if (FindOutput(outputId) is not { } output || trigger is null) return Array.Empty<string>();
        var isMove = IsMoveTrigger(trigger);
        return output.Controls.Where(c => OutputTester.IsMoveControl(output, c) == isMove).ToList();
    }

    /// <summary>
    /// The binding the editor's form describes, or a problem to show instead. Behavior only matters for a press and
    /// scale only for a stick, so the one that doesn't matter is stored as its default.
    /// </summary>
    public Binding? TryMakeBinding(string? trigger, string? outputId, string? control, Behavior behavior, string? scaleText, out string? problem)
    {
        if (FindTrigger(trigger) is not { } triggerOption)
        {
            problem = "Pick a trigger.";
            return null;
        }
        if (FindOutput(outputId) is not { } output)
        {
            problem = "Pick an output.";
            return null;
        }
        var controls = ControlsFor(output.Id, triggerOption.Id);
        var match = controls.FirstOrDefault(c => string.Equals(c, control, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            problem = controls.Count == 0
                ? $"{output.DisplayName} has nothing a {(triggerOption.IsMove ? "stick" : "press")} can drive. Pick another output."
                : "Pick a control.";
            return null;
        }

        float scale = 1;
        if (triggerOption.IsMove && (!LayoutDraft.TryParseScale(scaleText, out scale) || scale <= 0 || scale > Binding.MaxScale))
        {
            problem = $"Scale must be a number above 0 and up to {Binding.MaxScale}, for example 1 or 1.5.";
            return null;
        }

        problem = null;
        return new Binding
        {
            Trigger = triggerOption.Id,
            Output = output.Id,
            Control = match,
            Behavior = triggerOption.IsMove ? Behavior.Hold : behavior,
            Scale = scale,
        };
    }

    /// <summary>A binding in words, e.g. "dial.north → keyboard W, Tap" or "gamepad.LeftStick → xbox LeftStick, scale 1.5".</summary>
    public string Describe(Binding binding) =>
        IsMoveTrigger(binding.Trigger)
            ? $"{binding.Trigger} → {binding.Output} {binding.Control}, scale {LayoutDraft.FormatScale(binding.Scale)}"
            : $"{binding.Trigger} → {binding.Output} {binding.Control}, {binding.Behavior}";
}

/// <summary>Things worth a word in the editor that aren't mistakes: the layout still saves.</summary>
public static class LayoutNotes
{
    private static readonly string[] Modifiers = ["Ctrl", "Alt", "Shift"];

    // Programs that are almost always in front for reasons other than a game.
    private static readonly string[] NotGames = ["explorer", "chrome", "msedge", "firefox", "ApplicationFrameHost", "Overjoyed.App", "Overjoyed"];

    /// <summary>
    /// A note when one trigger presses a modifier and another key together (e.g. Alt and F4): Windows reads that as a
    /// shortcut, which can close or leave the game. Null when there's nothing to say.
    /// </summary>
    public static string? Chord(IEnumerable<Binding> bindings, string trigger)
    {
        var keys = bindings
            .Where(b => b.Output.Equals("keyboard", StringComparison.OrdinalIgnoreCase)
                        && b.Trigger.Equals(trigger, StringComparison.OrdinalIgnoreCase))
            .Select(b => b.Control)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var modifiers = keys.Where(k => Modifiers.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        var others = keys.Except(modifiers, StringComparer.OrdinalIgnoreCase).ToList();
        if (modifiers.Count == 0 || others.Count == 0) return null;

        bool Has(string key) => keys.Contains(key, StringComparer.OrdinalIgnoreCase);
        var danger = Has("Alt") && Has("F4") ? " Alt and F4 together close the game."
            : Has("Alt") && Has("Tab") ? " Alt and Tab together switch away from the game."
            : Has("Ctrl") && Has("Escape") ? " Ctrl and Escape together open the Start menu."
            : "";
        return $"Note: {trigger} presses {string.Join(" and ", keys)} together, which Windows may read as a shortcut.{danger}";
    }

    /// <summary>A note for programs in Games that aren't games (a browser, File Explorer): auto-switch would pick
    /// this layout whenever they're in front. Null when there's nothing to say.</summary>
    public static string? NotAGame(IEnumerable<string> games)
    {
        var listed = games.Where(g => NotGames.Any(n => GameNames.Same(g, n))).ToList();
        if (listed.Count == 0) return null;
        return $"Note: {string.Join(", ", listed)} {(listed.Count == 1 ? "isn't a game" : "aren't games")}: auto-switch will " +
               "use this layout whenever " + (listed.Count == 1 ? "it's" : "one of them is") + " in front.";
    }
}

public static class LayoutNames
{
    /// <summary>wanted if no layout has that name yet (ignoring letter case), otherwise "wanted 2", "wanted 3"...</summary>
    public static string MakeUnique(string wanted, IEnumerable<string> taken)
    {
        var names = taken.Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        wanted = wanted.Trim();
        if (!names.Contains(wanted)) return wanted;
        for (int i = 2; ; i++)
        {
            var name = $"{wanted} {i}";
            if (!names.Contains(name)) return name;
        }
    }
}
