using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Overjoyed.Core;

namespace Overjoyed.App;

// Task A3: the settings file, and the "Dial" section of the main window (size, move mode, dwell).
// MainWindow.xaml.cs only calls LoadSettings (constructor), ShowOverlay (Start) and HideOverlayUnlessMoving (Stop).
public partial class MainWindow
{
    private const double NudgeStep = 10, FineNudgeStep = 1; // DIPs; Ctrl+arrow = fine

    private readonly SettingsStore _settingsStore = new(SettingsStore.DefaultPath);
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private AppSettings _settings = new();
    private bool _settingsChanged;

    /// <summary>Load the settings file and put its values into the controls. Called once, from the constructor.</summary>
    private void LoadSettings()
    {
        _settings = _settingsStore.Load(out var problem);

        // Theme: High contrast while Windows' high contrast is on (as when it's turned on later, see
        // MainWindow.HighContrast.cs; not saved as a choice), else the saved one, else Dark.
        var theme = SystemParameters.HighContrast ? "HighContrast" : _settings.KnownTheme ?? "Dark";
        foreach (var item in ThemePicker.Items.OfType<ComboBoxItem>())
            item.IsSelected = Equals(item.Tag, theme);
        App.ApplyTheme(theme);

        TextSize.Value = _settings.TextSize;
        DialSize.Minimum = AppSettings.MinDialSize;
        DialSize.Maximum = AppSettings.MaxDialSize;
        DialSize.Value = _settings.DialSize;

        foreach (var ms in AppSettings.DwellChoices)
        {
            var item = new ComboBoxItem { Content = ms == 0 ? "Off" : $"{ms} ms", Tag = ms };
            AutomationProperties.SetName(item, ms == 0 ? "Off" : $"{ms} milliseconds");
            DwellPicker.Items.Add(item);
        }
        _settings.DwellMilliseconds = AppSettings.NearestDwellChoice(_settings.DwellMilliseconds);
        DwellPicker.SelectedIndex = AppSettings.DwellChoices.ToList().IndexOf(_settings.DwellMilliseconds);
        ApplyDwell();

        // Auto-switch (A4, MainWindow.AutoSwitch.cs). Safe before Start: its handler does nothing while stopped.
        AutoSwitch.IsChecked = _settings.AutoSwitch;

        // Only now listen for changes, so putting the saved values in doesn't count as one.
        AutoSwitch.Checked += (_, _) => Remember(s => s.AutoSwitch = true);
        AutoSwitch.Unchecked += (_, _) => Remember(s => s.AutoSwitch = false);
        ThemePicker.SelectionChanged += (_, _) =>
        {
            if (_followingWindowsTheme) return; // following Windows' high contrast isn't the user's choice
            if (ThemePicker.SelectedItem is ComboBoxItem { Tag: string chosen }) Remember(s => s.Theme = chosen);
        };
        TextSize.ValueChanged += (_, e) => Remember(s => s.TextSize = e.NewValue);
        DialSize.ValueChanged += (_, e) => ResizeDial(e.NewValue);
        DwellPicker.SelectionChanged += (_, _) =>
        {
            if (DwellPicker.SelectedItem is not ComboBoxItem { Tag: int ms }) return;
            Remember(s => s.DwellMilliseconds = ms);
            ApplyDwell();
        };
        MoveDial.Checked += (_, _) => StartMoveMode();
        MoveDial.Unchecked += (_, _) => EndMoveMode();
        MoveDial.PreviewKeyDown += MoveDial_PreviewKeyDown;
        // Esc ends move mode wherever the focus is. Bubbling KeyDown, so an open drop-down still closes on Esc first.
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || e.Handled || MoveDial.IsChecked != true) return;
            MoveDial.IsChecked = false;
            e.Handled = true;
        };
        _dial.DwellPressFailed += ex => Dispatcher.InvokeAsync(() => SetStatus($"The dial couldn't press: {ex.Message}"));
        SystemParameters.StaticPropertyChanged += OnScreenParameterChanged;

        _saveTimer.Tick += (_, _) => SaveSettings();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; // a static event: would keep us alive
            SystemParameters.StaticPropertyChanged -= OnScreenParameterChanged; // the same
            SaveSettings();
            CloseOverlay(); // also in move mode, or the app would keep running with no window
        };

        if (problem is not null) AddStatus(problem);
    }

    // Dwell, plus a short grace time with it: with dwell on (players with a tremor), a twitch out of the slice and
    // back doesn't lose the press or restart the wait.
    private void ApplyDwell()
    {
        _dial.DwellTime = _settings.DwellTime;
        _dial.GraceTime = _settings.DwellTime > TimeSpan.Zero ? TimeSpan.FromMilliseconds(150) : TimeSpan.Zero;
    }

    // Change a setting and save it soon (a slider being dragged changes many times a second).
    private void Remember(Action<AppSettings> change)
    {
        change(_settings);
        _settingsChanged = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Save if anything changed. False (with the reason in the status line) if the file couldn't be written.</summary>
    private bool SaveSettings()
    {
        _saveTimer.Stop();
        if (!_settingsChanged) return true;
        try
        {
            _settingsStore.Save(_settings);
            _settingsChanged = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            SetStatus($"Could not save the settings to {_settingsStore.Path}: {ex.Message}");
            return false;
        }
    }

    // ---- The overlay ----

    /// <summary>Show the dial (if it isn't already), in move mode if Move dial is on.</summary>
    private void ShowOverlay()
    {
        if (_overlay is not null)
        {
            _overlay.MoveMode = MoveDial.IsChecked == true;
            return;
        }

        _overlay = new OverlayWindow(_dial) { MoveMode = MoveDial.IsChecked == true };
        _overlay.SetBinding(FontSizeProperty, new System.Windows.Data.Binding(nameof(Slider.Value)) { Source = TextSize });
        _overlay.DragFinished += OnDialDragged;
        PlaceOverlay();
        _overlay.Show(); // ShowActivated is off and the window has WS_EX_NOACTIVATE: focus stays where it is
    }

    /// <summary>Called when the engine stops: the dial goes away, unless the user is still moving it.</summary>
    private void HideOverlayUnlessMoving()
    {
        if (MoveDial.IsChecked != true) CloseOverlay();
    }

    private void CloseOverlay()
    {
        // Forget it first: closing mid-drag ends the drag, and OnDialDragged mustn't move a closing window.
        var overlay = _overlay;
        _overlay = null;
        overlay?.Close();
    }

    private void PlaceOverlay()
    {
        var size = DialSizeOnScreen();
        var position = DialPosition(size);
        _overlay?.Place(position.Left, position.Top, size);
    }

    // Where the dial is (at its current size, or the given one): the saved place pulled back on screen, or the
    // default corner. The setting itself is kept, so the dial goes back to a second monitor once it's plugged in again.
    private DialPosition DialPosition(double? size = null) =>
        DialPlacement.Place(_settings.DialLeft, _settings.DialTop, size ?? DialSizeOnScreen(), WorkArea(), VisibleArea());

    // The dial's size as drawn: the setting, but never bigger than the screen without the taskbar (a big dial on a
    // small, scaled-up screen). Placing, nudging, dragging and the edge check all use this, so they agree.
    private double DialSizeOnScreen()
    {
        var area = WorkArea();
        return Math.Min(_settings.DialSize, Math.Min(area.Width, area.Height));
    }

    // The primary screen minus the taskbar, in DIPs.
    private static ScreenRect WorkArea()
    {
        var area = SystemParameters.WorkArea;
        return new ScreenRect(area.Left, area.Top, area.Width, area.Height);
    }

    // The box around all monitors, in DIPs (of the primary monitor's scaling; good enough with mixed scaling).
    private static ScreenRect VisibleArea() => new(
        SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
        SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);

    // A monitor was plugged in or out, or the resolution changed: pull the dial back on screen. Raised on another
    // thread; Background priority lets WPF update SystemParameters first.
    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(PlaceOverlay, DispatcherPriority.Background);

    // The same, but raised once WPF itself has updated the screen sizes. Also covers the taskbar moving.
    private void OnScreenParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.WorkArea) or nameof(SystemParameters.VirtualScreenWidth)
            or nameof(SystemParameters.VirtualScreenHeight) or nameof(SystemParameters.VirtualScreenLeft)
            or nameof(SystemParameters.VirtualScreenTop))
            Dispatcher.InvokeAsync(PlaceOverlay);
    }

    private void ResizeDial(double size)
    {
        var old = _settings.DialSize;
        Remember(s =>
        {
            s.DialSize = size;
            if (s.DialLeft is not null && s.DialTop is not null)
            {
                var moved = DialPlacement.Resize(DialPosition(old), old, size, VisibleArea());
                (s.DialLeft, s.DialTop) = (moved.Left, moved.Top);
            }
        });
        PlaceOverlay();
    }

    // ---- Move mode ----

    private void StartMoveMode()
    {
        ShowOverlay();
        MoveDial.Focus(); // Alt+M clicks without focusing; the arrow keys need the focus here
        SetStatus("Moving the dial: use the arrow keys on Move dial (hold Ctrl for small steps) or drag it with " +
                  "the mouse. Press Esc or Move dial again to finish.");
    }

    private void EndMoveMode()
    {
        // Leaving move mode first ends a drag in progress, which saves where it was dropped.
        if (_overlay is not null) _overlay.MoveMode = false;
        if (_engine is null) CloseOverlay();
        if (!SaveSettings()) return; // the status line says why; don't cover it with "saved"
        SetStatus(_engine is null ? "Dial position saved." : "Dial position saved. Hovering the dial presses again.");
    }

    private void MoveDial_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (MoveDial.IsChecked != true) return;

        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? FineNudgeStep : NudgeStep;
        switch (e.Key)
        {
            case Key.Left: Nudge(-step, 0); break;
            case Key.Right: Nudge(step, 0); break;
            case Key.Up: Nudge(0, -step); break;
            case Key.Down: Nudge(0, step); break;
            case Key.Escape: MoveDial.IsChecked = false; break;
            default: return; // Tab, Space etc. work as usual
        }
        e.Handled = true;
    }

    private void Nudge(double dx, double dy) =>
        MoveDialTo(DialPlacement.Nudge(DialPosition(), dx, dy, DialSizeOnScreen(), VisibleArea()));

    private void OnDialDragged()
    {
        if (_overlay is null) return;
        MoveDialTo(DialPlacement.Clamp(new DialPosition(_overlay.Left, _overlay.Top), DialSizeOnScreen(), VisibleArea()));
    }

    private void MoveDialTo(DialPosition position)
    {
        Remember(s => (s.DialLeft, s.DialTop) = (position.Left, position.Top));
        PlaceOverlay();

        var edge = DialPlacement.AtEdge(position, DialSizeOnScreen(), VisibleArea()) ? " Edge of the screen." : "";
        SetStatus($"Dial at {position.Left:0}, {position.Top:0}.{edge}");
    }
}
