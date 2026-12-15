using System.Diagnostics;
using System.Runtime.InteropServices;
using Overjoyed.Core;

namespace Overjoyed.Modules.Windows;

/// <summary>
/// Tells the app which program is in front, so it can switch to that game's layout automatically (task A4).
/// Every 500 ms it reads the foreground window's process name (e.g. "notepad", "ShotgunKing"; no ".exe") and raises
/// ForegroundChanged when that changes. The timing and rules are ForegroundPoller's (Core, unit-tested); this class
/// only does the Windows part.
///
/// - Overjoyed's own windows are ignored (by process id), so focusing the settings window doesn't count.
/// - A process it can't read (exited, access denied) is skipped, never crashed on.
/// - ForegroundChanged is raised on a timer thread: hand it to the UI thread with Dispatcher.BeginInvoke.
///
/// Which layout to use is decided by AutoSwitcher (Core); MainWindow connects the two.
/// </summary>
public sealed class ForegroundWatcher : IDisposable
{
    private readonly ForegroundPoller _poller;

    public ForegroundWatcher() : this(TimeProvider.System) { }

    public ForegroundWatcher(TimeProvider time)
    {
        _poller = new ForegroundPoller(ReadForegroundProcessName, time);
        _poller.Changed += name => ForegroundChanged?.Invoke(name);
    }

    /// <summary>Another program came to the front. The argument is its process name. Raised on a timer thread.</summary>
    public event Action<string>? ForegroundChanged;

    /// <summary>Start watching. The first program seen is always reported.</summary>
    public void Start() => _poller.Start();

    /// <summary>Stop watching. ForegroundChanged isn't raised after this returns.</summary>
    public void Stop() => _poller.Stop();

    public void Dispose() => _poller.Dispose();

    /// <summary>
    /// The process name of the window in front, or null if there isn't one, it's Overjoyed's own, or it can't be read.
    /// </summary>
    internal static string? ReadForegroundProcessName()
    {
        var window = GetForegroundWindow();
        if (window == 0) return null; // nothing in front, e.g. while switching windows or on the lock screen

        GetWindowThreadProcessId(window, out var processId);
        if (processId == 0 || processId == Environment.ProcessId) return null;

        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // exited in the meantime, or we're not allowed to look at it
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
}
