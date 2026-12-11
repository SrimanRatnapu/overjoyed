namespace Overjoyed.Modules.Windows;

/// <summary>
/// Tells the app which program is in front, so it can switch to that game's layout automatically.
///
/// TODO (Person A, see docs/WORK_SPLIT.md task A4):
///   1. Every ~500 ms: GetForegroundWindow() → GetWindowThreadProcessId() → Process.GetProcessById(pid).ProcessName.
///      (Or use SetWinEventHook(EVENT_SYSTEM_FOREGROUND) to avoid polling, once the simple version works.)
///   2. When the name changes, raise ForegroundChanged with it (e.g. "notepad", "ShotgunKing").
///   3. Ignore our own process, so focusing Overjoyed's settings doesn't switch layouts.
///   4. In MainWindow: LayoutStore.FindForGame(layouts, name) → engine.UseLayout(...).
/// </summary>
public sealed class ForegroundWatcher : IDisposable
{
#pragma warning disable CS0067 // not raised yet: TODO above
    public event Action<string>? ForegroundChanged;
#pragma warning restore CS0067

    public void Start() { /* TODO (Person A) */ }

    public void Dispose() { /* TODO (Person A) */ }
}
