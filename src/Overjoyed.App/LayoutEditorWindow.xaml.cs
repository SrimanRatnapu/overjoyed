using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

/// <summary>
/// Make, change and delete layouts without editing JSON (task A6). Opened from the main window while the engine is
/// stopped. The logic (copy of the layout, list operations, checks, dropdown choices) is LayoutDraft and
/// LayoutEditorOptions in Core; this window only shows it. Try it uses its own output instances, started on first use,
/// so there's never a second virtual Xbox pad.
/// </summary>
public partial class LayoutEditorWindow : Window
{
    // Keys and clicks go to whatever program is in front, so Try it waits a little for those. The pad works anywhere.
    private static readonly TimeSpan SwitchTime = TimeSpan.FromSeconds(3);
    private static readonly StringComparer FileNames = StringComparer.OrdinalIgnoreCase;

    private readonly LayoutStore _store;
    private readonly IOutputModule[] _outputs = AppModules.CreateOutputs();
    private readonly LayoutEditorOptions _options;
    private readonly HashSet<IOutputModule> _started = new();
    private readonly Dictionary<IOutputModule, string> _unavailable = new();
    private readonly OutputTester _tester = new(TimeProvider.System);

    private IReadOnlyList<StoredLayout> _entries = Array.Empty<StoredLayout>();
    private StoredLayout? _original; // the saved layout being edited, or null for a new one
    private LayoutDraft _draft = new(new Layout { Name = "" });
    private bool _quiet; // true while code fills in the lists, so their SelectionChanged handlers do nothing
    private bool _asking; // true while a Yes/No question is open: Try it's "Stopped" mustn't talk over it

    /// <param name="inputs">The app's input modules: only their trigger lists are used, nothing is started.</param>
    /// <param name="layoutName">The layout to show first (the main window's choice), or null for the first one.</param>
    public LayoutEditorWindow(Window owner, Slider textSize, LayoutStore store, IEnumerable<IInputModule> inputs, string? layoutName)
    {
        InitializeComponent();
        Owner = owner;
        WindowHelpers.KeepFocusInView(this);
        WindowHelpers.FitOnScreen(this);
        SetBinding(FontSizeProperty, new System.Windows.Data.Binding(nameof(Slider.Value)) { Source = textSize });

        _store = store;
        _options = new LayoutEditorOptions(inputs, _outputs);
        NameToSelect = layoutName;

        _tester.Status += message => Dispatcher.InvokeAsync(() => { if (!_asking) SetStatus(message); });
        // Try it sends keys and clicks: they mustn't press this window's buttons (the user's own input still works).
        OwnInputFilter.Attach(this, _tester);

        TriggerPicker.ItemsSource = _options.Triggers;
        OutputPicker.ItemsSource = _options.Outputs;
        BehaviorPicker.ItemsSource = LayoutEditorOptions.Behaviors;

        KeyDown += Window_KeyDown;
        Loaded += (_, _) => FirstLoad(layoutName);
        Closing += Window_Closing;
        Closed += (_, _) => StopOutputs();
    }

    /// <summary>
    /// The layout the main window should pick after the editor closes: the one it had, followed through a rename,
    /// or null if it was deleted.
    /// </summary>
    public string? NameToSelect { get; private set; }

    private void FirstLoad(string? layoutName)
    {
        var result = _store.LoadAll();
        _entries = result.Entries;
        if (_entries.Count == 0)
        {
            Edit(null, new Layout { Name = "New layout" });
            _draft.MarkSaved(); // opening and closing again shouldn't ask to save an untouched, empty layout
            SetStatus("There are no layouts yet, so this is a new one. Give it a name, add bindings, then press Save.");
        }
        else
        {
            Edit(result.Find(layoutName) ?? _entries[0]);
        }

        if (result.DescribeProblems() is { } problems) SetStatus($"{Status.Text} {problems}".Trim());
        if (_entries.Count == 0) FocusName(); // where the instructions say to start
        else LayoutPicker.Focus();
    }

    // ---- Picking, new, duplicate, delete -------------------------------------------------------------------------

    /// <summary>Show a stored layout, or (entry null) a new one that isn't saved yet.</summary>
    private void Edit(StoredLayout? entry, Layout? newLayout = null)
    {
        _original = entry;
        _draft = entry is not null
            ? new LayoutDraft(entry.Layout)
            : new LayoutDraft(newLayout ?? new Layout { Name = "" }, isNew: true);
        // Nothing left to show (the last layout was deleted or discarded): an empty draft only counts as unsaved once
        // it's edited, or closing would ask to save a layout with no name, which can't be saved.
        if (entry is null && newLayout is null) _draft.MarkSaved();

        NameBox.Text = _draft.Name;
        GamesBox.Text = _draft.GamesText;
        ShowBindings(_draft.Bindings.Count > 0 ? 0 : -1);
        if (_draft.Bindings.Count == 0) FillForm(null);
        RefreshPicker();
    }

    private void RefreshPicker()
    {
        _quiet = true;
        try
        {
            LayoutPicker.ItemsSource = _entries;
            LayoutPicker.SelectedItem = _original; // nothing for a new layout
        }
        finally
        {
            _quiet = false;
        }
    }

    private void LayoutPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_quiet || LayoutPicker.SelectedItem is not StoredLayout target || target == _original) return;
        // Ask about unsaved changes after this event, not inside it: saving refills this list.
        Dispatcher.InvokeAsync(() => SwitchTo(target));
    }

    private void SwitchTo(StoredLayout target)
    {
        if (target == _original) return;
        if (!ConfirmLeave())
        {
            RefreshPicker(); // Cancel (or a save that failed): stay on the current layout
            return;
        }
        // If the answer was Save, the list was reloaded: find the layout again by its file.
        Edit(_entries.FirstOrDefault(e => FileNames.Equals(e.FileName, target.FileName)) ?? _entries.FirstOrDefault());
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmLeave()) return;
        var name = LayoutNames.MakeUnique("New layout", _entries.Select(x => x.Layout.Name));
        Edit(null, new Layout { Name = name });
        FocusName();
        SetStatus($"New layout, not saved yet. Give it a name, add bindings with the form, then press Save.");
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmLeave()) return;
        var source = _original?.Layout ?? _draft.ToLayout();
        var copy = source.Clone();
        copy.Name = LayoutNames.MakeUnique($"{source.Name} (copy)", _entries.Select(x => x.Layout.Name));
        // Two layouts for one game would leave auto-switch picking the first: the copy starts with no games.
        var hadGames = copy.Games.Count > 0;
        copy.Games.Clear();
        Edit(null, copy);
        FocusName();
        SetStatus($"{copy.Name} is a copy of {source.Name}, not saved yet. Change what you like, then press Save." +
                  (hadGames ? " Its games list is empty, so auto-switch keeps using the original until you add them." : ""));
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_original is null)
        {
            // A new layout that was never saved: nothing on disk, just drop it.
            if (Ask($"Discard the new layout {DraftName()}?", MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Edit(_entries.FirstOrDefault());
            SetStatus("Discarded the new layout.");
            return;
        }

        var name = _original.Layout.Name;
        if (!_original.CanDelete)
        {
            SetStatus($"{name} is a sample that comes with Overjoyed, so it can't be deleted. Changing it saves your own copy.");
            return;
        }

        var question = _original.HasSample
            ? $"Delete your changes to the sample {name}? The sample comes back as it was."
            : $"Delete the layout {name}? This can't be undone.";
        if (Ask(question, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        var fileName = _original.FileName;
        try
        {
            _store.Delete(_original);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetStatus($"Not deleted: {ex.Message}");
            return;
        }

        _entries = _store.LoadAll().Entries;
        var sample = _entries.FirstOrDefault(x => FileNames.Equals(x.FileName, fileName)); // back if it was a changed sample
        if (string.Equals(NameToSelect, name, StringComparison.OrdinalIgnoreCase)) NameToSelect = sample?.Layout.Name;
        Edit(sample ?? _entries.FirstOrDefault());
        SetStatus(sample is not null ? $"Deleted your changes. The sample {sample.Layout.Name} is back." : $"Deleted {name}.");
    }

    // ---- Saving -----------------------------------------------------------------------------------------------------

    private void Save_Click(object sender, RoutedEventArgs e) => Save();

    /// <summary>Check and save the layout. Shows what's wrong and returns false if it couldn't.</summary>
    private bool Save()
    {
        SyncDraft();
        if (!_draft.IsDirty)
        {
            // Saving an untouched sample would make a copy that hides later changes to the sample.
            SetStatus("Nothing to save: no changes.");
            return true;
        }

        var problems = _draft.Check(_entries.Where(x => x != _original).Select(x => x.Layout.Name),
            trigger => _options.FindTrigger(trigger)?.IsMove == true).ToList();
        var layout = _draft.ToLayout();
        if (problems.Count > 0)
        {
            SetStatus("Not saved. " + string.Join(" ", problems));
            return false;
        }

        var before = _original;
        StoredLayout saved;
        string? warning;
        try
        {
            saved = _store.Save(layout, before, out warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Not saved: {ex.Message}");
            return false;
        }

        if (before is not null && string.Equals(NameToSelect, before.Layout.Name, StringComparison.OrdinalIgnoreCase))
            NameToSelect = layout.Name; // follow a rename

        // Show the name and games the way they were saved (trimmed, repeats dropped), and count that as unchanged.
        _draft.Name = layout.Name;
        _draft.GamesText = LayoutDraft.FormatGames(layout.Games);
        NameBox.Text = _draft.Name;
        GamesBox.Text = _draft.GamesText;
        _draft.MarkSaved();

        _entries = _store.LoadAll().Entries;
        _original = _entries.FirstOrDefault(x => FileNames.Equals(x.FileName, saved.FileName)) ?? saved;
        RefreshPicker();
        SetStatus(string.Join(" ", new[] { SavedMessage(before, saved, layout.Name), warning, SharedGamesNote(layout), LayoutNotes.NotAGame(layout.Games) }
            .Where(m => !string.IsNullOrEmpty(m))));
        return true;
    }

    // Auto-switch keeps the layout in use, but switching into a game picks the first layout (by name) that lists it.
    private string? SharedGamesNote(Layout layout)
    {
        var others = _entries.Where(e => !ReferenceEquals(e.Layout, layout) && !string.Equals(e.Layout.Name, layout.Name, StringComparison.OrdinalIgnoreCase))
            .Select(e => (e.Layout.Name, Shared: e.Layout.Games.Where(g => layout.Games.Any(mine => GameNames.Same(g, mine))).ToList()))
            .Where(x => x.Shared.Count > 0)
            .ToList();
        if (others.Count == 0) return null;
        var first = others[0];
        return $"Note: {first.Name} also lists {string.Join(", ", first.Shared)}. Auto-switch picks the first layout by name for a game.";
    }

    private string SavedMessage(StoredLayout? before, StoredLayout saved, string name)
    {
        if (before is { IsUserFile: false } && FileNames.Equals(before.FileName, saved.FileName))
            return $"Saved {name} as your own copy of the sample.";
        if (before is { HasSample: true } && !FileNames.Equals(before.FileName, saved.FileName))
        {
            var sample = _entries.FirstOrDefault(x => FileNames.Equals(x.FileName, before.FileName));
            return $"Saved {name}. The sample {sample?.Layout.Name ?? before.Layout.Name} is still there too.";
        }
        return $"Saved {name}.";
    }

    /// <summary>
    /// Before leaving a layout with unsaved changes: Yes saves, No throws the changes away, Cancel stays.
    /// True if it's fine to go on.
    /// </summary>
    private bool ConfirmLeave()
    {
        SyncDraft();
        if (!_draft.IsDirty) return true;

        _tester.Stop(); // a key Try it sends later mustn't answer this question
        var question = _draft.IsNew ? $"Save the new layout {DraftName()}?" : $"Save the changes to {DraftName()}?";
        _asking = true;
        MessageBoxResult answer;
        try { answer = MessageBox.Show(this, question, Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes); }
        finally { _asking = false; }
        return answer switch
        {
            MessageBoxResult.Yes => Save(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!ConfirmLeave()) e.Cancel = true;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Save();
            e.Handled = true;
        }
    }

    // The name and games boxes are read when needed, not on every keystroke.
    private void SyncDraft()
    {
        _draft.Name = NameBox.Text;
        _draft.GamesText = GamesBox.Text;
    }

    private string DraftName() => string.IsNullOrWhiteSpace(NameBox.Text) ? "(no name)" : NameBox.Text.Trim();

    private MessageBoxResult Ask(string question, MessageBoxImage icon)
    {
        // A message box is a separate window that OwnInputFilter doesn't cover: a key or click Try it sends later
        // (e.g. a "Y" after a 3-second wait) would answer it. So stop any try first.
        _tester.Stop();
        _asking = true;
        try { return MessageBox.Show(this, question, Title, MessageBoxButton.YesNo, icon, MessageBoxResult.No); }
        finally { _asking = false; }
    }

    private void FocusName()
    {
        NameBox.Focus();
        NameBox.SelectAll();
    }

    // ---- The bindings list --------------------------------------------------------------------------------------------

    /// <summary>Refill the list from the draft and pick one row (-1 for none), keeping keyboard focus in the list.</summary>
    private void ShowBindings(int select)
    {
        var hadFocus = BindingList.IsKeyboardFocusWithin;
        var bindings = _draft.Bindings;
        var rows = bindings.Select((b, i) => new BindingRow($"{i + 1}. {_options.Describe(b)}")).ToList();

        _quiet = true;
        try
        {
            BindingList.ItemsSource = rows;
            BindingList.SelectedIndex = select;
        }
        finally
        {
            _quiet = false;
        }

        if (select >= 0)
        {
            BindingList.ScrollIntoView(rows[select]);
            FillForm(bindings[select]);
        }

        if (hadFocus)
        {
            BindingList.UpdateLayout();
            if (select >= 0 && BindingList.ItemContainerGenerator.ContainerFromIndex(select) is ListBoxItem row) row.Focus();
            else BindingList.Focus();
        }
    }

    private void BindingList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_quiet || BindingList.SelectedIndex < 0) return;
        var index = BindingList.SelectedIndex;
        var binding = _draft.Bindings[index];
        FillForm(binding);
        if (Unavailable(binding) is { } problem)
            SetStatus($"Binding {index + 1}: {problem} Fix it in the form and press Update, or remove it.");
    }

    private void BindingList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            Remove_Click(sender, e);
            e.Handled = true;
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (ReadForm() is not { } binding) return;
        if (_draft.ProblemWith(binding) is { } problem)
        {
            SetStatus(problem);
            return;
        }
        var index = _draft.Add(binding);
        ShowBindings(index);
        SetStatus($"Added binding {index + 1}: {_options.Describe(binding)}.{ClickWarning(binding)}{ChordNote(binding)}");
    }

    private void Update_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBinding() is not int index || ReadForm() is not { } binding) return;
        if (_draft.ProblemWith(binding, replacing: index) is { } problem)
        {
            SetStatus(problem);
            return;
        }
        _draft.Update(index, binding);
        ShowBindings(index);
        SetStatus($"Changed binding {index + 1} to {_options.Describe(binding)}.{ClickWarning(binding)}{ChordNote(binding)}");
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBinding() is not int index) return;
        var text = _options.Describe(_draft.Bindings[index]);
        _draft.Remove(index);
        ShowBindings(Math.Min(index, _draft.Bindings.Count - 1));
        SetStatus($"Removed binding {index + 1}: {text}. {Count(_draft.Bindings.Count)} left.");
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => Move(up: true);

    private void MoveDown_Click(object sender, RoutedEventArgs e) => Move(up: false);

    private void Move(bool up)
    {
        if (SelectedBinding() is not int index) return;
        var moved = up ? _draft.MoveUp(index) : _draft.MoveDown(index);
        ShowBindings(moved);
        var count = _draft.Bindings.Count;
        SetStatus(moved == index
            ? $"Binding {index + 1} is already {(up ? "first" : "last")}."
            : $"Moved to place {moved + 1} of {count}: {_options.Describe(_draft.Bindings[moved])}.");
    }

    private string ChordNote(Binding binding) => LayoutNotes.Chord(_draft.Bindings, binding.Trigger) is { } note ? " " + note : "";

    // The dial is pressed by pointing at it, so a mouse click it sends lands on the dial, not on the game.
    private static string ClickWarning(Binding binding) =>
        binding.Trigger.StartsWith("dial.", StringComparison.OrdinalIgnoreCase)
        && binding.Output.Equals("mouse", StringComparison.OrdinalIgnoreCase)
        && !binding.Control.Equals("Cursor", StringComparison.OrdinalIgnoreCase)
            ? " Note: the pointer is on the dial when a slice presses, so this click lands on the dial, not the game. " +
              "Use a gamepad trigger for mouse buttons, or a keyboard key the game also accepts."
            : "";

    private int? SelectedBinding()
    {
        if (BindingList.SelectedIndex >= 0) return BindingList.SelectedIndex;
        SetStatus(_draft.Bindings.Count == 0 ? "There are no bindings yet. Use the form and Add." : "Pick a binding in the list first.");
        return null;
    }

    private static string Count(int n) => n == 1 ? "1 binding" : $"{n} bindings";

    // ---- The binding form ---------------------------------------------------------------------------------------------

    /// <summary>Fill the form with a binding, or with the first choices (null).</summary>
    private void FillForm(Binding? binding)
    {
        _quiet = true;
        try
        {
            TriggerPicker.SelectedItem = binding is null ? _options.Triggers.FirstOrDefault() : _options.FindTrigger(binding.Trigger);
            OutputPicker.SelectedItem = binding is null ? _options.Outputs.FirstOrDefault() : _options.FindOutput(binding.Output);
            BehaviorPicker.SelectedItem = binding?.Behavior ?? Behavior.Hold;
            ScaleBox.Text = LayoutDraft.FormatScale(binding?.Scale ?? 1);
        }
        finally
        {
            _quiet = false;
        }
        RefreshControls(binding?.Control);
    }

    private void TriggerPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_quiet) RefreshControls(ControlPicker.SelectedItem as string);
    }

    private void OutputPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_quiet) RefreshControls(ControlPicker.SelectedItem as string);
    }

    /// <summary>
    /// Offer the controls the chosen output has for the chosen trigger (sticks for a stick, the rest for a press),
    /// keeping the current one if it's still there. Behavior only matters for presses, scale only for sticks.
    /// </summary>
    private void RefreshControls(string? keep)
    {
        var trigger = TriggerPicker.SelectedItem as TriggerOption;
        var output = OutputPicker.SelectedItem as IOutputModule;
        var controls = _options.ControlsFor(output?.Id, trigger?.Id);

        _quiet = true;
        try
        {
            ControlPicker.ItemsSource = controls;
            ControlPicker.SelectedItem = controls.FirstOrDefault(c => string.Equals(c, keep, StringComparison.OrdinalIgnoreCase))
                ?? controls.FirstOrDefault();
        }
        finally
        {
            _quiet = false;
        }

        var isMove = trigger?.IsMove ?? false;
        BehaviorPicker.IsEnabled = !isMove;
        ScaleBox.IsEnabled = isMove;

        if (trigger is not null && output is not null && controls.Count == 0)
            SetStatus($"{output.DisplayName} has nothing a {(isMove ? "stick" : "press")} can drive. Pick another output.");
    }

    /// <summary>The binding the form describes, or null after showing what's missing.</summary>
    private Binding? ReadForm()
    {
        var binding = _options.TryMakeBinding(
            (TriggerPicker.SelectedItem as TriggerOption)?.Id,
            (OutputPicker.SelectedItem as IOutputModule)?.Id,
            ControlPicker.SelectedItem as string,
            BehaviorPicker.SelectedItem is Behavior behavior ? behavior : Behavior.Hold,
            ScaleBox.Text,
            out var problem);
        if (binding is null) SetStatus(problem ?? "Fill in the form first.");
        return binding;
    }

    // Enter anywhere in the form adds it. An open dropdown handles its own Enter first, so that only picks the item.
    private void Form_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            Add_Click(sender, e);
            e.Handled = true;
        }
    }

    /// <summary>Why a binding from a file can't be shown in the form (a name no module knows), or null.</summary>
    private string? Unavailable(Binding binding)
    {
        if (_options.FindTrigger(binding.Trigger) is null) return $"no input has the trigger {binding.Trigger}.";
        if (_options.FindOutput(binding.Output) is null) return $"there's no output called {binding.Output}.";
        if (!_options.ControlsFor(binding.Output, binding.Trigger).Contains(binding.Control, StringComparer.OrdinalIgnoreCase))
            return $"{binding.Output} {binding.Control} can't be driven by {binding.Trigger}.";
        return null;
    }

    // ---- Try it -------------------------------------------------------------------------------------------------------

    private void Try_Click(object sender, RoutedEventArgs e)
    {
        if (ReadForm() is not { } binding || _options.FindOutput(binding.Output) is not { } output) return;
        if (!EnsureStarted(output)) return;
        _tester.Try(output, binding.Control, output is KeyboardOutput or MouseOutput ? SwitchTime : TimeSpan.Zero);
    }

    // Outputs start on their first Try, not when the window opens: no virtual pad appears unless it's tried.
    private bool EnsureStarted(IOutputModule output)
    {
        if (_started.Contains(output)) return true;
        if (!_unavailable.ContainsKey(output))
        {
            try
            {
                output.Start();
                _started.Add(output);
                return true;
            }
            catch (Exception ex)
            {
                _unavailable[output] = ex.Message; // e.g. ViGEmBus isn't installed
            }
        }
        SetStatus($"{output.DisplayName} is unavailable: {_unavailable[output]}");
        return false;
    }

    private void StopOutputs()
    {
        _tester.Stop(); // releases whatever is held, before the outputs go away
        foreach (var output in _started)
        {
            try { output.Stop(); }
            catch (Exception) { /* closing anyway */ }
        }
        _started.Clear();
    }

    private void SetStatus(string message) => WindowHelpers.Announce(Status, message);

    /// <summary>A row in the bindings list. Text (also ToString) is what the list shows and Narrator reads.</summary>
    private sealed class BindingRow(string text)
    {
        public string Text { get; } = text;

        public override string ToString() => Text;
    }
}
