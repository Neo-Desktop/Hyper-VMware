using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using HyperVmware.Performance;

namespace HyperVmware.Views;

/// <summary>
/// Draws a <see cref="PerformanceGraph"/> as a line graph: a grid, the first series as a filled area
/// and the second series as a line. The newest value is at the right edge. The control draws again each time
/// <see cref="PerformanceGraph.Revision"/> changes.
/// </summary>
/// <remarks>
/// The control draws in <see cref="OnRender"/> with one <see cref="StreamGeometry"/> for each series, and keeps its pens.
/// This costs less than a Polyline with a bound point collection, because WPF does not make an element or a point list for each value.
/// The control listens with a weak event, so that a graph does not keep a closed tab alive.
/// </remarks>
public sealed class PerformanceGraphView : FrameworkElement
{
    /// <summary>The graph to draw.</summary>
    public static readonly DependencyProperty GraphProperty = DependencyProperty.Register(
        nameof(Graph),
        typeof(PerformanceGraph),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnGraphChanged));

    /// <summary>The color of the first series.</summary>
    public static readonly DependencyProperty PrimaryBrushProperty = DependencyProperty.Register(
        nameof(PrimaryBrush),
        typeof(Brush),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(Frozen(Color.FromRgb(0x00, 0x79, 0xB8)), FrameworkPropertyMetadataOptions.AffectsRender, OnBrushChanged));

    /// <summary>The color of the second series.</summary>
    public static readonly DependencyProperty SecondaryBrushProperty = DependencyProperty.Register(
        nameof(SecondaryBrush),
        typeof(Brush),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(Frozen(Color.FromRgb(0xE0, 0x7B, 0x00)), FrameworkPropertyMetadataOptions.AffectsRender, OnBrushChanged));

    /// <summary>The background of the graph. The palette key GraphBackgroundBrush gives the default.</summary>
    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
        nameof(Background),
        typeof(Brush),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The color of the horizontal grid lines. The palette key GraphGridBrush gives the default.</summary>
    public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
        nameof(GridBrush),
        typeof(Brush),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender, OnBrushChanged));

    /// <summary>The color of the edge. The palette key BorderBrush gives the default.</summary>
    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush),
        typeof(Brush),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender, OnBrushChanged));

    /// <summary>True to draw the background and the grid lines. A small graph in a list row looks better without them.</summary>
    public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
        nameof(ShowGrid),
        typeof(bool),
        typeof(PerformanceGraphView),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    private Pen? _primaryPen;
    private Brush? _primaryFill;
    private Pen? _secondaryPen;
    private Pen? _gridPen;
    private Pen? _borderPen;

    /// <summary>
    /// Makes the control. The background, grid and edge colors follow the active palette, so that they change with the Windows theme.
    /// </summary>
    public PerformanceGraphView()
    {
        SetResourceReference(BackgroundProperty, "GraphBackgroundBrush");
        SetResourceReference(GridBrushProperty, "GraphGridBrush");
        SetResourceReference(BorderBrushProperty, "BorderBrush");
    }

    /// <summary>The graph to draw.</summary>
    public PerformanceGraph? Graph
    {
        get => (PerformanceGraph?)GetValue(GraphProperty);
        set => SetValue(GraphProperty, value);
    }

    /// <summary>True to draw the background and the grid lines.</summary>
    public bool ShowGrid
    {
        get => (bool)GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    /// <summary>The color of the first series.</summary>
    public Brush PrimaryBrush
    {
        get => (Brush)GetValue(PrimaryBrushProperty);
        set => SetValue(PrimaryBrushProperty, value);
    }

    /// <summary>The color of the second series.</summary>
    public Brush SecondaryBrush
    {
        get => (Brush)GetValue(SecondaryBrushProperty);
        set => SetValue(SecondaryBrushProperty, value);
    }

    /// <summary>The background of the graph.</summary>
    public Brush Background
    {
        get => (Brush)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>The color of the horizontal grid lines.</summary>
    public Brush GridBrush
    {
        get => (Brush)GetValue(GridBrushProperty);
        set => SetValue(GridBrushProperty, value);
    }

    /// <summary>The color of the edge.</summary>
    public Brush BorderBrush
    {
        get => (Brush)GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    /// <summary>
    /// Draws the grid and the series.
    /// </summary>
    /// <param name="drawingContext">The drawing context.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 2 || h < 2)
        {
            return;
        }

        bool grid = ShowGrid;
        var bounds = new Rect(0.5, 0.5, w - 1, h - 1);
        if (grid)
        {
            drawingContext.DrawRectangle(Background, null, bounds);
            _gridPen ??= FrozenPen(GridBrush, 1);
            for (int i = 1; i < 4; i++)
            {
                double y = Math.Round(h * i / 4) + 0.5;
                drawingContext.DrawLine(_gridPen, new Point(1, y), new Point(w - 1, y));
            }
        }

        if (Graph is { } graph && graph.Maximum > 0)
        {
            _primaryPen ??= FrozenPen(PrimaryBrush, 1.5);
            _primaryFill ??= Translucent(PrimaryBrush);
            DrawSeries(drawingContext, graph.Primary, graph.Maximum, w, h, _primaryPen, _primaryFill);
            if (graph.Secondary is { } secondary)
            {
                _secondaryPen ??= FrozenPen(SecondaryBrush, 1.5);
                DrawSeries(drawingContext, secondary, graph.Maximum, w, h, _secondaryPen, null);
            }
        }

        if (grid)
        {
            _borderPen ??= FrozenPen(BorderBrush, 1);
            drawingContext.DrawRectangle(null, _borderPen, bounds);
        }
    }

    /// <summary>
    /// Draws one series. The newest value is at the right edge, and each value has the same horizontal step.
    /// </summary>
    /// <param name="dc">The drawing context.</param>
    /// <param name="history">The values.</param>
    /// <param name="maximum">The value at the top edge.</param>
    /// <param name="w">The width of the control.</param>
    /// <param name="h">The height of the control.</param>
    /// <param name="pen">The pen of the line.</param>
    /// <param name="fill">The brush of the area under the line. Null for a line only.</param>
    private static void DrawSeries(DrawingContext dc, PerformanceHistory history, double maximum, double w, double h, Pen pen, Brush? fill)
    {
        int count = history.Count;
        if (count < 2)
        {
            return;
        }

        double step = (w - 2) / (history.Capacity - 1);
        double left = 1 + ((history.Capacity - count) * step);
        double scale = (h - 2) / maximum;

        var line = new StreamGeometry();
        using (StreamGeometryContext ctx = line.Open())
        {
            ctx.BeginFigure(new Point(left, Y(history[0])), false, false);
            for (int i = 1; i < count; i++)
            {
                ctx.LineTo(new Point(left + (i * step), Y(history[i])), true, true);
            }
        }

        line.Freeze();

        if (fill is not null)
        {
            var area = new StreamGeometry();
            using (StreamGeometryContext ctx = area.Open())
            {
                ctx.BeginFigure(new Point(left, h - 1), true, true);
                for (int i = 0; i < count; i++)
                {
                    ctx.LineTo(new Point(left + (i * step), Y(history[i])), false, false);
                }

                ctx.LineTo(new Point(left + ((count - 1) * step), h - 1), false, false);
            }

            area.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        dc.DrawGeometry(null, pen, line);

        // Changes a value to a vertical position. A value above the scale stays at the top edge.
        double Y(double value) => h - 1 - (Math.Min(value, maximum) * scale);
    }

    /// <summary>
    /// Moves the weak change listener from the old graph to the new graph.
    /// </summary>
    /// <param name="d">The control.</param>
    /// <param name="e">The old and the new graph.</param>
    private static void OnGraphChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (PerformanceGraphView)d;
        if (e.OldValue is PerformanceGraph old)
        {
            PropertyChangedEventManager.RemoveHandler(old, view.OnGraphPropertyChanged, nameof(PerformanceGraph.Revision));
        }

        if (e.NewValue is PerformanceGraph graph)
        {
            PropertyChangedEventManager.AddHandler(graph, view.OnGraphPropertyChanged, nameof(PerformanceGraph.Revision));
        }
    }

    /// <summary>
    /// Forgets the kept pens and fill when a color changes, for example when the Windows theme changes.
    /// </summary>
    /// <param name="d">The control.</param>
    /// <param name="e">Not used.</param>
    private static void OnBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (PerformanceGraphView)d;
        view._primaryPen = null;
        view._primaryFill = null;
        view._secondaryPen = null;
        view._gridPen = null;
        view._borderPen = null;
    }

    /// <summary>
    /// Draws the control again when the values of the graph change.
    /// </summary>
    /// <param name="sender">The graph.</param>
    /// <param name="e">Not used.</param>
    private void OnGraphPropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    /// <summary>
    /// Makes a frozen solid brush.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns>The brush.</returns>
    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Makes a frozen pen.
    /// </summary>
    /// <param name="brush">The brush.</param>
    /// <param name="thickness">The line width.</param>
    /// <returns>The pen.</returns>
    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    /// <summary>
    /// Makes a frozen, partly transparent copy of a brush for the area under a line.
    /// </summary>
    /// <param name="brush">The brush.</param>
    /// <returns>The transparent brush.</returns>
    private static Brush Translucent(Brush brush)
    {
        Brush copy = brush.CloneCurrentValue();
        copy.Opacity = 0.18;
        copy.Freeze();
        return copy;
    }
}
