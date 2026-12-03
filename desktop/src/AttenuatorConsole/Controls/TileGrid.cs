using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AttenuatorConsole.Controls;

/// <summary>
/// Grid of equal tiles, <see cref="Columns"/> per row. Rows share the visible height
/// (of the enclosing ScrollViewer) but never get smaller than <see cref="MinRowHeight"/>;
/// beyond that the page scrolls vertically.
/// </summary>
public sealed class TileGrid : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(nameof(Columns), typeof(int), typeof(TileGrid),
        new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty MinRowHeightProperty = DependencyProperty.Register(nameof(MinRowHeight), typeof(double), typeof(TileGrid),
        new FrameworkPropertyMetadata(600.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(TileGrid),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int Columns { get => (int)GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public double MinRowHeight { get => (double)GetValue(MinRowHeightProperty); set => SetValue(MinRowHeightProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    private ScrollViewer? _sv;

    public TileGrid()
    {
        Loaded += (_, _) =>
        {
            _sv = FindScroller();
            if (_sv != null) _sv.SizeChanged += (_, _) => InvalidateMeasure();
            InvalidateMeasure();
        };
    }

    private ScrollViewer? FindScroller()
    {
        DependencyObject? p = this;
        while (p != null && p is not ScrollViewer) p = VisualTreeHelper.GetParent(p);
        return p as ScrollViewer;
    }

    private (int cols, int rows, double cw, double rh) Geometry(Size available)
    {
        int n = InternalChildren.Count;
        int cols = Math.Max(1, Columns);
        int rows = Math.Max(1, (n + cols - 1) / cols);
        double width = double.IsInfinity(available.Width) ? 1200 : available.Width;
        double viewH = !double.IsInfinity(available.Height) ? available.Height
            : _sv != null && _sv.ViewportHeight > 0 ? _sv.ViewportHeight : 800;
        double cw = Math.Max(0, (width - Gap * (cols - 1)) / cols);
        double rh = Math.Max(MinRowHeight, (viewH - Gap * (rows - 1)) / rows);
        return (cols, rows, cw, rh);
    }

    protected override Size MeasureOverride(Size available)
    {
        var (cols, rows, cw, rh) = Geometry(available);
        foreach (UIElement c in InternalChildren) c.Measure(new Size(cw, rh));
        double width = double.IsInfinity(available.Width) ? cw * cols + Gap * (cols - 1) : available.Width;
        return new Size(width, rows * rh + Gap * (rows - 1));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (cols, _, cw, rh) = Geometry(new Size(final.Width, double.PositiveInfinity));
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            int r = i / cols, c = i % cols;
            InternalChildren[i].Arrange(new Rect(c * (cw + Gap), r * (rh + Gap), cw, rh));
        }
        return final;
    }
}
