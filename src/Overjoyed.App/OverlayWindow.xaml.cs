using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Overjoyed.Core;

namespace Overjoyed.App;

/// <summary>The on-screen dial. Feeds the pointer position into DialInput and draws the highlight.</summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000; // clicking us does not steal focus from the game
    private const long WsExToolWindow = 0x00000080; // keep us out of Alt+Tab

    private readonly DialInput _input;

    public OverlayWindow(DialInput input)
    {
        InitializeComponent();
        _input = input;
        Dial.SliceCount = input.SliceCount;
        Dial.DeadZone = input.DeadZone;

        Dial.MouseMove += OnPointerMoved;
        Dial.MouseLeave += OnPointerLeft;

        // Bottom-right corner by default. TODO: let the user move and resize it, and remember where.
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 24;
            Top = area.Bottom - Height - 24;
        };
    }

    public void Redraw() => Dial.InvalidateVisual();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = (long)GetWindowLongPtr(hwnd, GwlExStyle);
        SetWindowLongPtr(hwnd, GwlExStyle, (nint)(style | WsExNoActivate | WsExToolWindow));
    }

    private void OnPointerMoved(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(Dial);
        _input.PointerMoved(p.X - Dial.ActualWidth / 2, p.Y - Dial.ActualHeight / 2);
        Dial.Highlight(_input.CurrentSlice);
    }

    private void OnPointerLeft(object sender, MouseEventArgs e)
    {
        _input.PointerLeft();
        Dial.Highlight(null);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hWnd, int index, nint value);
}

/// <summary>Draws the dial: outer ring, slice dividers, dead zone, and the active slice.</summary>
public sealed class DialView : FrameworkElement
{
    private int? _highlight;

    public int SliceCount { get; set; } = 4;
    public double DeadZone { get; set; } = 40;

    public void Highlight(int? slice)
    {
        if (slice == _highlight) return;
        _highlight = slice;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var fill = ThemeBrush("OverlayFillBrush", Brushes.Black);
        var stroke = ThemeBrush("OverlayStrokeBrush", Brushes.White);
        var accent = ThemeBrush("AccentBrush", Brushes.DeepSkyBlue);

        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = Math.Min(ActualWidth, ActualHeight) / 2 - 4;
        double width = 360.0 / SliceCount;

        // The filled circle also makes the whole dial "hit-testable" (fully transparent pixels get no mouse events).
        dc.DrawEllipse(fill, new Pen(stroke, 3), centre, radius, radius);

        if (_highlight is int slice)
        {
            double start = slice * width - width / 2, end = start + width;
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(At(centre, DeadZone, start), isFilled: true, isClosed: true);
                g.LineTo(At(centre, radius, start), true, false);
                g.ArcTo(At(centre, radius, end), new Size(radius, radius), 0, width > 180, SweepDirection.Clockwise, true, false);
                g.LineTo(At(centre, DeadZone, end), true, false);
                g.ArcTo(At(centre, DeadZone, start), new Size(DeadZone, DeadZone), 0, width > 180, SweepDirection.Counterclockwise, true, false);
            }
            dc.DrawGeometry(accent, new Pen(accent, 2), geometry);
        }

        for (int i = 0; i < SliceCount; i++)
        {
            double angle = i * width - width / 2;
            dc.DrawLine(new Pen(stroke, 2), At(centre, DeadZone, angle), At(centre, radius, angle));
        }

        dc.DrawEllipse(null, new Pen(stroke, 2) { DashStyle = DashStyles.Dash }, centre, DeadZone, DeadZone);
    }

    // Point at `distance` from the centre, `degrees` clockwise from straight up.
    private static Point At(Point centre, double distance, double degrees)
    {
        double rad = degrees * Math.PI / 180;
        return new Point(centre.X + distance * Math.Sin(rad), centre.Y - distance * Math.Cos(rad));
    }

    private Brush ThemeBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
}
