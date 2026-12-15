using System.Text.Json;
using System.Text.Json.Serialization;

namespace Overjoyed.Core;

/// <summary>
/// The user's settings: where the dial is, how big, dwell, theme, text size. Saved as JSON by SettingsStore.
/// Sizes and positions are in WPF device-independent pixels (1/96 inch).
/// Values read from a file may be anything: call Normalize (SettingsStore.Load does) before using them.
/// </summary>
public sealed class AppSettings
{
    public const double DefaultDialSize = 260, MinDialSize = 160, MaxDialSize = 480;
    public const double DefaultTextSize = 16, MinTextSize = 14, MaxTextSize = 36;
    public const int MaxDwellMilliseconds = 3000;

    /// <summary>The theme names the app knows (files in the app's Themes folder).</summary>
    public static IReadOnlyList<string> Themes { get; } = new[] { "Dark", "Light", "HighContrast" };

    /// <summary>The dwell times offered in the main window, in milliseconds. 0 = off.</summary>
    public static IReadOnlyList<int> DwellChoices { get; } = new[] { 0, 300, 500, 800, 1200 };

    /// <summary>Left edge of the dial. Null (with DialTop) = the default corner.</summary>
    public double? DialLeft { get; set; }

    /// <summary>Top edge of the dial. Null (with DialLeft) = the default corner.</summary>
    public double? DialTop { get; set; }

    /// <summary>Width and height of the dial.</summary>
    public double DialSize { get; set; } = DefaultDialSize;

    /// <summary>How long the pointer must stay in a slice before it presses. 0 = off (press at once).</summary>
    public int DwellMilliseconds { get; set; }

    /// <summary>
    /// The theme the user picked, or null = automatic (High contrast if Windows' high contrast is on, else Dark).
    /// A name this version doesn't know (from a newer version) is kept, so saving doesn't lose it: use KnownTheme.
    /// </summary>
    public string? Theme { get; set; }

    /// <summary>Theme, spelled as in Themes, if this version knows it; else null (= automatic).</summary>
    [JsonIgnore]
    public string? KnownTheme => Themes.FirstOrDefault(t => string.Equals(t, Theme, StringComparison.OrdinalIgnoreCase));

    /// <summary>Settings this version doesn't know (written by a newer one). Kept and saved again as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    public double TextSize { get; set; } = DefaultTextSize;

    /// <summary>Switch layouts automatically when a game comes to the front (used by auto-switch).</summary>
    public bool AutoSwitch { get; set; } = true;

    [JsonIgnore]
    public TimeSpan DwellTime => TimeSpan.FromMilliseconds(DwellMilliseconds);

    /// <summary>Clamp every value into its allowed range; replace nonsense (NaN, half a position) with the default.</summary>
    public AppSettings Normalize()
    {
        DialSize = Clamp(DialSize, MinDialSize, MaxDialSize, DefaultDialSize);
        TextSize = Clamp(TextSize, MinTextSize, MaxTextSize, DefaultTextSize);
        DwellMilliseconds = Math.Clamp(DwellMilliseconds, 0, MaxDwellMilliseconds);

        if (DialLeft is not double left || DialTop is not double top || !double.IsFinite(left) || !double.IsFinite(top))
            DialLeft = DialTop = null; // half a position, or a broken one, means "default corner"

        Theme = KnownTheme ?? (string.IsNullOrWhiteSpace(Theme) ? null : Theme.Trim());
        return this;
    }

    /// <summary>The entry of DwellChoices closest to the given time (ties go to the shorter one).</summary>
    public static int NearestDwellChoice(int milliseconds) =>
        DwellChoices.MinBy(choice => Math.Abs((long)choice - milliseconds))!;

    private static double Clamp(double value, double min, double max, double fallback) =>
        double.IsNaN(value) ? fallback : Math.Clamp(value, min, max);
}

/// <summary>
/// Loads and saves AppSettings as a JSON file. Never throws on load: a missing file gives the defaults, and so does
/// a broken one (with a problem message to show, and a copy of the broken file kept). Unknown properties are kept
/// and saved again, so an older version of the app can read and save a newer file without losing anything.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // Unknown properties are allowed (kept in AppSettings.Unknown), unlike in layouts: settings must be forward
        // compatible.
        NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public SettingsStore(string path) => Path = path;

    /// <summary>The file: %AppData%\Overjoyed\settings.json on Windows.</summary>
    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Overjoyed", "settings.json");

    public string Path { get; }

    /// <summary>Where a settings file that couldn't be read is copied to before it's replaced.</summary>
    public string BackupPath => Path + ".bad";

    /// <summary>Load the settings, or the defaults if there's no file or it can't be read.</summary>
    public AppSettings Load() => Load(out _);

    /// <summary>
    /// Load the settings, or the defaults if there's no file or it can't be read.
    /// problem is null if all went well (a missing file is fine), else a sentence for the status line.
    /// </summary>
    public AppSettings Load(out string? problem)
    {
        problem = null;
        KeptReadOnly = false;
        string text;
        try
        {
            if (!File.Exists(Path)) return new AppSettings();
            // A real settings file is a few hundred bytes: a huge one is treated as broken (below), not read into memory.
            text = new FileInfo(Path).Length > LayoutStore.MaxFileBytes ? "" : ReadWithRetries();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The file is there but can't be read right now (another program has it open, e.g. antivirus or the
            // other copy of Overjoyed saving). It's probably fine: don't save over it this session.
            KeptReadOnly = true;
            problem = $"Could not open the settings ({ex.Message}), so the defaults are used and changes won't be saved " +
                      "until Overjoyed is restarted.";
            return new AppSettings();
        }

        try
        {
            if (text.Length == 0) throw new JsonException("the file is empty, or far too big to be settings");
            return Parse(text);
        }
        catch (JsonException ex)
        {
            problem = $"Could not read the settings ({ex.Message}), so the defaults are used.";
            // The next save would replace the file with the defaults: keep a copy, e.g. to fix a typo by hand.
            try
            {
                File.Copy(Path, BackupPath, overwrite: true);
                problem += $" A copy of the old file is in {BackupPath}.";
            }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException) { }
            return new AppSettings();
        }
    }

    /// <summary>
    /// True after Load found a settings file it couldn't open (not a broken one: that's backed up and replaced).
    /// Save then refuses, so a good file isn't replaced by the defaults.
    /// </summary>
    public bool KeptReadOnly { get; private set; }

    // A file another program has open for a moment (antivirus, backup, a save in progress) is usually free again
    // within a fraction of a second.
    private string ReadWithRetries()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(Path);
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Save the settings. Throws IOException (or UnauthorizedAccessException) if the file can't be written.</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (KeptReadOnly)
            throw new IOException("the settings file couldn't be opened at startup, so it isn't replaced: restart Overjoyed to save again");
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        // Write a temporary file (its own name, in case two copies of the app save at once), flush it to disk, then
        // swap it in: a crash or power cut halfway never leaves a broken settings file.
        var temp = $"{Path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(ToJson(settings));
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, Path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp); // only if something failed before the move
        }
    }

    public static string ToJson(AppSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    /// <summary>Parse and normalize. Throws JsonException if it isn't a settings object.</summary>
    public static AppSettings Parse(string json)
    {
        var settings = (JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings()).Normalize();

        // Unknown settings are kept to be saved again, but one that can't be written back (e.g. half an emoji, from
        // a hand edit) would make every save fail: drop just that one.
        if (settings.Unknown is { } unknown)
        {
            foreach (var key in unknown.Keys.ToList())
            {
                try { JsonSerializer.Serialize(new Dictionary<string, JsonElement> { [key] = unknown[key] }); }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException) { unknown.Remove(key); }
            }
        }
        return settings;
    }
}
