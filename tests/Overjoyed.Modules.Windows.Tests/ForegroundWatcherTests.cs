using Overjoyed.Modules.Windows;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>
/// The Windows half of auto-switch. The rules (timing, what counts as a change) are tested in Core
/// (ForegroundPollerTests); these only check the Windows calls don't throw.
/// </summary>
public class ForegroundWatcherTests
{
    [WindowsFact]
    public void Reading_the_foreground_process_never_throws_and_never_names_us()
    {
        // Whatever is in front while the tests run (a terminal, Visual Studio, nothing in a CI service).
        var name = ForegroundWatcher.ReadForegroundProcessName();

        using var self = System.Diagnostics.Process.GetCurrentProcess();
        Assert.NotEqual(self.ProcessName, name);
    }

    [Fact]
    public void Start_stop_and_dispose_never_throw()
    {
        var watcher = new ForegroundWatcher();
        watcher.Start();
        watcher.Start();
        watcher.Stop();
        watcher.Start();
        watcher.Dispose();
        watcher.Dispose();
        watcher.Stop();
    }
}
