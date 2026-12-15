using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "overjoyed-test-" + Guid.NewGuid());
    private string FilePath => Path.Combine(_folder, "Overjoyed", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private AppSettings LoadFrom(string json, out string? problem)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);
        return new SettingsStore(FilePath).Load(out problem);
    }

    private static void AssertDefaults(AppSettings settings)
    {
        Assert.Null(settings.DialLeft);
        Assert.Null(settings.DialTop);
        Assert.Equal(260, settings.DialSize);
        Assert.Equal(0, settings.DwellMilliseconds);
        Assert.Null(settings.Theme);
        Assert.Equal(16, settings.TextSize);
        Assert.True(settings.AutoSwitch);
    }

    [Fact]
    public void New_settings_have_the_defaults() => AssertDefaults(new AppSettings());

    [Fact]
    public void A_missing_file_gives_the_defaults_and_no_problem()
    {
        var settings = new SettingsStore(FilePath).Load(out var problem);

        AssertDefaults(settings);
        Assert.Null(problem);
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("")]
    [InlineData("[1, 2, 3]")]
    [InlineData("""{ "dialSize": "big" }""")]
    [InlineData("""{ "autoSwitch": 7 }""")]
    public void A_broken_file_gives_the_defaults_and_says_so(string json)
    {
        var settings = LoadFrom(json, out var problem);

        AssertDefaults(settings);
        Assert.NotNull(problem);
        Assert.Contains("defaults", problem);
    }

    [Fact]
    public void A_null_file_gives_the_defaults() => AssertDefaults(LoadFrom("null", out _));

    [Fact]
    public void Settings_survive_a_save_and_load()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings
        {
            DialLeft = 100.5, DialTop = -1200, DialSize = 300, DwellMilliseconds = 800,
            Theme = "Light", TextSize = 24, AutoSwitch = false,
        });

        var copy = store.Load(out var problem);

        Assert.Null(problem);
        Assert.Equal((100.5, -1200.0, 300.0, 800, "Light", 24.0, false),
            (copy.DialLeft, copy.DialTop, copy.DialSize, copy.DwellMilliseconds, copy.Theme, copy.TextSize, copy.AutoSwitch));
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Saving_twice_overwrites()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings { DialSize = 300 });
        store.Save(new AppSettings { DialSize = 400 });

        Assert.Equal(400, store.Load().DialSize);
    }

    [Fact]
    public void Unknown_properties_are_ignored()
    {
        var settings = LoadFrom("""
            // written by a newer version
            { "dialSize": 300, "somethingNew": { "a": [1, 2] }, "laserColour": "red", }
            """, out var problem);

        Assert.Null(problem);
        Assert.Equal(300, settings.DialSize);
    }

    [Fact]
    public void Property_names_ignore_letter_case() =>
        Assert.Equal(300, LoadFrom("""{ "DIALSIZE": 300 }""", out _).DialSize);

    [Theory]
    [InlineData(50, 160)]
    [InlineData(1000, 480)]
    [InlineData(333, 333)]
    public void Dial_size_is_clamped(double saved, double expected) =>
        Assert.Equal(expected, SettingsStore.Parse($$"""{ "dialSize": {{saved}} }""").DialSize);

    [Theory]
    [InlineData(2, 14)]
    [InlineData(99, 36)]
    public void Text_size_is_clamped(double saved, double expected) =>
        Assert.Equal(expected, SettingsStore.Parse($$"""{ "textSize": {{saved}} }""").TextSize);

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(99999, 3000)]
    [InlineData(650, 650)]
    public void Dwell_is_clamped(int saved, int expected) =>
        Assert.Equal(expected, SettingsStore.Parse($$"""{ "dwellMilliseconds": {{saved}} }""").DwellMilliseconds);

    [Fact]
    public void Not_a_number_becomes_the_default()
    {
        var settings = SettingsStore.Parse("""{ "dialSize": "NaN", "textSize": "NaN", "dialLeft": "Infinity", "dialTop": 5 }""");

        Assert.Equal(260, settings.DialSize);
        Assert.Equal(16, settings.TextSize);
        Assert.Null(settings.DialLeft);
        Assert.Null(settings.DialTop);
    }

    [Fact]
    public void Half_a_position_means_the_default_corner()
    {
        var settings = SettingsStore.Parse("""{ "dialLeft": 100 }""");

        Assert.Null(settings.DialLeft);
        Assert.Null(settings.DialTop);
    }

    [Theory]
    [InlineData("highcontrast", "HighContrast")]
    [InlineData("Dark", "Dark")]
    [InlineData("Purple", null)]
    public void Theme_names_are_checked(string saved, string? expected) =>
        Assert.Equal(expected, SettingsStore.Parse($$"""{ "theme": "{{saved}}" }""").KnownTheme);

    [Fact]
    public void A_theme_this_version_doesnt_know_is_kept_but_not_used()
    {
        var settings = SettingsStore.Parse("""{ "theme": "Purple" }""");

        Assert.Equal("Purple", settings.Theme);
        Assert.Null(settings.KnownTheme);
        Assert.Equal("Purple", SettingsStore.Parse(SettingsStore.ToJson(settings)).Theme);
    }

    [Fact]
    public void Settings_from_a_newer_version_survive_a_save()
    {
        var folder = Path.Combine(Path.GetTempPath(), "overjoyed-settings-" + Guid.NewGuid());
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(store.Path, """{ "dialSize": 300, "laserColour": "red", "aim": { "assist": [1, 2] } }""");

            var settings = store.Load();
            settings.DialSize = 320;
            store.Save(settings);

            var saved = File.ReadAllText(store.Path);
            Assert.Contains("\"laserColour\": \"red\"", saved);
            Assert.Contains("\"assist\"", saved);
            Assert.Equal(320, store.Load().DialSize);
            Assert.Single(Directory.GetFiles(folder)); // no temporary files left behind
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_broken_file_is_copied_before_the_defaults_replace_it()
    {
        var folder = Path.Combine(Path.GetTempPath(), "overjoyed-settings-" + Guid.NewGuid());
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            Directory.CreateDirectory(folder);
            const string broken = """{ "dialSize": 300, oops }""";
            File.WriteAllText(store.Path, broken);

            store.Load(out var problem);
            store.Save(new AppSettings());

            Assert.NotNull(problem);
            Assert.Contains(store.BackupPath, problem);
            Assert.Equal(broken, File.ReadAllText(store.BackupPath));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 0)]
    [InlineData(200, 300)]
    [InlineData(650, 500)]
    [InlineData(1000, 800)]
    [InlineData(3000, 1200)]
    public void NearestDwellChoice_picks_the_closest_entry(int milliseconds, int expected) =>
        Assert.Equal(expected, AppSettings.NearestDwellChoice(milliseconds));

    [Fact]
    public void The_default_path_is_in_the_app_data_folder()
    {
        var path = SettingsStore.DefaultPath;

        Assert.Equal("settings.json", Path.GetFileName(path));
        Assert.Equal("Overjoyed", Path.GetFileName(Path.GetDirectoryName(path)));
    }

    [Fact]
    public void A_file_another_program_has_open_isnt_replaced_by_the_defaults()
    {
        var folder = Path.Combine(Path.GetTempPath(), "overjoyed-settings-" + Guid.NewGuid());
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            store.Save(new AppSettings { DialSize = 400 });

            AppSettings loaded;
            string? problem;
            using (new FileStream(store.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                loaded = store.Load(out problem);

            Assert.Equal(AppSettings.DefaultDialSize, loaded.DialSize);
            Assert.Contains("won't be saved", problem);
            Assert.True(store.KeptReadOnly);
            Assert.Throws<IOException>(() => store.Save(loaded));
            Assert.Equal(400, new SettingsStore(store.Path).Load().DialSize); // the good file is still there
            Assert.False(File.Exists(store.BackupPath));                       // and nothing called it broken
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void An_unknown_setting_that_cant_be_written_back_is_dropped_so_saving_still_works()
    {
        var settings = SettingsStore.Parse("{ \"dialSize\": 300, \"futureThing\": \"\\ud800\", \"keepMe\": 1 }");

        var json = SettingsStore.ToJson(settings); // threw before: half an emoji can't be written

        Assert.Equal(300, settings.DialSize);
        Assert.DoesNotContain("futureThing", json);
        Assert.Contains("keepMe", json);
    }

    [Fact]
    public void A_settings_file_too_big_to_be_real_is_treated_as_broken_not_read()
    {
        var folder = Path.Combine(Path.GetTempPath(), "overjoyed-settings-" + Guid.NewGuid());
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "settings.json"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(store.Path, new string(' ', (int)LayoutStore.MaxFileBytes + 1) + "{}");

            var settings = store.Load(out var problem);

            Assert.Equal(AppSettings.DefaultDialSize, settings.DialSize);
            Assert.NotNull(problem);
            Assert.False(store.KeptReadOnly); // broken, not busy: replacing it is fine (a backup was kept)
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
