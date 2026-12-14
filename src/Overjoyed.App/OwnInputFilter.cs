using System.Windows;
using System.Windows.Threading;
using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

/// <summary>
/// Makes a window ignore the keys and clicks that its own OutputTester sends into it, so a tried key can't press the
/// window's buttons or close it. The user's own input always gets through, so Stop and Esc work mid-try.
/// Used by the Test outputs window and the layout editor's Try it.
/// </summary>
internal sealed class OwnInputFilter
{
    // True while the tester is driving an output. Only used for text input (WM_CHAR), which doesn't carry our tag:
    // keys and clicks are recognised by InjectedInput's tag instead. Each try gets a number, so a late "off" from an
    // earlier try can't switch this off for the current one.
    private volatile bool _sending;
    private int _sendingGeneration;

    private OwnInputFilter(Window window, OutputTester tester)
    {
        tester.SendingChanged += sending =>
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
                window.Dispatcher.InvokeAsync(() =>
                {
                    if (Volatile.Read(ref _sendingGeneration) == generation) _sending = false;
                }, DispatcherPriority.Background);
            }
        };

        window.PreviewKeyDown += IgnoreOurOwnInput;
        window.PreviewKeyUp += IgnoreOurOwnInput;
        window.PreviewMouseDown += IgnoreOurOwnInput;
        window.PreviewMouseUp += IgnoreOurOwnInput;
        window.PreviewTextInput += (_, e) => { if (_sending) e.Handled = true; }; // see _sending
    }

    /// <summary>Start filtering the window's input for this tester. Call once, from the window's constructor.</summary>
    public static void Attach(Window window, OutputTester tester) => _ = new OwnInputFilter(window, tester);

    /// <summary>
    /// Make a window ignore every key and click Overjoyed sends (they're meant for the game). The main window needs
    /// this: hovering the dial while Overjoyed is in front would otherwise press its own buttons, e.g. a layout's "S"
    /// is the access key of Stop. Also drops the character that follows one of our keys.
    /// </summary>
    public static void IgnoreAllOurInput(Window window)
    {
        var lastKeyWasOurs = false;
        window.PreviewKeyDown += (_, e) =>
        {
            lastKeyWasOurs = InjectedInput.IsCurrentMessageOurs();
            if (lastKeyWasOurs) e.Handled = true;
        };
        window.PreviewKeyUp += IgnoreOurOwnInput;
        window.PreviewMouseDown += IgnoreOurOwnInput;
        window.PreviewMouseUp += IgnoreOurOwnInput;
        window.PreviewTextInput += (_, e) => { if (lastKeyWasOurs) e.Handled = true; };
    }

    private static void IgnoreOurOwnInput(object sender, RoutedEventArgs e)
    {
        if (InjectedInput.IsCurrentMessageOurs()) e.Handled = true;
    }
}
