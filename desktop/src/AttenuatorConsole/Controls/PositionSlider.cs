using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AttenuatorConsole.Controls;

public sealed record SliderMarker(double Value, Brush Brush);

/// <summary>
/// Vertical position slider: scale on the left, track with fill up to the current position,
/// dashed target line while moving, coloured preset markers on the right.
/// Drag (or click) chooses a value; releasing executes <see cref="CommitCommand"/> with the int value.
/// </summary>
public sealed class PositionSlider : FrameworkElement
{
    private const double Pad = 16;
    private bool _dragging;

    public static readonly DependencyProperty MinimumProperty = Reg(nameof(Minimum), 425.0);
    public static readonly DependencyProperty MaximumProperty = Reg(nameof(Maximum), 8000.0);
    public static readonly DependencyProperty PositionProperty = Reg(nameof(Position), double.NaN);
    public static readonly DependencyProperty TargetProperty = Reg(nameof(Target), double.NaN);
    public static readonly DependencyProperty MarkersProperty = Reg(nameof(Markers), (IEnumerable<SliderMarker>?)null);
    public static readonly DependencyProperty IsLockedProperty = Reg(nameof(IsLocked), false);
    public static readonly DependencyProperty DragValueProperty = DependencyProperty.Register(nameof(DragValue), typeof(double), typeof(PositionSlider),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty CommitCommandProperty = DependencyProperty.Register(nameof(CommitCommand), typeof(ICommand), typeof(PositionSlider));

    private static DependencyProperty Reg<T>(string name, T def) =>
        DependencyProperty.Register(name, typeof(T), typeof(PositionSlider), new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Position { get => (double)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public double Target { get => (double)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public IEnumerable<SliderMarker>? Markers { get => (IEnumerable<SliderMarker>?)GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }
    public bool IsLocked { get => (bool)GetValue(IsLockedProperty); set => SetValue(IsLockedProperty, value); }
    public double DragValue { get => (double)GetValue(DragValueProperty); set => SetValue(DragValueProperty, value); }
    public ICommand? CommitCommand { get => (ICommand?)GetValue(CommitCommandProperty); set => SetValue(CommitCommandProperty, value); }

    public PositionSlider()
    {
        Focusable = true;
        Cursor = Cursors.Hand;
        MinWidth = 96;
        MinHeight = 200;
    }

    private static Brush Res(string key, Brush fallback) => Application.Current?.TryFindResource(key) as Brush ?? fallback;

    private double TrackX => Math.Round(ActualWidth * 0.56);
    private double Top => Pad;
    private double Bottom => Math.Max(Pad + 1, ActualHeight - Pad);
    private double Range => Math.Max(1, Maximum - Minimum);

    private double YOf(double v) => Bottom - (Math.Clamp(v, Minimum, Maximum) - Minimum) / Range * (Bottom - Top);
    private double ValueOf(double y) => Math.Round(Minimum + (Bottom - Math.Clamp(y, Top, Bottom)) / (Bottom - Top) * Range);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, x = TrackX, top = Top, bot = Bottom;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var muted = Res("Muted", Brushes.Gray);
        var line = Res("Line", Brushes.DimGray);
        var text = Res("Text", Brushes.White);
        var blue = Res("Blue", Brushes.DodgerBlue);
        var amber = Res("Amber", Brushes.Orange);
        var field = Res("Field", Brushes.Black);
        var font = new Typeface(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); // hit-testable background
        double op = IsLocked ? 0.55 : 1.0;
        dc.PushOpacity(op);

        // scale
        double step = NiceStep(Range, Math.Max(2, (bot - top) / 48));
        var tickPen = new Pen(line, 1);
        for (double v = Math.Ceiling(Minimum / step) * step; v <= Maximum + 0.001; v += step)
        {
            double y = Math.Round(YOf(v)) + 0.5;
            dc.DrawLine(tickPen, new Point(x - 16, y), new Point(x - 8, y));
            var ft = new FormattedText(v.ToString("0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, font, 10.5, muted, dpi);
            dc.DrawText(ft, new Point(x - 20 - ft.Width, y - ft.Height / 2));
        }
        // minor ticks
        var minorPen = new Pen(line, 1) { DashStyle = DashStyles.Solid };
        for (double v = Math.Ceiling(Minimum / (step / 2)) * (step / 2); v <= Maximum; v += step)
        {
            double y = Math.Round(YOf(v)) + 0.5;
            dc.DrawLine(minorPen, new Point(x - 12, y), new Point(x - 8, y));
        }

        // track
        dc.DrawRoundedRectangle(field, new Pen(line, 1), new Rect(x - 5, top - 2, 10, bot - top + 4), 5, 5);
        if (!double.IsNaN(Position))
        {
            double yp = YOf(Position);
            var grad = new LinearGradientBrush(Color.FromRgb(0x1F, 0x6F, 0xC0), ((SolidColorBrush)blue).Color, 90);
            dc.DrawRoundedRectangle(grad, null, new Rect(x - 4, yp, 8, Math.Max(0, bot + 1 - yp)), 4, 4);
        }

        // preset markers (right side)
        if (Markers != null)
            foreach (var m in Markers)
            {
                double y = YOf(m.Value);
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x + 9, y), true, true);
                    c.LineTo(new Point(x + 19, y - 6), true, false);
                    c.LineTo(new Point(x + 19, y + 6), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(m.Brush, null, g);
                dc.DrawLine(new Pen(m.Brush, 2), new Point(x + 19, y), new Point(Math.Min(w - 2, x + 30), y));
            }

        // target line (moving)
        if (!double.IsNaN(Target))
        {
            double y = Math.Round(YOf(Target)) + 0.5;
            dc.DrawLine(new Pen(amber, 1.5) { DashStyle = new DashStyle([3, 2], 0) }, new Point(x - 18, y), new Point(x + 18, y));
        }

        // thumb: drag preview, else current position
        double tv = !double.IsNaN(DragValue) ? DragValue : Position;
        if (!double.IsNaN(tv))
        {
            double y = YOf(tv);
            var r = new Rect(x - 17, y - 7, 34, 14);
            dc.DrawRoundedRectangle(_dragging ? blue : text, new Pen(_dragging ? text : blue, 2), r, 4, 4);
            var grip = new Pen(_dragging ? text : line, 1);
            dc.DrawLine(grip, new Point(x - 6, y - 1.5), new Point(x + 6, y - 1.5));
            dc.DrawLine(grip, new Point(x - 6, y + 1.5), new Point(x + 6, y + 1.5));
        }
        dc.Pop();
    }

    private static double NiceStep(double range, double maxTicks)
    {
        double raw = range / maxTicks;
        double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        foreach (var m in new[] { 1.0, 2.0, 2.5, 5.0, 10.0 })
            if (raw <= m * mag) return m * mag;
        return 10 * mag;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (IsLocked) return;
        Focus();
        _dragging = CaptureMouse();
        DragValue = ValueOf(e.GetPosition(this).Y);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) DragValue = ValueOf(e.GetPosition(this).Y);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        var v = (int)ValueOf(e.GetPosition(this).Y);
        EndDrag();
        if (CommitCommand?.CanExecute(v) == true) CommitCommand.Execute(v);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _dragging) { EndDrag(); e.Handled = true; }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging) EndDrag();
    }

    private void EndDrag()
    {
        _dragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        DragValue = double.NaN;
        InvalidateVisual();
    }
}
