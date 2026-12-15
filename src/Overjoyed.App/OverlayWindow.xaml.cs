using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Overjoyed.Core;

namespace Overjoyed.App;

/// <summary>
/// The on-screen dial. Feeds the pointer position into DialInput and draws the highlight and the dwell progress.
/// In move mode it doesn't press anything; instead it can be dragged. Where it goes and how big it is are decided
/// by the main window (Place).
/// </summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000; // clicking us does not steal focus from the game
    private const long WsExToolWindow = 0x00000080; // keep us out of Alt+Tab

    /// <summary>
    /// DialInput works in the coordinates of a dial this big, so its dead zone grows and shrinks with the dial.
    /// </summary>
    public const double ReferenceSize = AppSettings.DefaultDialSize;

    private readonly DialInput _input;
    private readonly DispatcherTimer _dwellRedraw;
    private bool _moveMode;
    private bool _dragging;
    private Point _dragFrom;
    private bool _closed;

    public OverlayWindow(DialInput input)
    {
        InitializeComponent();
        _input = input;
        Dial.SliceCount = input.SliceCount;
        Dial.ReferenceDeadZone = input.DeadZone;

        Dial.MouseMove += OnPointerMoved;
        Dial.MouseLeave += OnPointerLeft;
        Dial.MouseLeftButtonDown += OnDragStart;
        Dial.MouseLeftButtonUp += (_, _) => { if (_dragging) Dial.ReleaseMouseCapture(); };
        Dial.LostMouseCapture += OnDragEnd;

        // Redraws the dwell progress, and only runs while a slice is waiting.
        _dwellRedraw = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
        _dwellRedraw.Tick += (_, _) => Refresh();

        // The dial changes from a timer thread when dwell is on: hand that over to our thread.
        _input.StateChanged += OnInputChanged;
        Closed += (_, _) =>
        {
            // Let go of a pressed slice and any waiting dwell, whoever closed us (in move mode nothing is pressed).
            if (!MoveMode) _input.LetGo();
            _closed = true;
            _input.StateChanged -= OnInputChanged;
            _dwellRedraw.Stop();
        };
    }

    /// <summary>The user finished dragging the dial. Left and Top say where they dropped it.</summary>
    public event Action? DragFinished;

    /// <summary>
    /// Move mode: the dial shows a "Move" look, hovering doesn't press anything, and it can be dragged.
    /// Turning it on releases whatever the dial was pressing.
    /// </summary>
    public bool MoveMode
    {
        get => _moveMode;
        set
        {
            if (value == _moveMode) return;
            _moveMode = value;
            if (value) _input.LetGo();
            else if (_dragging) Dial.ReleaseMouseCapture();
            Refresh();
        }
    }

    /// <summary>Put the dial here, this big (device-independent pixels).</summary>
    public void Place(double left, double top, double size)
    {
        Width = Height = size;
        Left = left;
        Top = top;
    }

    public void Redraw() => Dial.InvalidateVisual();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = (long)GetWindowLongPtr(hwnd, GwlExStyle);
        SetWindowLongPtr(hwnd, GwlExStyle, (nint)(style | WsExNoActivate | WsExToolWindow));
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == FontSizeProperty) Dial?.InvalidateVisual(); // the "Move" text follows the text size
    }

    private void OnPointerMoved(object sender, MouseEventArgs e)
    {
        if (_dragging)
        {
            // The window moves with the pointer, so the pointer stays at the same spot inside it.
            var p = e.GetPosition(this);
            Left += p.X - _dragFrom.X;
            Top += p.Y - _dragFrom.Y;
            return;
        }
        if (_moveMode) return;

        var at = e.GetPosition(Dial);
        double scale = ReferenceSize / Math.Max(1, Math.Min(Dial.ActualWidth, Dial.ActualHeight));
        _input.PointerMoved((at.X - Dial.ActualWidth / 2) * scale, (at.Y - Dial.ActualHeight / 2) * scale);
        Refresh();
    }

    private void OnPointerLeft(object sender, MouseEventArgs e)
    {
        if (_moveMode) return;
        _input.PointerLeft();
        Refresh();
    }

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (!_moveMode) return;
        // Our own drag, not DragMove: no modal move loop, so nothing that could activate the window.
        _dragFrom = e.GetPosition(this);
        _dragging = Dial.CaptureMouse();
        e.Handled = true;
    }

    private void OnDragEnd(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        if (!_closed) DragFinished?.Invoke();
    }

    private void OnInputChanged() => Dispatcher.InvokeAsync(Refresh);

    // Show what the dial is doing now. On the UI thread.
    private void Refresh()
    {
        if (_closed) return;

        if (_moveMode)
        {
            _dwellRedraw.Stop();
            Dial.Show(pressed: null, waiting: null, progress: 0, moveMode: true);
            return;
        }

        var dwell = _input.PendingDwell;
        double progress = dwell?.Progress(_input.Time) ?? 0;
        Dial.Show(_input.CurrentSlice, dwell?.Slice, progress, moveMode: false);

        if (dwell is null) _dwellRedraw.Stop();
        else if (!_dwellRedraw.IsEnabled) _dwellRedraw.Start();
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hWnd, int index, nint value);
}

/// <summary>
/// Draws the dial: outer ring, slice dividers, dead zone, the pressed slice, and the dwell progress of a slice that's
/// waiting (a fill growing out from the centre). In move mode: a dashed accent ring and the word "Move".
/// </summary>
public sealed class DialView : FrameworkElement
{
    private int? _pressed, _waiting;
    private double _progress;
    private bool _moveMode;

    public int SliceCount { get; set; } = 4;

    /// <summary>Dead zone radius for a dial of OverlayWindow.ReferenceSize; scaled to the real size when drawn.</summary>
    public double ReferenceDeadZone { get; set; } = 40;

    public void Show(int? pressed, int? waiting, double progress, bool moveMode)
    {
        if (pressed == _pressed && waiting == _waiting && progress == _progress && moveMode == _moveMode) return;
        var oldStatus = Describe();
        (_pressed, _waiting, _progress, _moveMode) = (pressed, waiting, progress, moveMode);
        InvalidateVisual();

        // Tell Narrator (and other screen readers) when what the dial is doing changes; not on every progress step.
        var newStatus = Describe();
        if (newStatus != oldStatus && UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaisePropertyChangedEvent(AutomationElementIdentifiers.ItemStatusProperty, oldStatus, newStatus);
    }

    /// <summary>What the dial is doing, in words: read by Narrator as the dial's status (A7).</summary>
    public string Describe() =>
        _moveMode ? "Move mode: drag to move"
        : _pressed is int p ? $"{SliceName(p)} pressed"
        : _waiting is int w ? $"Waiting on {SliceName(w)}"
        : "Nothing pressed";

    private string SliceName(int slice) =>
        SliceCount == 4 ? new[] { "North", "East", "South", "West" }[slice] : $"Slice {slice + 1}";

    protected override AutomationPeer OnCreateAutomationPeer() => new DialAutomationPeer(this);

    /// <summary>
    /// Without this a custom-drawn element is invisible to screen readers. The dial is never focused (it must not
    /// take focus from the game), but Narrator can still find it, read its name and its status.
    /// </summary>
    private sealed class DialAutomationPeer(DialView owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => "Dial";
        protected override string GetNameCore() => "Overjoyed dial";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetItemStatusCore() => owner.Describe();
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var fill = ThemeBrush("OverlayFillBrush", Brushes.Black);
        var stroke = ThemeBrush("OverlayStrokeBrush", Brushes.White);
        var accent = ThemeBrush("AccentBrush", Brushes.DeepSkyBlue);

        double size = Math.Min(ActualWidth, ActualHeight);
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = size / 2 - 4;
        double deadZone = Math.Min(ReferenceDeadZone * size / OverlayWindow.ReferenceSize, radius / 2);

        if (_moveMode)
        {
            // The filled circle keeps the whole dial hit-testable, so it can be dragged from anywhere.
            dc.DrawEllipse(fill, new Pen(accent, 6) { DashStyle = DashStyles.Dash }, centre, radius - 1, radius - 1);
            DrawCentredText(dc, "Move", stroke, centre, maxWidth: radius * 1.6);
            return;
        }

        // The filled circle also makes the whole dial "hit-testable" (fully transparent pixels get no mouse events).
        dc.DrawEllipse(fill, new Pen(stroke, 3), centre, radius, radius);

        if (_pressed is int pressed)
            dc.DrawGeometry(accent, new Pen(accent, 2), Wedge(centre, pressed, deadZone, radius));

        if (_waiting is int waiting)
        {
            // Outline the waiting slice, and fill it from the dead zone outwards as the dwell time passes.
            double reach = deadZone + (radius - deadZone) * _progress;
            if (reach > deadZone + 0.5)
                dc.DrawGeometry(accent, null, Wedge(centre, waiting, deadZone, reach));
            dc.DrawGeometry(null, new Pen(accent, 4), Wedge(centre, waiting, deadZone, radius));
        }

        double width = 360.0 / SliceCount;
        var divider = new Pen(stroke, 2); // one for all the lines
        for (int i = 0; i < SliceCount; i++)
        {
            double angle = i * width - width / 2;
            dc.DrawLine(divider, At(centre, deadZone, angle), At(centre, radius, angle));
        }

        dc.DrawEllipse(null, new Pen(stroke, 2) { DashStyle = DashStyles.Dash }, centre, deadZone, deadZone);
    }

    // The ring piece of a slice between two distances from the centre.
    private Geometry Wedge(Point centre, int slice, double inner, double outer)
    {
        double width = 360.0 / SliceCount;
        double start = slice * width - width / 2, end = start + width;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(At(centre, inner, start), isFilled: true, isClosed: true);
            g.LineTo(At(centre, outer, start), true, false);
            g.ArcTo(At(centre, outer, end), new Size(outer, outer), 0, width > 180, SweepDirection.Clockwise, true, false);
            g.LineTo(At(centre, inner, end), true, false);
            g.ArcTo(At(centre, inner, start), new Size(inner, inner), 0, width > 180, SweepDirection.Counterclockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    // Text in the window's font and text size (shrunk if it wouldn't fit), centred on a point.
    private void DrawCentredText(DrawingContext dc, string text, Brush brush, Point centre, double maxWidth)
    {
        var typeface = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        double fontSize = TextElement.GetFontSize(this);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection, typeface, fontSize, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (formatted.Width > maxWidth && formatted.Width > 0) formatted.SetFontSize(fontSize * maxWidth / formatted.Width);
        dc.DrawText(formatted, new Point(centre.X - formatted.Width / 2, centre.Y - formatted.Height / 2));
    }

    // Point at `distance` from the centre, `degrees` clockwise from straight up.
    private static Point At(Point centre, double distance, double degrees)
    {
        double rad = degrees * Math.PI / 180;
        return new Point(centre.X + distance * Math.Sin(rad), centre.Y - distance * Math.Cos(rad));
    }

    private Brush ThemeBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
}
