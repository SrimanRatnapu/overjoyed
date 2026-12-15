using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

public partial class MainWindow : Window
{
    // The user's layouts (%AppData%\Overjoyed\layouts, where every save goes) plus the samples next to the app.
    private readonly LayoutStore _store = new(LayoutStore.DefaultUserFolder, Path.Combine(AppContext.BaseDirectory, "layouts"));
    private readonly DialInput _dial = new();
    private Engine? _engine;
    private OverlayWindow? _overlay;

    public MainWindow()
    {
        InitializeComponent();
        OwnInputFilter.IgnoreAllOurInput(this); // the engine's keys and clicks are for the game, not for us
        WindowHelpers.KeepFocusInView(this);
        WindowHelpers.FitOnScreen(this);
        LoadSettings();
        WatchHighContrast();
        LoadLayouts();
        Closed += (_, _) => StopEngine();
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

        // Every module the app knows about. Adding a module = adding it to one of the lists in AppModules.
        var inputs = AppModules.CreateInputs(_dial);
        var outputs = AppModules.CreateOutputs();

        _engine = new Engine(inputs, outputs);
        // What the engine says while starting (its Log is raised right away, on this thread) goes into one message
        // with "Running", e.g. that the Xbox output is unavailable. Later messages go to the status line as they come.
        var startProblems = new List<string>();
        _engine.Log += startProblems.Add;
        _engine.UseLayout(layout);
        _engine.Start();
        _engine.Log -= startProblems.Add;
        _engine.Log += message => Dispatcher.Post(() => SetStatus(message));

        ShowOverlay();

        StartStop.Content = "_Stop";
        // Alt+S clicks Start without moving focus. If focus is on a control about to be disabled, it would fall back
        // to the window itself, with no focus ring anywhere: put it on Stop instead.
        if (LayoutPicker.IsKeyboardFocusWithin || TestOutputs.IsKeyboardFocused || EditLayouts.IsKeyboardFocused)
            StartStop.Focus();
        LayoutPicker.IsEnabled = false;
        TestOutputs.IsEnabled = false; // the tester makes its own outputs: never two virtual pads at once
        EditLayouts.IsEnabled = false; // its Try it makes its own outputs too
        SetStatus(string.Join(" ", startProblems.Where(m => !m.StartsWith("Layout:", StringComparison.Ordinal))
            .Prepend($"Running: {layout.Name}.")
            .Append(MoveDial.IsChecked == true ? "Move dial is on: press Esc to play." : "")
            .Where(m => m.Length > 0)));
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
        EditLayouts.IsEnabled = true;
        SetStatus("Stopped.");
    }

    /// <summary>Called by App for an error nothing else caught: stop (letting go of everything) and say what happened.</summary>
    public void ReportUnexpectedError(Exception error)
    {
        try { if (_engine is not null) StopEngine(); }
        catch (Exception) { /* already in trouble: at least say so below */ }
        SetStatus($"Something went wrong, so Overjoyed stopped: {error.Message} Press Start to go on.");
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
        if (!alreadyQueued) Dispatcher.Post(ShowPendingStatus, System.Windows.Threading.DispatcherPriority.Background);
    }

    // Like SetStatus, but adds to a message that's still waiting instead of replacing it: e.g. a settings problem
    // and a layout problem at startup must both be seen.
    private void AddStatus(string message)
    {
        if (_pendingStatus is { } waiting) _pendingStatus = waiting + " " + message;
        else SetStatus(message);
    }

    private void ShowPendingStatus()
    {
        if (_pendingStatus is not { } message) return;
        _pendingStatus = null;
        // Announced even when it's the same text again (an arrow at the screen edge, Start twice without a layout): the
        // user needs to hear the key was received.
        // Never throws: the safety net reports errors through here, so a failure would come straight back.
        try { WindowHelpers.Announce(Status, message); }
        catch (Exception) { Status.Text = message; }
    }
}
