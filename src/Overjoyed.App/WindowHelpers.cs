using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Overjoyed.App;

/// <summary>Small accessibility helpers every window uses.</summary>
internal static class WindowHelpers
{
    /// <summary>
    /// Run on the dispatcher's thread later, without waiting. Use this, not InvokeAsync: an exception in an
    /// InvokeAsync operation is stored in its (ignored) task and lost, while one here reaches the app's safety net
    /// (App.DispatcherUnhandledException), which reports it and lets everything go.
    /// </summary>
    public static void Post(this Dispatcher dispatcher, Action action, DispatcherPriority priority = DispatcherPriority.Normal) =>
        dispatcher.BeginInvoke(priority, action);

    /// <summary>
    /// Keep the focused control in view when content above it grows (a bigger text size, a longer list). WPF only
    /// scrolls a control into view when it gets focus, so otherwise it can slide out of sight while still focused.
    /// </summary>
    public static void KeepFocusInView(Window window) =>
        window.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.ExtentHeightChange == 0) return; // only when content changed size, not when it was scrolled
            window.Dispatcher.Post(() =>
            {
                if (Keyboard.FocusedElement is FrameworkElement focused && window.IsAncestorOf(focused))
                    focused.BringIntoView();
            }, DispatcherPriority.Loaded);
        }));

    /// <summary>Never taller than the screen without the taskbar (e.g. 1080p at 200 % leaves about 516 pixels).</summary>
    public static void FitOnScreen(Window window) => window.MaxHeight = SystemParameters.WorkArea.Height;

    /// <summary>
    /// Show a message in a status line and announce it. The automation peer is created if needed (it doesn't exist yet
    /// while a window is opening, so a message then was never announced). When the window isn't in front (e.g. a game
    /// is), a notification is raised as well: screen readers may not read live regions of a background window.
    /// </summary>
    public static void Announce(TextBlock status, string message)
    {
        status.Text = message;
        var peer = UIElementAutomationPeer.FromElement(status) ?? UIElementAutomationPeer.CreatePeerForElement(status);
        if (peer is null) return;
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (Window.GetWindow(status) is { IsActive: false })
            peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent,
                message, "OverjoyedStatus");
    }
}
