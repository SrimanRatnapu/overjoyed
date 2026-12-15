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
    private static ResourceDictionary WindowsHighContrastTheme() => new()
    {
        ["WindowBackgroundBrush"] = Frozen(SystemColors.WindowColor),
        ["TextBrush"] = Frozen(SystemColors.WindowTextColor),
        ["ControlBackgroundBrush"] = Frozen(SystemColors.ControlColor),
        ["ControlBorderBrush"] = Frozen(SystemColors.ControlTextColor),
        ["AccentBrush"] = Frozen(SystemColors.HighlightColor),
        ["FocusBrush"] = Frozen(SystemColors.HotTrackColor),
        ["OverlayFillBrush"] = Frozen(SystemColors.WindowColor),
        ["OverlayStrokeBrush"] = Frozen(SystemColors.WindowTextColor),
    };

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
        // everything let go, by stopping) instead of closing the app in the middle of a game.
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            if (MainWindow is MainWindow main) main.ReportUnexpectedError(args.Exception);
        };

        _onlyCopy = new Mutex(initiallyOwned: true, @"Local\Overjoyed.App", out var firstCopy);
        if (!firstCopy)
        {
            MessageBox.Show("Overjoyed is already open. Use the window that's already there (it may be behind others).",
                "Overjoyed", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        // Respect Windows' own high contrast setting from the start.
        if (SystemParameters.HighContrast)
            ApplyTheme("HighContrast");

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_onlyCopy is not null)
        {
            try { _onlyCopy.ReleaseMutex(); } catch (ApplicationException) { /* not ours (the second copy) */ }
            _onlyCopy.Dispose();
        }
        base.OnExit(e);
    }
}
