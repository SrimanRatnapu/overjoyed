using System.Text.Json;
using System.Text.Json.Serialization;

namespace Overjoyed.Core;

/// <summary>How a press on a trigger is passed on to the output.</summary>
public enum Behavior
{
    /// <summary>Output is held down while the trigger is active (default).</summary>
    Hold,
    /// <summary>Output is pressed and released immediately, once per trigger press.</summary>
    Tap,
    /// <summary>First trigger press holds the output down, the next one releases it.</summary>
    Toggle,
}

/// <summary>One rule: "when this trigger fires, do this on that output".</summary>
public sealed class Binding
{
    /// <summary>Full trigger id, e.g. "dial.north".</summary>
    public string Trigger { get; set; } = "";

    /// <summary>Output module id, e.g. "xbox".</summary>
    public string Output { get; set; } = "";

    /// <summary>Control on that output, e.g. "A" or "LeftStick".</summary>
    public string Control { get; set; } = "";

    public Behavior Behavior { get; set; } = Behavior.Hold;

    /// <summary>Multiplier for Move signals (sensitivity). Ignored for presses.</summary>
    public float Scale { get; set; } = 1f;
}

/// <summary>A named set of bindings, usually one per game.</summary>
public sealed class Layout
{
    public string Name { get; set; } = "Untitled";

    /// <summary>Process names (without .exe) that should switch to this layout automatically.</summary>
    public List<string> Games { get; set; } = new();

    public List<Binding> Bindings { get; set; } = new();

    public static Layout Empty => new() { Name = "Empty" };
}

/// <summary>Loads and saves layouts as JSON files in a folder.</summary>
public sealed class LayoutStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        // A misspelled property ("contorl", "behaviour") is an error, not silently ignored.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public LayoutStore(string folder) => Folder = folder;

    public string Folder { get; }

    public IReadOnlyList<Layout> LoadAll()
    {
        if (!Directory.Exists(Folder))
            return Array.Empty<Layout>();

        return Directory.GetFiles(Folder, "*.json")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(Load)
            .ToList();
    }

    /// <summary>Load one layout file. Problems name the file, so the user knows which one to fix.</summary>
    public static Layout Load(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }

    public void Save(Layout layout)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, FileNameFor(layout.Name)), ToJson(layout));
    }

    public static Layout Parse(string json) =>
        JsonSerializer.Deserialize<Layout>(json, JsonOptions) ?? throw new InvalidDataException("Layout file is empty.");

    public static string ToJson(Layout layout) => JsonSerializer.Serialize(layout, JsonOptions);

    /// <summary>The first layout that lists this game's process name, or null.</summary>
    public static Layout? FindForGame(IEnumerable<Layout> layouts, string processName) =>
        layouts.FirstOrDefault(l => l.Games.Contains(processName, StringComparer.OrdinalIgnoreCase));

    private static string FileNameFor(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Trim().ToLowerInvariant()
            .Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray());
        return (safe.Length == 0 ? "layout" : safe) + ".json";
    }
}
