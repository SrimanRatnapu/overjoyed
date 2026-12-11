using System.Windows;

namespace Overjoyed.App;

public partial class App : Application
{
    /// <summary>Swap the colour theme. fileName is a file in Themes/ without ".xaml", e.g. "HighContrast".</summary>
    public static void ApplyTheme(string fileName)
    {
        Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{fileName}.xaml"),
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Respect Windows' own high contrast setting from the start.
        if (SystemParameters.HighContrast)
            ApplyTheme("HighContrast");
    }
}
