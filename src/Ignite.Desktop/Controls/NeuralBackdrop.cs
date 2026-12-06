using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Ignite.Desktop.Controls;

/// <summary>The network is a fixed wire mesh. Five highlights travel along its edges.</summary>
public sealed class NeuralBackdrop : Control
{
    private const int Columns = 28, Rows = 9;
    private readonly Point[,] points = new Point[Columns, Rows];
    private readonly List<(StreamGeometry Lines, Pen Stroke)> layers = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch clock = new();
    public static readonly StyledProperty<Color> NearWireColorProperty =
        AvaloniaProperty.Register<NeuralBackdrop, Color>(nameof(NearWireColor));
    public static readonly StyledProperty<Color> FarWireColorProperty =
        AvaloniaProperty.Register<NeuralBackdrop, Color>(nameof(FarWireColor));
    public static readonly StyledProperty<IBrush?> HighlightProperty =
        AvaloniaProperty.Register<NeuralBackdrop, IBrush?>(nameof(Highlight));
    public static readonly StyledProperty<IBrush?> HaloProperty =
        AvaloniaProperty.Register<NeuralBackdrop, IBrush?>(nameof(Halo));

    public Color NearWireColor { get => GetValue(NearWireColorProperty); set => SetValue(NearWireColorProperty, value); }
    public Color FarWireColor { get => GetValue(FarWireColorProperty); set => SetValue(FarWireColorProperty, value); }
    public IBrush? Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }
    public IBrush? Halo { get => GetValue(HaloProperty); set => SetValue(HaloProperty, value); }
    private double meshWidth = -1;

    static NeuralBackdrop() =>
        AffectsRender<NeuralBackdrop>(NearWireColorProperty, FarWireColorProperty, HighlightProperty, HaloProperty);

    public NeuralBackdrop()
    {
        ClipToBounds = true;
        timer.Tick += (_, _) => InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NearWireColorProperty || change.Property == FarWireColorProperty)
            meshWidth = -1;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        clock.Start();
        timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        timer.Stop();
        clock.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private Point Project(double width, int column, int row)
    {
        double u = column / 27d, v = row / 8d;
        var x = width * (.285 + .83 * u + .055 * Math.Sin(4.5 * u + 2.2 * v) + .057 * v);
        var y = 53 + 94 * Math.Sin(5.8 * u - .85) + v * (66 + 48 * Math.Cos(4.2 * u))
            - 27 * Math.Sin(3 * v + 6 * u) - (width < 650 ? 30 : 0);
        return new Point(x, y);
    }

    private void UpdateMesh(double width)
    {
        meshWidth = width;
        layers.Clear();
        for (var c = 0; c < Columns; c++)
            for (var r = 0; r < Rows; r++)
                points[c,r] = Project(width, c, r);

        for (var c = 0; c < Columns; c++)
        {
            var visibility = Math.Min(1, Math.Min(c / 6d, (Columns - c) / 3d));
            var color = c < 12 ? NearWireColor : FarWireColor;
            var wire = new StreamGeometry();
            using (var path = wire.Open())
            {
                for (var r = 0; r < Rows; r++)
                {
                    var point = points[c,r];
                    if (c + 1 < Columns) AddLine(path, point, points[c+1,r]);
                    if (r + 1 < Rows) AddLine(path, point, points[c,r+1]);
                    if (c + 1 < Columns && r + 1 < Rows && (c + r) % 3 == 0)
                        AddLine(path, point, points[c+1,r+1]);
                }
            }
            var pen = new Pen(new SolidColorBrush(color, .33 * visibility), .8);
            layers.Add((wire,pen));
            var nodes = new StreamGeometry();
            using (var path = nodes.Open())
            {
                for (var r = 0; r < Rows; r++)
                {
                    var p = points[c,r];
                    if ((c + r) % 3 == 0)
                        AddLine(path, new Point(p.X - .9,p.Y), new Point(p.X + .9,p.Y));
                }
            }
            layers.Add((nodes,new Pen(new SolidColorBrush(color, .8 * visibility), 1.65)));
        }
    }

    private static void AddLine(StreamGeometryContext path, Point a, Point b)
    {
        path.BeginFigure(a, false);
        path.LineTo(b);
        path.EndFigure(false);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Math.Abs(meshWidth - Bounds.Width) > .1) UpdateMesh(Bounds.Width);
        foreach (var layer in layers) context.DrawGeometry(null, layer.Stroke, layer.Lines);

        for (var r = 0; r < Rows; r += 2)
        {
            var t = (1.4 + clock.Elapsed.TotalSeconds * .85 + r * 4.1) % (Columns - 1);
            var column = (int)t;
            var p = points[column,r] + (points[column+1,r] - points[column,r]) * (t - column);
            context.DrawEllipse(Halo,null,p,3.6,3.6);
            context.DrawEllipse(Highlight,null,p,1.7,1.7);
        }
    }
}
