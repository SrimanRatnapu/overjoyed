using Overjoyed.Modules.Windows;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>docs/OUTPUT_CHECKLIST.md is the by-hand test of every output. It has to name every control.</summary>
public class ChecklistTests
{
    private static readonly string Checklist = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OUTPUT_CHECKLIST.md"));

    public static TheoryData<string> XboxControlNames() => new(XboxControls.All);

    public static TheoryData<string> MouseControlNames() => new(new MouseOutput().Controls);

    [Theory]
    [MemberData(nameof(XboxControlNames))]
    public void Every_xbox_control_has_a_checkbox_in_the_xbox_section(string control) =>
        Assert.Contains($"- [ ] `{control}`", Section("## Virtual Xbox controller"));

    [Theory]
    [MemberData(nameof(MouseControlNames))]
    public void Every_mouse_control_has_a_checkbox_in_the_mouse_section(string control) =>
        Assert.Contains($"- [ ] `{control}`", Section("## Mouse"));

    // The text from a "## " heading up to the next one. Controls like "Left" exist in several outputs,
    // so each has to be found in its own section.
    private static string Section(string heading)
    {
        var start = Checklist.IndexOf(heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"The checklist has no '{heading}' section.");
        var end = Checklist.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? Checklist[start..] : Checklist[start..end];
    }

    [Fact]
    public void Every_key_the_checklist_names_is_a_real_key()
    {
        var section = Section("## Keyboard (in Notepad)");

        var named = System.Text.RegularExpressions.Regex.Matches(section, @"- \[ \] (`[^`]+`(?:, `[^`]+`)*)")
            .SelectMany(m => System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "`([^`]+)`").Select(k => k.Groups[1].Value))
            .ToList();

        Assert.NotEmpty(named);
        Assert.All(named, key => Assert.True(KeyNames.TryGet(key, out _), $"'{key}' is not a key name"));
    }
}
