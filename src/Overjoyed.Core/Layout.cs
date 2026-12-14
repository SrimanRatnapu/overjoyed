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

    public Binding Clone() => new() { Trigger = Trigger, Output = Output, Control = Control, Behavior = Behavior, Scale = Scale };
}

/// <summary>A named set of bindings, usually one per game.</summary>
public sealed class Layout
{
    public string Name { get; set; } = "Untitled";

    /// <summary>Process names (without .exe) that should switch to this layout automatically.</summary>
    public List<string> Games { get; set; } = new();

    public List<Binding> Bindings { get; set; } = new();

    public static Layout Empty => new() { Name = "Empty" };

    /// <summary>A deep copy: changing it never changes this layout.</summary>
    public Layout Clone() => new() { Name = Name, Games = Games.ToList(), Bindings = Bindings.Select(b => b.Clone()).ToList() };
}

/// <summary>A layout plus the file it was loaded from.</summary>
public sealed class StoredLayout
{
    public StoredLayout(Layout layout, string fileName, bool isUserFile, bool hasSample)
    {
        Layout = layout;
        FileName = fileName;
        IsUserFile = isUserFile;
        HasSample = hasSample;
    }

    public Layout Layout { get; }

    /// <summary>The file name without a folder, e.g. "keyboard-test.json".</summary>
    public string FileName { get; }

    /// <summary>True if the file is in the user's layouts folder; false for a bundled sample nobody has changed.</summary>
    public bool IsUserFile { get; }

    /// <summary>True if a bundled sample has this file name. A user file then overrides it: deleting the user file brings the sample back.</summary>
    public bool HasSample { get; }

    /// <summary>Only the user's own files can be deleted, never the bundled samples.</summary>
    public bool CanDelete => IsUserFile;

    /// <summary>What a list of layouts shows (and Narrator reads).</summary>
    public override string ToString() =>
        !IsUserFile ? $"{Layout.Name}, sample" : HasSample ? $"{Layout.Name}, changed sample" : Layout.Name;
}

/// <summary>A layout file that couldn't be read. ToString gives "file.json: what's wrong".</summary>
public sealed record LayoutProblem(string FileName, string Message)
{
    public override string ToString() => $"{FileName}: {Message}";
}

/// <summary>What LayoutStore.LoadAll found: the layouts that loaded, and the files that didn't.</summary>
public sealed class LayoutLoadResult
{
    public LayoutLoadResult(IReadOnlyList<StoredLayout> entries, IReadOnlyList<LayoutProblem> problems)
    {
        Entries = entries;
        Problems = problems;
    }

    /// <summary>Sorted by name.</summary>
    public IReadOnlyList<StoredLayout> Entries { get; }

    public IReadOnlyList<LayoutProblem> Problems { get; }

    public IReadOnlyList<Layout> Layouts => Entries.Select(e => e.Layout).ToList();

    /// <summary>The layout with this name (ignoring letter case), or null.</summary>
    public StoredLayout? Find(string? name) =>
        name is null ? null : Entries.FirstOrDefault(e => string.Equals(e.Layout.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The problems as one sentence for a status line, or null if there are none.</summary>
    public string? DescribeProblems() => Problems.Count switch
    {
        0 => null,
        1 => $"Could not read 1 layout file. {Problems[0]}",
        _ => $"Could not read {Problems.Count} layout files. {string.Join(" ", Problems)}",
    };
}

/// <summary>
/// Loads and saves layouts as JSON files. There are two folders:
/// <list type="bullet">
/// <item>the user's own layouts (normally %AppData%\Overjoyed\layouts): every save goes here;</item>
/// <item>the bundled samples next to the app: read only (under Program Files, and replaced on every build).</item>
/// </list>
/// A user file with the same file name as a sample overrides it, so changing a sample saves the user's own copy, and
/// deleting that copy brings the sample back. A broken file doesn't stop the others loading: it's reported instead.
/// </summary>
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

    private static readonly StringComparer FileNames = StringComparer.OrdinalIgnoreCase;

    /// <param name="userFolder">Where the user's layouts are loaded from and saved to. Created on the first save.</param>
    /// <param name="bundledFolder">The samples that come with the app (read only), or null for none.</param>
    public LayoutStore(string userFolder, string? bundledFolder = null)
    {
        UserFolder = userFolder;
        // The same folder twice would list every layout twice.
        BundledFolder = bundledFolder is not null && !SameFolder(userFolder, bundledFolder) ? bundledFolder : null;
    }

    /// <summary>%AppData%\Overjoyed\layouts (on Mac and Linux: ~/.config/Overjoyed/layouts).</summary>
    public static string DefaultUserFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Overjoyed", "layouts");

    public string UserFolder { get; }

    public string? BundledFolder { get; }

    /// <summary>Every layout from both folders, sorted by name, plus the files that couldn't be read. Never throws for a bad file.</summary>
    public LayoutLoadResult LoadAll()
    {
        var problems = new List<LayoutProblem>();
        var userFiles = ListFiles(UserFolder, problems);
        var sampleFiles = BundledFolder is null ? new List<string>() : ListFiles(BundledFolder, problems);
        var sampleNames = sampleFiles.Select(p => Path.GetFileName(p)).ToHashSet(FileNames);
        var entries = new List<StoredLayout>();

        foreach (var path in userFiles)
        {
            var fileName = Path.GetFileName(path);
            // A broken user file still hides the sample it overrides: showing the sample instead would look as if the
            // user's changes were lost, and saving it would overwrite the broken file before they could fix it.
            if (TryLoad(path, problems) is { } layout)
                entries.Add(new StoredLayout(layout, fileName, isUserFile: true, hasSample: sampleNames.Contains(fileName)));
        }

        var userNames = userFiles.Select(p => Path.GetFileName(p)).ToHashSet(FileNames);
        foreach (var path in sampleFiles)
        {
            var fileName = Path.GetFileName(path);
            if (userNames.Contains(fileName)) continue; // overridden by the user's copy
            if (TryLoad(path, problems) is { } layout)
                entries.Add(new StoredLayout(layout, fileName, isUserFile: false, hasSample: true));
        }

        var sorted = entries
            .OrderBy(e => e.Layout.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.FileName, FileNames)
            .ToList();
        return new LayoutLoadResult(sorted, problems);
    }

    /// <summary>
    /// Why saving a layout with this name would be unsafe, or null if it's fine: its file would overwrite another
    /// layout's file, or hide a sample. original is the stored layout being changed, or null for a new one.
    /// (Name checks such as "empty" or "already used" are LayoutDraft's job.)
    /// </summary>
    public string? SaveProblem(string name, StoredLayout? original)
    {
        var fileName = FileNameForSave(name, original);
        if (original is not null && FileNames.Equals(fileName, original.FileName))
            return null; // its own file

        if (File.Exists(Path.Combine(UserFolder, fileName)))
            return $"Another layout file is already called {fileName}. Choose another name.";
        if (BundledFolder is not null && File.Exists(Path.Combine(BundledFolder, fileName)))
            return $"A sample layout file is already called {fileName}. Choose another name.";
        return null;
    }

    /// <summary>
    /// Save a layout in the user's folder and return where it went. original is the stored layout it was edited from,
    /// or null for a new one. A layout keeps its file while its name stays the same (so a changed sample overrides the
    /// sample); a renamed one moves to a file named after its new name, and its old user file is removed.
    /// Throws InvalidOperationException if SaveProblem isn't null, and IOException etc. if the disk says no.
    /// </summary>
    public StoredLayout Save(Layout layout, StoredLayout? original)
    {
        if (SaveProblem(layout.Name, original) is { } problem)
            throw new InvalidOperationException(problem);

        var fileName = FileNameForSave(layout.Name, original);
        Directory.CreateDirectory(UserFolder);
        var path = Path.Combine(UserFolder, fileName);

        // Write a temporary file first and then swap it in, so a full disk or a crash can't leave half a layout.
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToJson(layout));
        File.Move(temp, path, overwrite: true);

        // Renamed: remove the old file, but only once the new one is safely written. Samples are never removed.
        if (original is { IsUserFile: true } && !FileNames.Equals(original.FileName, fileName))
            File.Delete(Path.Combine(UserFolder, original.FileName));

        return new StoredLayout(layout, fileName, isUserFile: true,
            hasSample: BundledFolder is not null && File.Exists(Path.Combine(BundledFolder, fileName)));
    }

    /// <summary>Delete a user's layout file. If it overrode a sample, the sample shows again. Samples can't be deleted.</summary>
    public void Delete(StoredLayout layout)
    {
        if (!layout.CanDelete)
            throw new InvalidOperationException($"{layout.Layout.Name} is a sample that comes with Overjoyed, so it can't be deleted.");
        File.Delete(Path.Combine(UserFolder, layout.FileName));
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

    public static Layout Parse(string json)
    {
        var layout = JsonSerializer.Deserialize<Layout>(json, JsonOptions) ?? throw new InvalidDataException("Layout file is empty.");

        // "games": null or "control": null in a file shouldn't crash the app later: treat them as empty.
        layout.Name ??= "";
        layout.Games = (layout.Games ?? new()).Where(g => g is not null).ToList();
        layout.Bindings = (layout.Bindings ?? new()).Where(b => b is not null).ToList();
        foreach (var binding in layout.Bindings)
        {
            binding.Trigger ??= "";
            binding.Output ??= "";
            binding.Control ??= "";
        }
        return layout;
    }

    public static string ToJson(Layout layout) => JsonSerializer.Serialize(layout, JsonOptions);

    /// <summary>The first layout that lists this game's process name, or null.</summary>
    public static Layout? FindForGame(IEnumerable<Layout> layouts, string processName) =>
        layouts.FirstOrDefault(l => l.Games.Contains(processName, StringComparer.OrdinalIgnoreCase));

    /// <summary>The file name a new layout with this name gets, e.g. "My Game" → "my-game.json".</summary>
    public static string FileNameFor(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Trim().ToLowerInvariant()
            .Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray());
        return (safe.Length == 0 ? "layout" : safe) + ".json";
    }

    // Unchanged name: keep the file (a sample's file name needn't match its name). New or renamed: named after the name.
    private static string FileNameForSave(string name, StoredLayout? original) =>
        original is not null && string.Equals(original.Layout.Name, name, StringComparison.Ordinal)
            ? original.FileName
            : FileNameFor(name);

    private static List<string> ListFiles(string folder, List<LayoutProblem> problems)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.json").OrderBy(p => p, FileNames).ToList()
                : new List<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add(new LayoutProblem(folder, ex.Message));
            return new List<string>();
        }
    }

    private static Layout? TryLoad(string path, List<LayoutProblem> problems)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            problems.Add(new LayoutProblem(Path.GetFileName(path), ex.Message));
            return null;
        }
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
