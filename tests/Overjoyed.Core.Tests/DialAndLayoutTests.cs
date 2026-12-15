using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public class DialTests
{
    [Theory]
    [InlineData(0, -100, 0)]   // up
    [InlineData(100, 0, 1)]    // right
    [InlineData(0, 100, 2)]    // down
    [InlineData(-100, 0, 3)]   // left
    [InlineData(-10, -100, 0)] // a little left of up is still up
    public void SliceAt_finds_the_right_slice(double dx, double dy, int expected) =>
        Assert.Equal(expected, DialMath.SliceAt(dx, dy, deadZoneRadius: 40, sliceCount: 4));

    [Fact]
    public void SliceAt_is_null_in_the_dead_zone() =>
        Assert.Null(DialMath.SliceAt(10, 10, deadZoneRadius: 40, sliceCount: 4));

    [Fact]
    public void Moving_between_slices_releases_the_old_one_first()
    {
        var dial = new DialInput();
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;

        dial.PointerMoved(0, -100); // north
        dial.PointerMoved(100, 0);  // east
        dial.PointerMoved(0, 0);    // centre
        dial.PointerMoved(0, 100);  // south
        dial.PointerLeft();

        Assert.Equal(new[]
        {
            new Signal("dial.north", SignalKind.Press),
            new Signal("dial.north", SignalKind.Release),
            new Signal("dial.east", SignalKind.Press),
            new Signal("dial.east", SignalKind.Release),
            new Signal("dial.south", SignalKind.Press),
            new Signal("dial.south", SignalKind.Release),
        }, signals);
    }

    [Fact]
    public void Staying_in_one_slice_sends_nothing_new()
    {
        var dial = new DialInput();
        var signals = new List<Signal>();
        dial.SignalRaised += signals.Add;

        dial.PointerMoved(0, -100);
        dial.PointerMoved(5, -90);

        Assert.Single(signals);
    }
}

public class LayoutTests
{
    [Fact]
    public void Layout_survives_a_save_and_load()
    {
        var layout = new Layout
        {
            Name = "Test",
            Games = { "notepad" },
            Bindings = { new Binding { Trigger = "dial.north", Output = "xbox", Control = "A", Behavior = Behavior.Toggle, Scale = 2 } },
        };

        var copy = LayoutStore.Parse(LayoutStore.ToJson(layout));

        Assert.Equal("Test", copy.Name);
        Assert.Equal(new[] { "notepad" }, copy.Games);
        var binding = Assert.Single(copy.Bindings);
        Assert.Equal(("dial.north", "xbox", "A", Behavior.Toggle, 2f),
            (binding.Trigger, binding.Output, binding.Control, binding.Behavior, binding.Scale));
    }

    [Theory]
    [InlineData("contorl")]
    [InlineData("behaviour")]
    [InlineData("scael")]
    public void A_misspelled_binding_property_is_an_error(string property)
    {
        var json = $$"""{ "name": "Typo", "bindings": [ { "trigger": "t", "output": "o", "{{property}}": "x" } ] }""";

        var ex = Assert.ThrowsAny<System.Text.Json.JsonException>(() => LayoutStore.Parse(json));
        Assert.Contains(property, ex.Message);
    }

    [Fact]
    public void A_misspelled_layout_property_is_an_error() =>
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => LayoutStore.Parse("""{ "name": "Typo", "game": [ "notepad" ] }"""));

    [Fact]
    public void Property_names_ignore_letter_case() =>
        Assert.Equal("Case", LayoutStore.Parse("""{ "Name": "Case", "BINDINGS": [] }""").Name);

    [Fact]
    public void A_broken_file_is_named_in_the_error()
    {
        var folder = Path.Combine(Path.GetTempPath(), "overjoyed-test-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "broken.json");
            File.WriteAllText(path, """{ "name": "Broken", "bindngs": [] }""");

            var ex = Assert.Throws<InvalidDataException>(() => LayoutStore.Load(path));

            Assert.StartsWith("broken.json: ", ex.Message);
            Assert.Contains("bindngs", ex.Message);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Layout_files_may_contain_comments()
    {
        var layout = LayoutStore.Parse("""
            // a comment
            { "name": "Commented", "bindings": [ { "trigger": "t", "output": "o", "control": "c", "behavior": "Tap" } ] }
            """);

        Assert.Equal(Behavior.Tap, Assert.Single(layout.Bindings).Behavior);
    }

    [Fact]
    public void FindForGame_ignores_letter_case()
    {
        var layouts = new[] { new Layout { Name = "SK", Games = { "ShotgunKing" } } };

        Assert.Equal("SK", LayoutStore.FindForGame(layouts, "shotgunking")?.Name);
        Assert.Null(LayoutStore.FindForGame(layouts, "notepad"));
        Assert.Equal("SK", LayoutStore.FindForGame(layouts, " ShotgunKing.exe ")?.Name); // as auto-switch matches
    }

    [Fact]
    public void Store_saves_and_loads_from_a_folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "overjoyed-test-" + Guid.NewGuid());
        try
        {
            var store = new LayoutStore(folder);
            store.Save(new Layout { Name = "My Game: Hard Mode" }, original: null);

            Assert.Equal("My Game: Hard Mode", Assert.Single(store.LoadAll().Layouts).Name);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_sample_layouts_in_the_repo_parse()
    {
        // Walk up from the test's bin folder to the repo's layouts/ folder.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "layouts"))) dir = dir.Parent;
        Assert.NotNull(dir);

        var result = new LayoutStore(Path.Combine(dir!.FullName, "layouts")).LoadAll();

        Assert.Empty(result.Problems);
        Assert.NotEmpty(result.Layouts);
    }

    [Fact]
    public void A_position_that_isnt_a_number_is_in_no_slice()
    {
        Assert.Null(DialMath.SliceAt(double.NaN, 0, 40, 4));
        Assert.Null(DialMath.SliceAt(0, double.NaN, 40, 4));
    }
}
