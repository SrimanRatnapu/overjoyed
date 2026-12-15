using System.Globalization;
using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public class LayoutDraftTests
{
    private static Binding B(string trigger, string control, Behavior behavior = Behavior.Hold, string output = "keyboard", float scale = 1) =>
        new() { Trigger = trigger, Output = output, Control = control, Behavior = behavior, Scale = scale };

    private static Layout Sample() => new()
    {
        Name = "Keyboard test",
        Games = { "notepad" },
        Bindings = { B("dial.north", "W"), B("dial.east", "D"), B("dial.south", "S") },
    };

    private static string[] Controls(LayoutDraft draft) => draft.Bindings.Select(b => b.Control).ToArray();

    [Fact]
    public void Changing_only_a_scale_counts_as_a_change()
    {
        var draft = new LayoutDraft(Sample());

        draft.Update(0, B("dial.north", "W", scale: 2));

        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void Removing_a_binding_counts_as_a_change()
    {
        var draft = new LayoutDraft(Sample());

        draft.Remove(2);

        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void Clone_is_a_deep_copy()
    {
        var original = Sample();
        var copy = original.Clone();

        copy.Games.Add("other");
        copy.Bindings[0].Control = "Up";
        copy.Bindings.Add(B("dial.west", "A"));

        Assert.Equal(new[] { "notepad" }, original.Games);
        Assert.Equal("W", original.Bindings[0].Control);
        Assert.Equal(3, original.Bindings.Count);
    }

    [Fact]
    public void Editing_never_changes_the_original()
    {
        var original = Sample();
        var draft = new LayoutDraft(original);

        draft.Name = "Changed";
        draft.GamesText = "other";
        draft.Add(B("dial.west", "A"));
        draft.Update(0, B("dial.north", "Up"));
        draft.Remove(1);
        draft.MoveDown(0);
        draft.Bindings[0].Control = "Z"; // a copy, too

        Assert.Equal("Keyboard test", original.Name);
        Assert.Equal(new[] { "notepad" }, original.Games);
        Assert.Equal(new[] { "W", "D", "S" }, original.Bindings.Select(b => b.Control));
    }

    [Fact]
    public void ToLayout_is_a_copy_with_the_changes()
    {
        var draft = new LayoutDraft(Sample()) { Name = "  Renamed  ", GamesText = "notepad, ShotgunKing" };
        draft.Add(B("dial.west", "A"));

        var layout = draft.ToLayout();
        layout.Bindings.Clear();

        Assert.Equal("Renamed", draft.ToLayout().Name);
        Assert.Equal(new[] { "notepad", "ShotgunKing" }, draft.ToLayout().Games);
        Assert.Equal(new[] { "W", "D", "S", "A" }, Controls(draft));
    }

    [Theory]
    [InlineData("notepad, ShotgunKing", new[] { "notepad", "ShotgunKing" })]
    [InlineData("  notepad ,,  ShotgunKing  , ", new[] { "notepad", "ShotgunKing" })]
    [InlineData("notepad, Notepad, NOTEPAD", new[] { "notepad" })]
    [InlineData("notepad.exe, ShotgunKing.EXE", new[] { "notepad", "ShotgunKing" })]
    [InlineData("", new string[0])]
    [InlineData(" , ", new string[0])]
    public void ParseGames_trims_and_drops_repeats(string text, string[] expected) =>
        Assert.Equal(expected, LayoutDraft.ParseGames(text));

    [Fact]
    public void Games_text_starts_from_the_layouts_games() =>
        Assert.Equal("notepad, ShotgunKing", new LayoutDraft(new Layout { Games = { "notepad", "ShotgunKing" } }).GamesText);

    [Fact]
    public void Add_update_remove()
    {
        var draft = new LayoutDraft(Sample());

        Assert.Equal(3, draft.Add(B("dial.west", "A")));
        draft.Update(1, B("dial.east", "Right", Behavior.Tap));
        draft.Remove(0);

        Assert.Equal(new[] { "Right", "S", "A" }, Controls(draft));
        Assert.Equal(Behavior.Tap, draft.Bindings[0].Behavior);
    }

    [Fact]
    public void Move_up_and_down_swap_neighbours_and_stop_at_the_ends()
    {
        var draft = new LayoutDraft(Sample());

        Assert.Equal(1, draft.MoveUp(2));
        Assert.Equal(new[] { "W", "S", "D" }, Controls(draft));
        Assert.Equal(0, draft.MoveUp(0));
        Assert.Equal(2, draft.MoveDown(1));
        Assert.Equal(new[] { "W", "D", "S" }, Controls(draft));
        Assert.Equal(2, draft.MoveDown(2));
        Assert.Equal(new[] { "W", "D", "S" }, Controls(draft));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void A_bad_index_throws(int index)
    {
        var draft = new LayoutDraft(Sample());

        Assert.Throws<ArgumentOutOfRangeException>(() => draft.Remove(index));
        Assert.Throws<ArgumentOutOfRangeException>(() => draft.Update(index, B("dial.west", "A")));
        Assert.Throws<ArgumentOutOfRangeException>(() => draft.MoveUp(index));
        Assert.Throws<ArgumentOutOfRangeException>(() => draft.MoveDown(index));
    }

    [Fact]
    public void A_fresh_draft_is_not_dirty() => Assert.False(new LayoutDraft(Sample()).IsDirty);

    [Fact]
    public void Each_kind_of_change_makes_it_dirty()
    {
        Assert.True(new LayoutDraft(Sample()) { Name = "Other" }.IsDirty);
        Assert.True(new LayoutDraft(Sample()) { GamesText = "notepad, other" }.IsDirty);

        var added = new LayoutDraft(Sample());
        added.Add(B("dial.west", "A"));
        Assert.True(added.IsDirty);

        var updated = new LayoutDraft(Sample());
        updated.Update(0, B("dial.north", "W", Behavior.Toggle));
        Assert.True(updated.IsDirty);

        var moved = new LayoutDraft(Sample());
        moved.MoveDown(0);
        Assert.True(moved.IsDirty);
    }

    [Fact]
    public void Changes_that_end_up_the_same_are_not_dirty()
    {
        var draft = new LayoutDraft(Sample()) { Name = " Keyboard test ", GamesText = "notepad , NOTEPAD" };
        draft.MoveDown(0);
        draft.MoveUp(1);
        draft.Update(1, B("dial.east", "D"));

        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void A_new_draft_is_dirty_until_saved()
    {
        var draft = new LayoutDraft(new Layout { Name = "New layout" }, isNew: true);
        Assert.True(draft.IsDirty);

        draft.MarkSaved();
        Assert.False(draft.IsDirty);
        Assert.False(draft.IsNew);
    }

    [Fact]
    public void MarkSaved_makes_the_current_state_the_clean_one()
    {
        var draft = new LayoutDraft(Sample()) { Name = "Other" };
        draft.MarkSaved();
        Assert.False(draft.IsDirty);

        draft.Name = "Keyboard test";
        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void A_good_layout_has_no_problems() =>
        Assert.Empty(new LayoutDraft(Sample()).Check(new[] { "Shotgun King" }));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void The_name_cant_be_empty(string name) =>
        Assert.Equal(new[] { "Give the layout a name." }, new LayoutDraft(Sample()) { Name = name }.Check([]));

    [Fact]
    public void The_name_cant_be_another_layouts_name_in_any_letter_case() =>
        Assert.Equal(new[] { "Another layout is already called Shotgun king." },
            new LayoutDraft(Sample()) { Name = " Shotgun king" }.Check(new[] { "SHOTGUN KING" }));

    [Fact]
    public void Scale_must_be_above_zero()
    {
        var layout = Sample();
        layout.Bindings[1].Scale = 0;
        layout.Bindings[2].Scale = float.NaN;

        Assert.Equal(new[] { "Binding 2: scale must be a number above 0 and up to 1000.", "Binding 3: scale must be a number above 0 and up to 1000." },
            new LayoutDraft(layout).Check([]));
    }

    [Fact]
    public void Duplicate_bindings_are_found_in_any_letter_case_and_behavior()
    {
        var draft = new LayoutDraft(Sample());
        draft.Add(B("DIAL.NORTH", "w", Behavior.Tap));
        draft.Add(B("dial.north", "W", output: "xbox")); // another output: fine

        Assert.Equal(new[] { "Binding 4 does the same as binding 1." }, draft.Check([]));
    }

    [Fact]
    public void All_problems_are_listed_not_just_the_first()
    {
        var draft = new LayoutDraft(Sample()) { Name = "" };
        draft.Add(B("dial.north", "W"));
        draft.Add(B("dial.west", "A", scale: -1));

        Assert.Equal(3, draft.Check([]).Count);
    }

    [Fact]
    public void ProblemWith_catches_a_duplicate_but_not_the_binding_being_replaced()
    {
        var draft = new LayoutDraft(Sample());

        Assert.Equal("Binding 1 already does that.", draft.ProblemWith(B("dial.north", "W", Behavior.Tap)));
        Assert.Null(draft.ProblemWith(B("dial.north", "W", Behavior.Tap), replacing: 0));
        Assert.Equal("Binding 1 already does that.", draft.ProblemWith(B("dial.north", "W"), replacing: 1));
        Assert.Null(draft.ProblemWith(B("dial.west", "A")));
    }

    [Fact]
    public void ProblemWith_catches_empty_fields_and_a_bad_scale()
    {
        var draft = new LayoutDraft(Sample());

        Assert.NotNull(draft.ProblemWith(B("", "A")));
        Assert.NotNull(draft.ProblemWith(B("dial.west", " ")));
        Assert.NotNull(draft.ProblemWith(B("dial.west", "A", scale: 0)));
        Assert.NotNull(draft.ProblemWith(B("dial.west", "A", scale: float.PositiveInfinity)));
    }

    [Theory]
    [InlineData("1", 1f)]
    [InlineData(" 1.5 ", 1.5f)]
    [InlineData("0.25", 0.25f)]
    [InlineData("-2", -2f)] // parses; "above 0" is checked elsewhere
    public void TryParseScale_reads_numbers(string text, float expected)
    {
        Assert.True(LayoutDraft.TryParseScale(text, out var scale));
        Assert.Equal(expected, scale);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fast")]
    [InlineData("Infinity")]
    [InlineData(null)]
    public void TryParseScale_rejects_non_numbers(string? text) => Assert.False(LayoutDraft.TryParseScale(text, out _));

    [Fact]
    public void TryParseScale_accepts_a_decimal_comma_where_thats_the_custom()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.True(LayoutDraft.TryParseScale("1,5", out var comma));
            Assert.Equal(1.5f, comma);
            Assert.Equal("1,5", LayoutDraft.FormatScale(1.5f));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}

public class LayoutEditorOptionsTests
{
    /// <summary>An input with a dial-like press and a gamepad-like stick.</summary>
    private sealed class StickInput : IInputModule, IHasMoveTriggers
    {
        public string Id => "pad";
        public string DisplayName => "Pad";
        public IReadOnlyList<string> Triggers { get; } = new[] { "pad.A", "pad.Stick" };
        public IReadOnlyList<string> MoveTriggers { get; } = new[] { "pad.Stick" };
        public event Action<Signal>? SignalRaised { add { } remove { } }
        public void Start() { }
        public void Stop() { }
    }

    private sealed class TestOutput(string id, string[] controls, string[] moveControls) : IOutputModule, IHasMoveControls
    {
        public string Id => id;
        public string DisplayName => id.ToUpperInvariant();
        public IReadOnlyList<string> Controls => controls;
        public IReadOnlyList<string> MoveControls => moveControls;
        public void Start() { }
        public void Stop() { }
        public void Press(string control) { }
        public void Release(string control) { }
        public void Move(string control, float x, float y) { }
    }

    private static readonly LayoutEditorOptions Options = new(
        new IInputModule[] { new DialInput(), new StickInput() },
        new IOutputModule[]
        {
            new TestOutput("keys", new[] { "W", "A" }, Array.Empty<string>()),
            new TestOutput("pad", new[] { "A", "B", "LeftStick", "LeftStick.Up" }, new[] { "LeftStick" }),
        });

    [Fact]
    public void Triggers_are_every_inputs_triggers_in_order() =>
        Assert.Equal(new[] { "dial.north", "dial.east", "dial.south", "dial.west", "pad.A", "pad.Stick" },
            Options.Triggers.Select(t => t.Id));

    [Fact]
    public void Stick_triggers_are_marked()
    {
        Assert.True(Options.IsMoveTrigger("pad.stick"));
        Assert.False(Options.IsMoveTrigger("pad.A"));
        Assert.False(Options.IsMoveTrigger("dial.north")); // DialInput doesn't implement IHasMoveTriggers: presses only
        Assert.Equal("pad.Stick (stick)", Options.FindTrigger("PAD.STICK")!.ToString());
        Assert.Equal("pad.A", Options.FindTrigger("pad.A")!.ToString());
    }

    [Fact]
    public void A_press_only_gets_controls_that_react_to_presses() =>
        Assert.Equal(new[] { "A", "B", "LeftStick.Up" }, Options.ControlsFor("pad", "dial.north"));

    [Fact]
    public void A_stick_only_gets_controls_that_react_to_moves() =>
        Assert.Equal(new[] { "LeftStick" }, Options.ControlsFor("PAD", "pad.Stick"));

    [Fact]
    public void An_output_with_nothing_for_a_stick_offers_nothing()
    {
        Assert.Empty(Options.ControlsFor("keys", "pad.Stick"));
        Assert.Empty(Options.ControlsFor("nope", "dial.north"));
        Assert.Empty(Options.ControlsFor("keys", null));
    }

    [Fact]
    public void TryMakeBinding_builds_a_press()
    {
        var binding = Options.TryMakeBinding("dial.north", "keys", "w", Behavior.Tap, "not used", out var problem);

        Assert.Null(problem);
        Assert.Equal(("dial.north", "keys", "W", Behavior.Tap, 1f),
            (binding!.Trigger, binding.Output, binding.Control, binding.Behavior, binding.Scale));
    }

    [Fact]
    public void TryMakeBinding_builds_a_stick_with_its_scale()
    {
        var binding = Options.TryMakeBinding("pad.Stick", "pad", "LeftStick", Behavior.Toggle, "2.5", out var problem);

        Assert.Null(problem);
        Assert.Equal(("pad.Stick", "pad", "LeftStick", Behavior.Hold, 2.5f),
            (binding!.Trigger, binding.Output, binding.Control, binding.Behavior, binding.Scale));
    }

    [Theory]
    [InlineData(null, "keys", "W", "1", "Pick a trigger.")]
    [InlineData("dial.nrth", "keys", "W", "1", "Pick a trigger.")]
    [InlineData("dial.north", null, "W", "1", "Pick an output.")]
    [InlineData("dial.north", "keys", null, "1", "Pick a control.")]
    [InlineData("dial.north", "pad", "LeftStick", "1", "Pick a control.")] // a press can't drive a stick
    [InlineData("pad.Stick", "pad", "A", "1", "Pick a control.")]          // a stick can't drive a button
    [InlineData("pad.Stick", "keys", "W", "1", "KEYS has nothing a stick can drive. Pick another output.")]
    [InlineData("pad.Stick", "pad", "LeftStick", "0", "Scale must be a number above 0 and up to 1000, for example 1 or 1.5.")]
    [InlineData("pad.Stick", "pad", "LeftStick", "fast", "Scale must be a number above 0 and up to 1000, for example 1 or 1.5.")]
    public void TryMakeBinding_says_whats_missing(string? trigger, string? output, string? control, string scale, string expected)
    {
        Assert.Null(Options.TryMakeBinding(trigger, output, control, Behavior.Hold, scale, out var problem));
        Assert.Equal(expected, problem);
    }

    [Fact]
    public void Describe_reads_like_a_sentence()
    {
        Assert.Equal("dial.north → keyboard W, Tap",
            Options.Describe(new Binding { Trigger = "dial.north", Output = "keyboard", Control = "W", Behavior = Behavior.Tap }));
        Assert.Equal("pad.Stick → xbox LeftStick, scale 1.5",
            Options.Describe(new Binding { Trigger = "pad.Stick", Output = "xbox", Control = "LeftStick", Scale = 1.5f }));
    }

    [Fact]
    public void Behaviors_are_all_three() =>
        Assert.Equal(new[] { Behavior.Hold, Behavior.Tap, Behavior.Toggle }, LayoutEditorOptions.Behaviors);
}

public class LayoutNamesTests
{
    [Fact]
    public void A_free_name_is_kept() => Assert.Equal("New layout", LayoutNames.MakeUnique("New layout", new[] { "Other" }));

    [Fact]
    public void A_taken_name_gets_a_number() =>
        Assert.Equal("New layout 3", LayoutNames.MakeUnique("New layout", new[] { "new layout", "NEW LAYOUT 2" }));

    // Same helpers as LayoutDraftTests, for the checks below.
    private static Binding B(string trigger, string control, Behavior behavior = Behavior.Hold, string output = "keyboard", float scale = 1) =>
        new() { Trigger = trigger, Output = output, Control = control, Behavior = behavior, Scale = scale };

    private static Layout Sample() => new()
    {
        Name = "Keyboard test",
        Games = { "notepad" },
        Bindings = { B("dial.north", "W"), B("dial.east", "D"), B("dial.south", "S") },
    };

    [Fact]
    public void A_press_bindings_scale_isnt_checked_when_triggers_are_known()
    {
        var layout = Sample();
        layout.Bindings[0].Scale = 0; // a press: the scale box is disabled, so the user couldn't fix it
        layout.Bindings.Add(B("pad.stick", "LeftStick", scale: 0));

        var problems = new LayoutDraft(layout).Check([], trigger => trigger == "pad.stick");

        Assert.Equal(new[] { "Binding 4: scale must be a number above 0 and up to 1000." }, problems);
    }

    [Fact]
    public void Empty_fields_from_a_file_are_reported()
    {
        var layout = Sample();
        layout.Bindings[1].Output = "";

        Assert.Equal(new[] { "Binding 2: pick a trigger, an output and a control." }, new LayoutDraft(layout).Check([]));
    }

    [Theory]
    [InlineData(0.0004f)]
    [InlineData(1.23456f)]
    [InlineData(2.5f)]
    [InlineData(1e-7f)]
    public void Showing_a_scale_never_changes_it(float scale)
    {
        Assert.True(LayoutDraft.TryParseScale(LayoutDraft.FormatScale(scale), out var back));
        Assert.Equal(scale, back);
    }
}

public class LayoutNotesTests
{
    private static Binding Key(string trigger, string key) =>
        new() { Trigger = trigger, Output = "keyboard", Control = key, Behavior = Behavior.Hold };

    [Fact]
    public void Alt_and_F4_on_one_trigger_get_a_strong_note()
    {
        var note = LayoutNotes.Chord(new[] { Key("dial.north", "Alt"), Key("dial.north", "F4"), Key("dial.east", "W") }, "DIAL.NORTH");

        Assert.Equal("Note: DIAL.NORTH presses Alt and F4 together, which Windows may read as a shortcut. Alt and F4 together close the game.", note);
    }

    [Fact]
    public void A_modifier_with_another_key_gets_a_plain_note()
    {
        Assert.EndsWith("may read as a shortcut.", LayoutNotes.Chord(new[] { Key("t", "shift"), Key("t", "W") }, "t"));
        Assert.Contains("switch away", LayoutNotes.Chord(new[] { Key("t", "Alt"), Key("t", "Tab") }, "t"));
        Assert.Contains("Start menu", LayoutNotes.Chord(new[] { Key("t", "Ctrl"), Key("t", "Escape") }, "t"));
    }

    [Fact]
    public void Nothing_to_say_without_a_modifier_and_another_key_on_the_same_trigger()
    {
        Assert.Null(LayoutNotes.Chord(new[] { Key("t", "W"), Key("t", "A") }, "t"));
        Assert.Null(LayoutNotes.Chord(new[] { Key("t", "Shift"), Key("t", "SHIFT") }, "t"));
        Assert.Null(LayoutNotes.Chord(new[] { Key("t", "Shift"), Key("u", "W") }, "t"));
        Assert.Null(LayoutNotes.Chord(new[] { Key("t", "Shift"), new Binding { Trigger = "t", Output = "mouse", Control = "Left" } }, "t"));
    }

    [Fact]
    public void Browsers_and_explorer_in_games_get_a_note()
    {
        Assert.Equal("Note: Chrome.exe isn't a game: auto-switch will use this layout whenever it's in front.",
            LayoutNotes.NotAGame(new[] { "ShotgunKing", "Chrome.exe" }));
        Assert.Equal("Note: explorer, msedge aren't games: auto-switch will use this layout whenever one of them is in front.",
            LayoutNotes.NotAGame(new[] { "explorer", "msedge" }));
        Assert.Null(LayoutNotes.NotAGame(new[] { "ShotgunKing", "notepad" }));
    }
}

