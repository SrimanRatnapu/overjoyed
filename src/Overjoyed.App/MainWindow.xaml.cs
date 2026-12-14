using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

public partial class MainWindow : Window
{
    private readonly LayoutStore _store = new(Path.Combine(AppContext.BaseDirectory, "layouts"));
    private readonly DialInput _dial = new();
    private Engine? _engine;
    private OverlayWindow? _overlay;

    public MainWindow()
    {
        InitializeComponent();
        LoadSettings();
        LoadLayouts();
        Closed += (_, _) => StopEngine();
    }

    private void LoadLayouts()
    {
        try
        {
            var layouts = _store.LoadAll();
            LayoutPicker.ItemsSource = layouts;
            LayoutPicker.SelectedIndex = layouts.Count > 0 ? 0 : -1;
            if (layouts.Count == 0) SetStatus($"No layouts found in {_store.Folder}.");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not load layouts: {ex.Message}");
        }
    }

    private void StartStop_Click(object sender, RoutedEventArgs e)
    {
        if (_engine is null) StartEngine();
        else StopEngine();
    }

    private void StartEngine()
    {
        if (LayoutPicker.SelectedItem is not Layout layout)
        {
            SetStatus("Pick a layout first.");
            return;
        }

        // Every module the app knows about. Adding a module = adding it to one of these lists.
        var inputs = new IInputModule[] { _dial, new GamepadInput() };
        var outputs = AppModules.CreateOutputs();

        _engine = new Engine(inputs, outputs);
        _engine.Log += message => Dispatcher.InvokeAsync(() => SetStatus(message));
        _engine.UseLayout(layout);
        _engine.Start();

        ShowOverlay();

        StartStop.Content = "_Stop";
        LayoutPicker.IsEnabled = false;
        TestOutputs.IsEnabled = false; // the tester makes its own outputs: never two virtual pads at once
        SetStatus($"Running: {layout.Name}.");
        UpdateAutoSwitch();
    }

    private void StopEngine()
    {
        StopAutoSwitch();
        _engine?.Stop();
        _engine = null;
        HideOverlayUnlessMoving();

        StartStop.Content = "_Start";
        LayoutPicker.IsEnabled = true;
        TestOutputs.IsEnabled = true;
        SetStatus("Stopped.");
    }

    private void TestOutputs_Click(object sender, RoutedEventArgs e)
    {
        if (_engine is not null) return;
        new OutputTesterWindow(this, TextSize).ShowDialog();
    }

    private void ThemePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (ThemePicker.SelectedItem is ComboBoxItem { Tag: string theme })
        {
            App.ApplyTheme(theme);
            _overlay?.Redraw();
        }
    }

    // Messages that come together (e.g. the engine's "Layout: X" and then why it switched) are shown and
    // announced once: only the last one, so Narrator doesn't read a string of them.
    private string? _pendingStatus;

    private void SetStatus(string message)
    {
        var alreadyQueued = _pendingStatus is not null;
        _pendingStatus = message;
        if (!alreadyQueued) Dispatcher.InvokeAsync(ShowPendingStatus, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void ShowPendingStatus()
    {
        if (_pendingStatus is not { } message) return;
        _pendingStatus = null;
        Status.Text = message;
        // Tell Narrator the status changed (works with LiveSetting="Polite" in the XAML).
        UIElementAutomationPeer.FromElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
