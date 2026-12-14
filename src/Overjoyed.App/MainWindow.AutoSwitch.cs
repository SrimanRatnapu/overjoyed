using System.Diagnostics;
using System.Windows;
using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

/// <summary>
/// Auto-switch per game (task A4). While the engine runs and "Switch layouts automatically" is ticked,
/// ForegroundWatcher reports the program in front, AutoSwitcher (Core) decides, and a switch here changes the engine's
/// layout, moves the layout picker to it and says why in the status line.
/// Everything in this file runs on the UI thread; the watcher's events are handed over with Dispatcher.InvokeAsync.
/// </summary>
public partial class MainWindow
{
    private static readonly AutoSwitcher Switcher = new(OwnProcessName());
    private ForegroundWatcher? _watcher;

    private void AutoSwitch_Changed(object sender, RoutedEventArgs e) => UpdateAutoSwitch();

    /// <summary>Watch while the engine runs and the box is ticked; otherwise don't.</summary>
    private void UpdateAutoSwitch()
    {
        if (_engine is null || AutoSwitch.IsChecked != true)
        {
            StopAutoSwitch();
            return;
        }
        if (_watcher is not null) return;

        var watcher = new ForegroundWatcher();
        // InvokeAsync, never Invoke: the watcher raises this while holding its lock, and Stop (on this thread) waits
        // for that lock.
        watcher.ForegroundChanged += name => Dispatcher.InvokeAsync(() => OnForegroundChanged(watcher, name));
        _watcher = watcher;
        watcher.Start();
    }

    private void StopAutoSwitch()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    private void OnForegroundChanged(ForegroundWatcher from, string processName)
    {
        // Queued before a Stop (or an uncheck), or from a watcher that's been replaced since: too late, ignore it.
        if (!ReferenceEquals(from, _watcher) || _engine is not { } engine) return;

        var layouts = LayoutPicker.Items.OfType<Layout>().ToList();
        var decision = Switcher.Decide(processName, layouts, engine.ActiveLayout);
        if (!decision.ShouldSwitch) return; // other programs keep the current layout

        try
        {
            engine.UseLayout(decision.Layout);
        }
        catch (Exception ex)
        {
            SetStatus($"Could not switch to {decision.Layout?.Name}: {ex.Message}");
            return;
        }
        LayoutPicker.SelectedItem = decision.Layout; // disabled while running, but shows what's active

        // UseLayout's own "Layout: ..." message reaches SetStatus through Dispatcher.InvokeAsync (see StartEngine).
        // Queue ours after it: SetStatus shows and announces only the last of messages that come together, so the
        // status line, and Narrator, say once why it switched.
        Dispatcher.InvokeAsync(() =>
        {
            if (ReferenceEquals(_engine, engine)) SetStatus(decision.Message);
        });
    }

    private static string OwnProcessName()
    {
        using var self = Process.GetCurrentProcess();
        return self.ProcessName;
    }
}
