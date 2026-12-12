using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

/// <summary>
/// Try every control of every output by hand (task A2). Opened from the main window while the engine is stopped,
/// with its own output instances, so there's never a second virtual Xbox pad.
/// </summary>
public partial class OutputTesterWindow : Window
{
    private readonly IOutputModule[] _outputs = AppModules.CreateOutputs();
    private readonly List<IOutputModule> _started = new();
    private readonly Dictionary<IOutputModule, string> _unavailable = new();
    private readonly OutputTester _tester = new(TimeProvider.System);

    // True while the tester is driving an output. Only used for text input (WM_CHAR), which doesn't carry our tag:
    // keys and clicks are recognised by InjectedInput's tag instead. Each try gets a number, so a late "off" from an
    // earlier try can't switch this off for the current one.
    private volatile bool _sending;
    private int _sendingGeneration;

    public OutputTesterWindow(Window owner, Slider textSize)
    {
        InitializeComponent();
        Owner = owner;
        SetBinding(FontSizeProperty, new System.Windows.Data.Binding(nameof(Slider.Value)) { Source = textSize });

        _tester.Status += message => Dispatcher.InvokeAsync(() => SetStatus(message));
        _tester.SendingChanged += sending =>
        {
            if (sending)
            {
                Interlocked.Increment(ref _sendingGeneration);
                _sending = true;
            }
            else
            {
                // Background priority runs after input that's already queued, so the last character is still ignored.
                var generation = Volatile.Read(ref _sendingGeneration);
                Dispatcher.InvokeAsync(() =>
                {
                    if (Volatile.Read(ref _sendingGeneration) == generation) _sending = false;
                }, DispatcherPriority.Background);
            }
        };

        // Ignore the keys and clicks the tester itself sends into this window, so they can't press Try it again or
        // close it. The user's own input always gets through, so Stop (Alt+P) and Esc work mid-try.
        PreviewKeyDown += IgnoreOurOwnInput;
        PreviewKeyUp += IgnoreOurOwnInput;
        PreviewMouseDown += IgnoreOurOwnInput;
        PreviewMouseUp += IgnoreOurOwnInput;
        PreviewTextInput += (_, e) => { if (_sending) e.Handled = true; }; // see _sending

        Loaded += (_, _) => StartOutputs();
        Closed += (_, _) => StopOutputs();
    }

    private void StartOutputs()
    {
        foreach (var output in _outputs)
        {
            try
            {
                output.Start();
                _started.Add(output);
            }
            catch (Exception ex)
            {
                _unavailable[output] = ex.Message; // e.g. ViGEmBus isn't installed
            }
        }

        OutputPicker.ItemsSource = _outputs;
        OutputPicker.SelectedIndex = 0;
        if (_unavailable.Count > 0)
            SetStatus(string.Join(" ", _unavailable.Select(u => $"{u.Key.DisplayName} is unavailable: {u.Value}")));
        OutputPicker.Focus();
    }

    private void StopOutputs()
    {
        _tester.Stop(); // releases whatever is held, before the outputs go away
        foreach (var output in _started)
        {
            try { output.Stop(); }
            catch (Exception) { /* closing anyway */ }
        }
        _started.Clear();
    }

    private void OutputPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (OutputPicker.SelectedItem is not IOutputModule output) return;

        ControlList.ItemsSource = output.Controls.Select(c => new ControlItem(c, OutputTester.IsMoveControl(output, c))).ToList();
        ControlList.SelectedIndex = 0;

        // Keys and clicks land in whatever program is in front, so give time to switch to Notepad.
        // The virtual pad works whatever is in front.
        WaitPicker.SelectedIndex = output is KeyboardOutput or MouseOutput ? 1 : 0;
    }

    private void Try_Click(object sender, RoutedEventArgs e)
    {
        if (OutputPicker.SelectedItem is not IOutputModule output || ControlList.SelectedItem is not ControlItem control)
        {
            SetStatus("Pick an output and a control first.");
            return;
        }
        if (_unavailable.TryGetValue(output, out var reason))
        {
            SetStatus($"{output.DisplayName} is unavailable: {reason}");
            return;
        }

        var seconds = WaitPicker.SelectedItem is ComboBoxItem { Tag: string tag } ? int.Parse(tag, CultureInfo.InvariantCulture) : 0;
        _tester.Try(output, control.Name, TimeSpan.FromSeconds(seconds));
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _tester.Stop();

    private static void IgnoreOurOwnInput(object sender, RoutedEventArgs e)
    {
        if (InjectedInput.IsCurrentMessageOurs()) e.Handled = true;
    }

    private void SetStatus(string message)
    {
        Status.Text = message;
        UIElementAutomationPeer.FromElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>A row in the control list. ToString is what the list shows and Narrator reads.</summary>
    private sealed record ControlItem(string Name, bool IsMove)
    {
        public override string ToString() => IsMove ? $"{Name} (moves up, right, down, left)" : Name;
    }
}
