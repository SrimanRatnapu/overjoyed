using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Overjoyed.App;

/// <summary>
/// A7: when Windows' high contrast is turned on or off while the app is open, switch the theme with it.
/// This follows Windows without saving it as the user's choice: turning high contrast off again brings back the
/// theme the user picked (or Dark).
/// </summary>
public partial class MainWindow
{
    // True while we change the theme picker ourselves, so MainWindow.Dial.cs doesn't save it as the user's choice.
    private bool _followingWindowsTheme;

    private void WatchHighContrast()
    {
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Closed += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged; // static events: would keep us alive
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        };
    }

    // Switching from one Windows high contrast theme to another (e.g. Black to White) changes the colours but not
    // SystemParameters.HighContrast: rebuild the theme from the new colours.
    private void OnUserPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category != Microsoft.Win32.UserPreferenceCategory.Color) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (!SystemParameters.HighContrast || ThemePicker.SelectedItem is not ComboBoxItem { Tag: "HighContrast" }) return;
            App.ApplyTheme("HighContrast");
            _overlay?.Redraw();
        });
    }

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.HighContrast)) return;
        Dispatcher.InvokeAsync(() =>
        {
            var on = SystemParameters.HighContrast;
            var theme = on ? "HighContrast" : _settings.KnownTheme ?? "Dark";
            var item = ThemePicker.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, theme));
            if (item is null) return;

            if (ReferenceEquals(ThemePicker.SelectedItem, item))
            {
                // Already picked, but "High contrast" means different colours with Windows' high contrast on (the
                // user's own) and off (the app's): apply it again.
                App.ApplyTheme(theme);
                _overlay?.Redraw();
            }
            else
            {
                _followingWindowsTheme = true;
                try { ThemePicker.SelectedItem = item; } // applies the theme (ThemePicker_SelectionChanged)
                finally { _followingWindowsTheme = false; }
            }

            SetStatus(on ? "Windows high contrast is on: using the High contrast theme."
                         : $"Windows high contrast is off: back to the {item.Content} theme.");
        });
    }
}
