using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Overjoyed.Core;

/// <summary>What the auto-switch rules decided for the program that came to the front.</summary>
public enum AutoSwitchAction
{
    /// <summary>A layout lists this program and it isn't the active one: switch to it.</summary>
    Switch,
    /// <summary>The layout that lists this program is already active: nothing to do.</summary>
    AlreadyActive,
    /// <summary>No layout lists this program: keep the current layout (alt-tabbing to Discord mid-game).</summary>
    Keep,
    /// <summary>Overjoyed itself, or no name: not a reason to change anything.</summary>
    Ignore,
}

/// <summary>
/// One decision. Layout is the layout to use from now on: the new one for Switch, otherwise the active one (which
/// can be null if none was given). Message says why, in words for the status line, e.g.
/// "Notepad is in front: Keyboard test (Notepad)."
/// </summary>
public sealed record AutoSwitchDecision(AutoSwitchAction Action, string ProcessName, Layout? Layout, string Message)
{
    [MemberNotNullWhen(true, nameof(Layout))]
    public bool ShouldSwitch => Action == AutoSwitchAction.Switch && Layout is not null;
}

/// <summary>
/// The rules for switching layouts when another program comes to the front (fed by ForegroundWatcher):
/// - a program that a layout lists in Games switches to that layout (the first one, like LayoutStore.FindForGame),
///   unless it's already active;
/// - any other program keeps the current layout, so alt-tabbing to Discord doesn't drop the game's layout;
/// - Overjoyed's own process is ignored, even if a layout lists it.
/// Process names are compared ignoring case. The layouts are passed in each time, so edited or reloaded layouts
/// are picked up.
/// </summary>
public sealed class AutoSwitcher
{
    private readonly string? _ownProcessName;

    /// <param name="ownProcessName">Overjoyed's own process name (Process.GetCurrentProcess().ProcessName), ignored.</param>
    public AutoSwitcher(string? ownProcessName = null) => _ownProcessName = ownProcessName;

    public AutoSwitchDecision Decide(string? processName, IEnumerable<Layout> layouts, Layout? active)
    {
        ArgumentNullException.ThrowIfNull(layouts);

        var name = GameNames.Normalize(processName);
        var shown = Display(name);

        if (name.Length == 0)
            return new(AutoSwitchAction.Ignore, name, active, "No program is in front.");

        if (string.Equals(name, _ownProcessName, StringComparison.OrdinalIgnoreCase))
            return new(AutoSwitchAction.Ignore, name, active, "Overjoyed is in front: layout unchanged.");

        // The layout already in use wins if it lists this program too: if two layouts list the same game,
        // the one the user picked must stay, not be replaced by the first in the list.
        if (active is not null && GameNames.Lists(active, name))
            return new(AutoSwitchAction.AlreadyActive, name, active, $"{shown} is in front: already using {active.Name}.");

        var match = layouts.FirstOrDefault(l => GameNames.Lists(l, name));
        if (match is null)
        {
            var keeping = active is null ? "no layout for it." : $"no layout for it, keeping {active.Name}.";
            return new(AutoSwitchAction.Keep, name, active, $"{shown} is in front: {keeping}");
        }

        return new(AutoSwitchAction.Switch, name, match, $"{shown} is in front: {match.Name}.");
    }

    // "notepad" reads better as "Notepad". Only the first letter changes: "ShotgunKing" stays as it is.
    private static string Display(string processName) =>
        processName.Length == 0 ? processName
        : char.ToUpper(processName[0], CultureInfo.InvariantCulture) + processName[1..];
}

/// <summary>
/// Compares program names the way people type them in a layout's "games": letter case, spaces around the name and a
/// trailing ".exe" (as Task Manager's Details tab shows it) don't matter.
/// </summary>
public static class GameNames
{
    public static string Normalize(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? trimmed[..^4].TrimEnd() : trimmed;
    }

    public static bool Same(string? a, string? b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>True if the layout lists this program in its games.</summary>
    public static bool Lists(Layout layout, string? processName)
    {
        var name = Normalize(processName);
        // name is already normalised: normalising it again would turn "Setup.exe" (from "Setup.exe.exe") into "Setup".
        return name.Length > 0 && layout.Games.Any(g => string.Equals(Normalize(g), name, StringComparison.OrdinalIgnoreCase));
    }
}
