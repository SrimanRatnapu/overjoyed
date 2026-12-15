using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

/// <summary>The user's layouts folder plus the bundled samples (task A6), with temporary folders.</summary>
public sealed class LayoutStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "overjoyed-test-" + Guid.NewGuid());
    private readonly string _user;
    private readonly string _samples;
    private readonly LayoutStore _store;

    public LayoutStoreTests()
    {
        _user = Path.Combine(_root, "user", "layouts");
        _samples = Path.Combine(_root, "app", "layouts");
        Directory.CreateDirectory(_samples);
        _store = new LayoutStore(_user, _samples);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void WriteSample(string fileName, string name) =>
        File.WriteAllText(Path.Combine(_samples, fileName), LayoutStore.ToJson(new Layout { Name = name }));

    private void WriteUser(string fileName, string json)
    {
        Directory.CreateDirectory(_user);
        File.WriteAllText(Path.Combine(_user, fileName), json);
    }

    private string[] UserFiles() =>
        Directory.Exists(_user) ? Directory.GetFiles(_user).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal).ToArray() : [];

    [Fact]
    public void Default_user_folder_is_in_app_data()
    {
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Overjoyed", "layouts");
        Assert.Equal(expected, LayoutStore.DefaultUserFolder);
    }

    [Fact]
    public void Loads_samples_and_user_layouts_sorted_by_name()
    {
        WriteSample("zebra.json", "Zebra");
        WriteUser("mine.json", LayoutStore.ToJson(new Layout { Name = "Apple" }));

        var result = _store.LoadAll();

        Assert.Empty(result.Problems);
        Assert.Equal(new[] { "Apple", "Zebra" }, result.Layouts.Select(l => l.Name));
        Assert.True(result.Entries[0].IsUserFile);
        Assert.False(result.Entries[1].IsUserFile);
        Assert.True(result.Entries[1].HasSample);
    }

    [Fact]
    public void Missing_folders_load_nothing_and_no_problems()
    {
        var result = new LayoutStore(Path.Combine(_root, "nope"), Path.Combine(_root, "nope2")).LoadAll();

        Assert.Empty(result.Entries);
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void A_user_file_overrides_the_sample_with_the_same_file_name()
    {
        WriteSample("keyboard-test.json", "Keyboard test");
        WriteUser("Keyboard-Test.json", LayoutStore.ToJson(new Layout { Name = "My keyboard test" }));

        var entry = Assert.Single(_store.LoadAll().Entries);

        Assert.Equal("My keyboard test", entry.Layout.Name);
        Assert.True(entry.IsUserFile);
        Assert.True(entry.HasSample);
        Assert.Equal("My keyboard test, changed sample", entry.ToString());
    }

    [Fact]
    public void A_broken_file_is_reported_and_the_others_still_load()
    {
        WriteSample("good.json", "Good");
        WriteUser("broken.json", """{ "name": "Broken", "bindngs": [] }""");
        WriteUser("empty.json", "");

        var result = _store.LoadAll();

        Assert.Equal("Good", Assert.Single(result.Layouts).Name);
        Assert.Equal(new[] { "broken.json", "empty.json" }, result.Problems.Select(p => p.FileName).Order(StringComparer.Ordinal));
        Assert.Contains("bindngs", result.Problems.Single(p => p.FileName == "broken.json").Message);
        Assert.StartsWith("Could not read 2 layout files. ", result.DescribeProblems());
        Assert.Contains("broken.json: ", result.DescribeProblems());
    }

    [Fact]
    public void A_broken_user_file_still_hides_its_sample_and_cant_be_overwritten()
    {
        WriteSample("keyboard-test.json", "Keyboard test");
        WriteUser("keyboard-test.json", "{ not json");

        var result = _store.LoadAll();

        Assert.Empty(result.Entries);
        Assert.Equal("keyboard-test.json", Assert.Single(result.Problems).FileName);

        // A new layout with that name goes to another file: the broken one stays, ready to be fixed by hand.
        var saved = _store.Save(new Layout { Name = "Keyboard test" }, original: null);
        Assert.Equal("keyboard-test-2.json", saved.FileName);
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(_user, "keyboard-test.json")));
    }

    [Fact]
    public void No_problems_describe_as_null() => Assert.Null(_store.LoadAll().DescribeProblems());

    [Fact]
    public void Saving_a_new_layout_writes_only_to_the_user_folder()
    {
        WriteSample("sample.json", "Sample");

        var saved = _store.Save(new Layout { Name = "My Game" }, original: null);

        Assert.Equal("my-game.json", saved.FileName);
        Assert.True(saved.IsUserFile);
        Assert.False(saved.HasSample);
        Assert.Equal(new[] { "my-game.json" }, UserFiles());
        Assert.Equal(new[] { "sample.json" }, Directory.GetFiles(_samples).Select(p => Path.GetFileName(p)));
        Assert.Equal("My Game", _store.LoadAll().Find("my game")?.Layout.Name);
    }

    [Fact]
    public void Saving_a_changed_sample_keeps_its_file_name_so_it_overrides_the_sample()
    {
        WriteSample("keyboard-test.json", "Keyboard test (Notepad)");
        var sample = Assert.Single(_store.LoadAll().Entries);

        var changed = sample.Layout.Clone();
        changed.Games.Add("notepad");
        var saved = _store.Save(changed, sample);

        Assert.Equal("keyboard-test.json", saved.FileName);
        Assert.True(saved.HasSample);
        var entry = Assert.Single(_store.LoadAll().Entries);
        Assert.True(entry.IsUserFile);
        Assert.Equal(new[] { "notepad" }, entry.Layout.Games);
        // The sample itself is untouched.
        Assert.Empty(LayoutStore.Load(Path.Combine(_samples, "keyboard-test.json")).Games);
    }

    [Fact]
    public void Renaming_removes_the_old_user_file()
    {
        var first = _store.Save(new Layout { Name = "Old name" }, original: null);

        var renamed = _store.Save(new Layout { Name = "New name" }, first);

        Assert.Equal("new-name.json", renamed.FileName);
        Assert.Equal(new[] { "new-name.json" }, UserFiles());
    }

    [Fact]
    public void Renaming_a_sample_saves_a_copy_and_the_sample_stays()
    {
        WriteSample("keyboard-test.json", "Keyboard test");
        var sample = Assert.Single(_store.LoadAll().Entries);

        _store.Save(new Layout { Name = "Typing" }, sample);

        Assert.Equal(new[] { "Keyboard test", "Typing" }, _store.LoadAll().Layouts.Select(l => l.Name));
        Assert.True(File.Exists(Path.Combine(_samples, "keyboard-test.json")));
    }

    [Fact]
    public void Renaming_a_changed_sample_brings_the_sample_back()
    {
        WriteSample("keyboard-test.json", "Keyboard test");
        var sample = Assert.Single(_store.LoadAll().Entries);
        var copy = _store.Save(sample.Layout.Clone(), sample);

        _store.Save(new Layout { Name = "Typing" }, copy);

        Assert.Equal(new[] { "typing.json" }, UserFiles());
        Assert.Equal(new[] { "Keyboard test", "Typing" }, _store.LoadAll().Layouts.Select(l => l.Name));
    }

    [Fact]
    public void Saving_never_overwrites_another_layouts_file()
    {
        var other = _store.Save(new Layout { Name = "My Game" }, original: null);
        var mine = _store.Save(new Layout { Name = "Mine" }, original: null);

        // "my-game" isn't the same name as "My Game", but it would like the same file: it gets another one.
        var renamed = _store.Save(new Layout { Name = "my-game" }, mine);

        Assert.Equal("my-game-2.json", renamed.FileName);
        Assert.Equal("My Game", LayoutStore.Load(Path.Combine(_user, other.FileName)).Name);
        Assert.Equal(new[] { "my-game-2.json", "my-game.json" }, UserFiles());
    }

    [Fact]
    public void A_new_layout_doesnt_take_a_samples_file_name()
    {
        WriteSample("racing.json", "Racing (sample)");

        var saved = _store.Save(new Layout { Name = "Racing" }, original: null);

        Assert.Equal("racing-2.json", saved.FileName);
        Assert.Equal(new[] { "Racing", "Racing (sample)" }, _store.LoadAll().Layouts.Select(l => l.Name));
    }

    [Fact]
    public void Changing_only_the_letter_case_of_a_samples_name_keeps_one_layout()
    {
        WriteSample("keyboard-test.json", "Keyboard test (Notepad)");
        var sample = Assert.Single(_store.LoadAll().Entries);

        var saved = _store.Save(new Layout { Name = "Keyboard Test (Notepad)" }, sample);

        Assert.Equal("keyboard-test.json", saved.FileName); // its own copy of the sample, not a second layout
        Assert.Equal("Keyboard Test (Notepad)", Assert.Single(_store.LoadAll().Layouts).Name);
    }

    [Fact]
    public void An_old_file_that_cant_be_removed_after_a_rename_is_a_warning_and_the_layout_is_saved()
    {
        var first = _store.Save(new Layout { Name = "Old name" }, original: null);
        // A folder where the old file should be: deleting it as a file fails, like a locked file on Windows.
        var stuck = new StoredLayout(first.Layout, "stuck.json", isUserFile: true, hasSample: false);
        Directory.CreateDirectory(Path.Combine(_user, "stuck.json"));

        var renamed = _store.Save(new Layout { Name = "New name" }, stuck, out var warning);

        Assert.Equal("new-name.json", renamed.FileName);
        Assert.True(File.Exists(Path.Combine(_user, "new-name.json")));
        Assert.Contains("stuck.json", warning);
    }

    [Theory]
    [InlineData("CON", "layout-con.json")]
    [InlineData("nul", "layout-nul.json")]
    [InlineData("Com1", "layout-com1.json")]
    [InlineData("A:B", "a-b.json")]
    [InlineData("What?", "what.json")]
    [InlineData("Dots...", "dots.json")]
    [InlineData("   ", "layout.json")]
    public void File_names_are_safe_on_windows(string name, string expected) =>
        Assert.Equal(expected, LayoutStore.FileNameFor(name));

    [Fact]
    public void A_very_long_name_gets_a_short_file_name_and_still_saves()
    {
        var name = new string('x', 300);

        var saved = _store.Save(new Layout { Name = name }, original: null);

        Assert.Equal(new string('x', 60) + ".json", saved.FileName);
        Assert.Equal(name, _store.LoadAll().Layouts.Single().Name);
    }

    [Fact]
    public void Saving_leaves_no_temporary_files()
    {
        _store.Save(new Layout { Name = "One" }, original: null);
        Assert.Equal(new[] { "one.json" }, Directory.GetFiles(_user).Select(p => Path.GetFileName(p)));
    }

    [Fact]
    public void Saving_over_its_own_file_is_fine()
    {
        var saved = _store.Save(new Layout { Name = "Mine" }, original: null);

        _store.Save(new Layout { Name = "Mine", Games = { "x" } }, saved);

        Assert.Equal(new[] { "x" }, Assert.Single(_store.LoadAll().Layouts).Games);
    }

    [Fact]
    public void A_hand_named_file_keeps_its_name_until_the_layout_is_renamed()
    {
        WriteUser("Custom File.json", LayoutStore.ToJson(new Layout { Name = "Racing" }));
        var entry = Assert.Single(_store.LoadAll().Entries);

        var saved = _store.Save(new Layout { Name = "Racing", Games = { "racer" } }, entry);
        Assert.Equal("Custom File.json", saved.FileName);

        _store.Save(new Layout { Name = "Racing 2" }, saved);
        Assert.Equal(new[] { "racing-2.json" }, UserFiles());
    }

    [Fact]
    public void Deleting_a_user_layout_removes_its_file()
    {
        var saved = _store.Save(new Layout { Name = "Mine" }, original: null);

        _store.Delete(saved);

        Assert.Empty(UserFiles());
        Assert.Empty(_store.LoadAll().Entries);
    }

    [Fact]
    public void Deleting_a_changed_sample_brings_the_sample_back()
    {
        WriteSample("keyboard-test.json", "Keyboard test");
        var sample = Assert.Single(_store.LoadAll().Entries);
        _store.Save(new Layout { Name = "Keyboard test", Games = { "notepad" } }, sample);
        var copy = Assert.Single(_store.LoadAll().Entries);

        _store.Delete(copy);

        var back = Assert.Single(_store.LoadAll().Entries);
        Assert.False(back.IsUserFile);
        Assert.Empty(back.Layout.Games);
    }

    [Fact]
    public void A_sample_cant_be_deleted()
    {
        WriteSample("keyboard-test.json", "Keyboard test");
        var sample = Assert.Single(_store.LoadAll().Entries);

        Assert.False(sample.CanDelete);
        Assert.Throws<InvalidOperationException>(() => _store.Delete(sample));
        Assert.True(File.Exists(Path.Combine(_samples, "keyboard-test.json")));
    }

    [Fact]
    public void The_same_folder_twice_loads_each_layout_once()
    {
        WriteSample("one.json", "One");

        var result = new LayoutStore(_samples, _samples + Path.DirectorySeparatorChar).LoadAll();

        Assert.Single(result.Entries);
    }

    [Fact]
    public void Null_lists_in_a_file_load_as_empty()
    {
        var layout = LayoutStore.Parse("""{ "name": "N", "games": null, "bindings": [ null, { "trigger": "t", "output": "o", "control": null } ] }""");

        Assert.Empty(layout.Games);
        Assert.Equal("", Assert.Single(layout.Bindings).Control);
    }

    [Fact]
    public void FileNameFor_makes_a_safe_lower_case_name()
    {
        Assert.Equal("my-game.json", LayoutStore.FileNameFor("  My Game "));
        Assert.Equal("layout.json", LayoutStore.FileNameFor("   "));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("\"Hold, Tap\"")]
    [InlineData("\"Sometimes\"")]
    public void A_behavior_that_isnt_one_of_the_three_is_an_error(string behavior) =>
        Assert.ThrowsAny<Exception>(() => LayoutStore.Parse(
            $$"""{ "name": "x", "bindings": [ { "trigger": "t", "output": "o", "control": "c", "behavior": {{behavior}} } ] }"""));

    [Fact]
    public void A_scale_too_big_for_a_number_is_an_error()
    {
        var ex = Assert.Throws<InvalidDataException>(() => LayoutStore.Parse(
            """{ "name": "x", "bindings": [ { "trigger": "t", "output": "o", "control": "c", "scale": 1e39 } ] }"""));
        Assert.Contains("Binding 1", ex.Message);
    }

    [Fact]
    public void A_long_name_ending_in_an_emoji_isnt_cut_in_half()
    {
        var name = new string('x', 59) + "\U0001F600";

        var fileName = LayoutStore.FileNameFor(name);

        Assert.Equal(new string('x', 59) + ".json", fileName);
    }

    [Theory]
    [InlineData("COM²", "layout-com².json")]
    [InlineData("lpt¹", "layout-lpt¹.json")]
    [InlineData("COM0", "layout-com0.json")]
    [InlineData("com³.v2", "layout-com³.v2.json")]
    public void Superscript_and_zero_device_names_are_avoided_too(string name, string expected) =>
        Assert.Equal(expected, LayoutStore.FileNameFor(name));

    [Fact]
    public void A_scale_over_the_limit_is_an_error() =>
        Assert.Throws<InvalidDataException>(() => LayoutStore.Parse(
            "{ \"name\": \"x\", \"bindings\": [ { \"trigger\": \"t\", \"output\": \"mouse\", \"control\": \"Cursor\", \"scale\": 1e30 } ] }"));

    [Fact]
    public void A_layout_file_too_big_to_be_real_is_a_problem_and_the_others_still_load()
    {
        WriteUser("good.json", LayoutStore.ToJson(new Layout { Name = "Good" }));
        File.WriteAllText(Path.Combine(_user, "big.json"), new string(' ', (int)LayoutStore.MaxFileBytes + 1) + "{}");

        var result = _store.LoadAll();

        Assert.Equal(new[] { "Good" }, result.Layouts.Select(l => l.Name));
        Assert.Equal("big.json", Assert.Single(result.Problems).FileName);
    }
}
