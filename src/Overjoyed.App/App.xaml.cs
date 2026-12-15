using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace Overjoyed.App;

public partial class App : Application
{
    // Held for as long as this copy runs: a second copy finds it taken and closes. Two copies would make two dials, two
    // virtual Xbox pads (each copy's gamepad input could read the other's), and save over each other's settings.
    private static Mutex? _onlyCopy;

    /// <summary>Swap the colour theme. fileName is a file in Themes/ without ".xaml", e.g. "HighContrast".</summary>
    public static void ApplyTheme(string fileName)
    {
        Current.Resources.MergedDictionaries[0] = fileName == "HighContrast" && SystemParameters.HighContrast
            ? WindowsHighContrastTheme()
            : new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{fileName}.xaml") };
    }

    // While Windows' high contrast is on, the colours of the user's own Windows high contrast theme (HC Black, White,
    // Desert, Aquatic...), not the app's fixed black and yellow: some people need a light background, and they chose
    // their colours for a reason. Same keys as Themes/*.xaml.
    // Read from Windows each time (GetSysColor), not from WPF's SystemColors: WPF updates its copy only when its own
    // hidden window gets the colour-change message, which can come after the high contrast change we react to.
    private static ResourceDictionary WindowsHighContrastTheme() => new()
    {
        ["WindowBackgroundBrush"] = Frozen(SysColor(ColorWindow)),
        ["TextBrush"] = Frozen(SysColor(ColorWindowText)),
        ["ControlBackgroundBrush"] = Frozen(SysColor(ColorButtonFace)),
        ["ControlBorderBrush"] = Frozen(SysColor(ColorButtonText)),
        ["AccentBrush"] = Frozen(SysColor(ColorHighlight)),
        ["FocusBrush"] = Frozen(SysColor(ColorHotLight)),
        ["OverlayFillBrush"] = Frozen(SysColor(ColorWindow)),
        ["OverlayStrokeBrush"] = Frozen(SysColor(ColorWindowText)),
    };

    private const int ColorWindow = 5, ColorWindowText = 8, ColorHighlight = 13, ColorButtonFace = 15,
        ColorButtonText = 18, ColorHotLight = 26;

    // GetSysColor gives 0x00BBGGRR.
    private static Color SysColor(int index)
    {
        uint bgr = GetSysColor(index);
        return Color.FromRgb((byte)bgr, (byte)(bgr >> 8), (byte)(bgr >> 16));
    }

    [DllImport("user32.dll")]
    private static extern uint GetSysColor(int index);

    private const int AnyProcess = -1; // ASFW_ANY

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    // Frozen: shared by every window and redrawn often, and never changed (the theme is rebuilt instead).
    private static SolidColorBrush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A last safety net. Overjoyed is often someone's only way to play: an unexpected error is reported (with
        // everything let go, by stopping) instead of closing the app in the middle of a game. Before the main window
        // is up there's nothing to report it in, or to keep running: say what happened and close.
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            if (MainWindow is MainWindow { IsLoaded: true } main) main.ReportUnexpectedError(args.Exception);
            else FailToStart(args.Exception);
        };

        // One copy at a time: two would fight over the same keys and the same virtual pad. A second copy brings the
        // first one's window forward (it's often hidden behind a game) and closes.
        bool firstCopy;
        try
        {
            _onlyCopy = new Mutex(initiallyOwned: true, $@"Local\{InstanceName}", out firstCopy);
        }
        catch (UnauthorizedAccessException)
        {
            firstCopy = false; // a copy running as administrator holds it, and won't let this one in
        }
        if (!firstCopy)
        {
            try
            {
                using var showFirst = EventWaitHandle.OpenExisting($@"Local\{InstanceName}.Show");
                // Windows only lets the program in front hand the foreground on. This copy was just started (so it
                // is in front): let the first copy take it, or its window only flashes on the taskbar.
                AllowSetForegroundWindow(AnyProcess);
                showFirst.Set();
            }
            catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
            {
                MessageBox.Show("Overjoyed is already open. Use the window that's already there (it may be behind others).",
                    "Overjoyed", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            Shutdown();
            return;
        }
        _showRequests = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{InstanceName}.Show");
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequests,
            (_, _) => Dispatcher.Post(BringForward), null, Timeout.Infinite, executeOnlyOnce: false);

        try
        {
            // Respect Windows' own high contrast setting from the start.
            if (SystemParameters.HighContrast)
                ApplyTheme("HighContrast");

            MainWindow = new MainWindow();
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            FailToStart(ex);
        }
    }

    // Unique, so another program can't hold the name and stop Overjoyed from starting.
    private const string InstanceName = "Overjoyed.App.6f1d2c3e-8b4a-4e57-9d0c-5a7f2b1e9c84";
    private EventWaitHandle? _showRequests;
    private RegisteredWaitHandle? _showWait;

    private void BringForward()
    {
        if (MainWindow is not { IsLoaded: true } window) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
    }

    private void FailToStart(Exception ex)
    {
        try
        {
            MessageBox.Show($"Overjoyed couldn't start: {ex.Message}\n\nTry opening it again. If this keeps happening, " +
                "please send this message to the people who made Overjoyed.", "Overjoyed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _showRequests?.Dispose();
        if (_onlyCopy is not null)
        {
            try { _onlyCopy.ReleaseMutex(); } catch (ApplicationException) { /* not ours (the second copy) */ }
            _onlyCopy.Dispose();
        }
        base.OnExit(e);
    }
}
