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

    /// <summary>One of Themes, or null = automatic (High contrast if Windows' high contrast is on, else Dark).</summary>
    public string? Theme { get; set; }

    public double TextSize { get; set; } = DefaultTextSize;

    /// <summary>Switch layouts automatically when a game comes to the front (used by auto-switch).</summary>
    public bool AutoSwitch { get; set; } = true;

    [JsonIgnore]
    public TimeSpan DwellTime => TimeSpan.FromMilliseconds(DwellMilliseconds);

    /// <summary>Clamp every value into its allowed range; replace nonsense (NaN, unknown theme) with the default.</summary>
    public AppSettings Normalize()
    {
        DialSize = Clamp(DialSize, MinDialSize, MaxDialSize, DefaultDialSize);
        TextSize = Clamp(TextSize, MinTextSize, MaxTextSize, DefaultTextSize);
        DwellMilliseconds = Math.Clamp(DwellMilliseconds, 0, MaxDwellMilliseconds);

        if (DialLeft is not double left || DialTop is not double top || !double.IsFinite(left) || !double.IsFinite(top))
            DialLeft = DialTop = null; // half a position, or a broken one, means "default corner"

        Theme = Themes.FirstOrDefault(t => string.Equals(t, Theme, StringComparison.OrdinalIgnoreCase));
        return this;
    }

    /// <summary>The entry of DwellChoices closest to the given time (ties go to the shorter one).</summary>
    public static int NearestDwellChoice(int milliseconds) =>
        DwellChoices.MinBy(choice => Math.Abs((long)choice - milliseconds))!;

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    private static double Clamp(double value, double min, double max, double fallback) =>
        double.IsNaN(value) ? fallback : Math.Clamp(value, min, max);
}

/// <summary>
/// Loads and saves AppSettings as a JSON file. Never throws on load: a missing file gives the defaults, and so does
/// a broken one (with a problem message to show). Unknown properties are ignored, so an older version of the app can
/// read a newer file.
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
        // Unknown properties are ignored (the default), unlike in layouts: settings must be forward compatible.
        NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public SettingsStore(string path) => Path = path;

    /// <summary>The file: %AppData%\Overjoyed\settings.json on Windows.</summary>
    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Overjoyed", "settings.json");

    public string Path { get; }

    /// <summary>Load the settings, or the defaults if there's no file or it can't be read.</summary>
    public AppSettings Load() => Load(out _);

    /// <summary>
    /// Load the settings, or the defaults if there's no file or it can't be read.
    /// problem is null if all went well (a missing file is fine), else a sentence for the status line.
    /// </summary>
    public AppSettings Load(out string? problem)
    {
        problem = null;
        try
        {
            if (!File.Exists(Path)) return new AppSettings();
            return Parse(File.ReadAllText(Path));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = $"Could not read the settings ({ex.Message}), so the defaults are used.";
            return new AppSettings();
        }
    }

    /// <summary>Save the settings. Throws IOException (or UnauthorizedAccessException) if the file can't be written.</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        // Write a temporary file and swap it in, so a crash halfway never leaves a broken settings file.
        var temp = Path + ".tmp";
        File.WriteAllText(temp, ToJson(settings));
        File.Move(temp, Path, overwrite: true);
    }

    public static string ToJson(AppSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    /// <summary>Parse and normalize. Throws JsonException if it isn't a settings object.</summary>
    public static AppSettings Parse(string json) =>
        (JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings()).Normalize();
}
