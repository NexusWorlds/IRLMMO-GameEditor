using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace IRLMMO.GameEditor;

internal sealed record CanvasCard(string Key, string Kind, string Title, string Text, string Color,
    bool HasInput = true, bool HasOutput = true, string Badge = "", int? Column = null);
internal sealed record CanvasLink(string From, string To);

internal sealed class GraphSurface : Grid
{
    private static readonly DoubleCollection ReturnLine = new([4.0, 3.0]);
    private const double CardWidth = 218;
    private const double CardHeight = 106;
    private const double ColumnGap = 65;
    private const double RowGap = 34;
    private const double MinimumZoom = .25;
    private const double MaximumZoom = 1.8;
    private readonly Canvas plane = new();
    private readonly Grid viewport;
    private readonly TextBlock scaleLabel;
    private readonly TextBlock message;
    private readonly MatrixTransform camera = new();
    private readonly Dictionary<string, GraphPosition> layout;
    private readonly Action layoutChanged;
    private readonly Dictionary<string, CardVisual> visuals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Point> positions = new(StringComparer.Ordinal);
    private readonly List<(CanvasLink Link, Path Curve)> curves = [];
    private IReadOnlyList<CanvasCard> cards = [];
    private IReadOnlyList<CanvasLink> links = [];
    private CanvasCard? selected;
    private string? pendingLink;
    private Path? linkPreview;
    private string? draggingCard;
    private Point press;
    private Point origin;
    private bool moved;
    private bool panning;
    private bool fitOnLoad = true;
    private double zoom = 1;
    private Vector offset = new(30, 26);

    public event Action<string?>? SelectionChanged;
    public event Func<string, string, string?>? LinkRequested;
    public event Action<string>? DeleteRequested;
    public IReadOnlyList<CanvasCard> Cards => cards;
    public IReadOnlyList<CanvasLink> Links => links;
    public string? SelectedKey => selected?.Key;

    public GraphSurface(Dictionary<string, GraphPosition> layout, Action layoutChanged)
    {
        this.layout = layout;
        this.layoutChanged = layoutChanged;
        viewport = new Grid { Background = CreateGrid(), ClipToBounds = true, Focusable = true };
        AutomationProperties.SetName(viewport, "Graph canvas");
        viewport.Children.Add(plane);
        plane.RenderTransform = camera;
        Children.Add(viewport);

        message = new TextBlock { Foreground = ColorBrush("#BDCADB"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 2) };
        var bar = new DockPanel { LastChildFill = true };
        var viewControls = new StackPanel { Orientation = Orientation.Horizontal };
        viewControls.Children.Add(Control("−", () => ZoomAt(Center(), 1 / 1.2), "Zoom out"));
        scaleLabel = new TextBlock { Text = "100%", Width = 46, Foreground = ColorBrush("#DFE8F2"), TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        viewControls.Children.Add(scaleLabel);
        viewControls.Children.Add(Control("+", () => ZoomAt(Center(), 1.2), "Zoom in"));
        viewControls.Children.Add(Control("Fit", Fit, "Fit all bubbles"));
        viewControls.Children.Add(Control("Tidy", Tidy, "Automatically arrange bubbles"));
        DockPanel.SetDock(viewControls, Dock.Right);
        bar.Children.Add(viewControls);
        bar.Children.Add(message);
        Children.Add(new Border
        {
            Child = bar, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            BorderBrush = ColorBrush("#334357"), Background = ColorBrush("#F1162434"),
            Padding = new Thickness(10, 5, 6, 5), Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom
        });

        viewport.MouseLeftButtonDown += BeginBackgroundPan;
        viewport.MouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
                BeginPan(e);
        };
        viewport.PreviewMouseMove += PointerMoved;
        viewport.PreviewMouseUp += EndPointer;
        viewport.LostMouseCapture += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, viewport))
                EndDrag();
        };
        viewport.PreviewMouseWheel += (_, e) =>
        {
            ZoomAt(e.GetPosition(viewport), Math.Pow(1.14, e.Delta / 120.0));
            e.Handled = true;
        };
        viewport.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                CancelLink();
            if (e.Key == Key.Delete && selected is not null)
                DeleteRequested?.Invoke(selected.Key);
        };
        viewport.SizeChanged += (_, _) =>
        {
            if (!fitOnLoad || viewport.ActualWidth < 50 || viewport.ActualHeight < 50)
                return;

            fitOnLoad = false;
            OpenView();
        };
        SetMessage("Drag bubbles to arrange them. Drag from an output dot to connect.");
        UpdateCamera();
    }

    public void SetContent(IReadOnlyList<CanvasCard> items, IReadOnlyList<CanvasLink> connections)
    {
        cards = items;
        links = connections;
        selected = cards.FirstOrDefault(item => item.Key == selected?.Key);
        var keys = cards.Select(card => card.Key).ToHashSet(StringComparer.Ordinal);
        if (pendingLink is not null && !keys.Contains(pendingLink))
            CancelLink();
        foreach (var key in positions.Keys.Where(key => !keys.Contains(key)).ToList())
            positions.Remove(key);

        if (layout.Count == 0 && cards.Count > 0 && cards[0].Column is not null)
            positions.Clear();

        var suggested = AutoPositions();
        foreach (var card in cards)
        {
            if (!positions.ContainsKey(card.Key))
            {
                var point = layout.TryGetValue(card.Key, out var saved)
                    ? new Point(saved.X, saved.Y)
                    : AvailablePosition(suggested[card.Key]);
                positions[card.Key] = point;
            }
        }
        Draw();
    }

    public void Select(string? key)
    {
        var value = cards.FirstOrDefault(card => card.Key == key);
        if (value?.Key == selected?.Key)
            return;

        selected = value;
        Highlight();
        SelectionChanged?.Invoke(selected?.Key);
    }

    public void FocusCard(string key)
    {
        if (!positions.TryGetValue(key, out var position))
            return;

        if (fitOnLoad)
            return;

        var point = ToScreen(position);
        if (point.X < 10 || point.Y < 10 || point.X + CardWidth * zoom > viewport.ActualWidth - 10 ||
            point.Y + CardHeight * zoom > viewport.ActualHeight - 55)
        {
            offset = new Vector(viewport.ActualWidth * .38 - position.X * zoom,
                viewport.ActualHeight * .34 - position.Y * zoom);
            UpdateCamera();
        }
    }

    public bool TryLink(string from, string to)
    {
        if (from == to || !cards.Any(card => card.Key == from && card.HasOutput) ||
            !cards.Any(card => card.Key == to && card.HasInput))
        {
            SetMessage("Choose a different bubble with an input dot.");
            return false;
        }

        var reason = LinkRequested?.Invoke(from, to);
        if (reason is not null)
        {
            SetMessage(reason);
            return false;
        }

        CancelLink();
        SetMessage("Bubbles connected.");
        return true;
    }

    public void SetMessage(string text) => message.Text = text;

    public void MoveCard(string key, double x, double y)
    {
        if (!positions.ContainsKey(key))
            return;

        positions[key] = new Point(Math.Clamp(x, -100000, 100000), Math.Clamp(y, -100000, 100000));
        if (visuals.TryGetValue(key, out var visual))
            Place(visual);
        UpdateCurves();
        SavePositions();
    }

    public void Fit()
    {
        if (positions.Count == 0 || viewport.ActualWidth < 50 || viewport.ActualHeight < 75)
            return;

        var left = positions.Values.Min(point => point.X);
        var top = positions.Values.Min(point => point.Y);
        var width = positions.Values.Max(point => point.X) + CardWidth - left;
        var height = positions.Values.Max(point => point.Y) + CardHeight - top;
        var safeWidth = Math.Max(100, viewport.ActualWidth - 54);
        var safeHeight = Math.Max(100, viewport.ActualHeight - 90);
        zoom = Math.Clamp(Math.Min(safeWidth / width, safeHeight / height), MinimumZoom, 1.05);
        offset = new Vector(27 + (safeWidth - width * zoom) / 2 - left * zoom,
            22 + (safeHeight - height * zoom) / 2 - top * zoom);
        UpdateCamera();
    }

    private void OpenView()
    {
        if (cards.Count == 0)
            return;

        if (cards[0].Column is not null || cards.Count < 6)
        {
            Fit();
            return;
        }

        var start = positions[cards[0].Key];
        zoom = Math.Clamp((viewport.ActualWidth - 42) / (CardWidth * 3 + ColumnGap * 2), .58, 1.02);
        offset = new Vector(20 - start.X * zoom, 28 - Math.Max(0, start.Y - 20) * zoom);
        UpdateCamera();
    }

    private void Tidy()
    {
        if (cards.Count == 0)
            return;
        positions.Clear();
        foreach (var entry in AutoPositions())
            positions[entry.Key] = entry.Value;
        SavePositions();
        Draw();
        Fit();
    }

    private Dictionary<string, Point> AutoPositions()
    {
        if (cards.Count == 0)
            return [];
        if (cards[0].Column is not null)
        {
            return cards.GroupBy(card => card.Column ?? 0)
                .SelectMany(column => column.Select((card, index) =>
                    (card.Key, new Point(column.Key * (CardWidth + 42), index * (CardHeight + RowGap)))))
                .ToDictionary(entry => entry.Key, entry => entry.Item2);
        }

        var result = new Dictionary<string, Point>(StringComparer.Ordinal);
        var outgoing = links.ToLookup(link => link.From, link => link.To);
        int nextRow = 0;
        foreach (var root in cards)
        {
            if (result.ContainsKey(root.Key))
                continue;

            var layerRows = new Dictionary<int, int>();
            var queue = new Queue<(string Key, int Depth)>();
            var seen = new HashSet<string>(StringComparer.Ordinal) { root.Key };
            queue.Enqueue((root.Key, 0));
            while (queue.TryDequeue(out var entry))
            {
                var row = layerRows.GetValueOrDefault(entry.Depth);
                layerRows[entry.Depth] = row + 1;
                result[entry.Key] = new Point(entry.Depth * (CardWidth + ColumnGap),
                    (nextRow + row) * (CardHeight + RowGap));
                foreach (var target in outgoing[entry.Key])
                {
                    if (!result.ContainsKey(target) && seen.Add(target))
                        queue.Enqueue((target, entry.Depth + 1));
                }
            }

            nextRow += layerRows.Values.Max();
        }

        return result;
    }

    private Point AvailablePosition(Point point)
    {
        while (positions.Values.Any(existing => Math.Abs(existing.X - point.X) < CardWidth + 12 &&
                                               Math.Abs(existing.Y - point.Y) < CardHeight + 8))
            point.Y += CardHeight + RowGap;
        return point;
    }

    private void SavePositions()
    {
        layout.Clear();
        foreach (var entry in positions)
            layout[entry.Key] = new GraphPosition(entry.Value.X, entry.Value.Y);
        layoutChanged();
    }

    private void Draw()
    {
        plane.Children.Clear();
        visuals.Clear();
        curves.Clear();
        foreach (var link in links)
        {
            if (!positions.ContainsKey(link.From) || !positions.ContainsKey(link.To))
                continue;
            var curve = new Path { StrokeThickness = 2.2, IsHitTestVisible = false, Opacity = .74 };
            curves.Add((link, curve));
            plane.Children.Add(curve);
        }

        foreach (var card in cards)
        {
            var accent = ColorBrush(card.Color);
            var border = new Border
            {
                Width = CardWidth, Height = CardHeight, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5),
                Background = ColorBrush("#192637"), Cursor = Cursors.Hand
            };
            var content = new Grid { Margin = new Thickness(12, 8, 12, 8) };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition());
            var header = new DockPanel { LastChildFill = true };
            if (card.Badge.Length > 0)
            {
                var badge = new Border
                {
                    Background = ColorBrush("#303A39"), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1),
                    Child = new TextBlock { Text = card.Badge, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = ColorBrush("#F4D28A") }
                };
                DockPanel.SetDock(badge, Dock.Right);
                header.Children.Add(badge);
            }
            header.Children.Add(new TextBlock { Text = card.Kind, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = accent });
            content.Children.Add(header);

            var title = new TextBlock
            {
                Text = card.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = ColorBrush("#F2F7FB"),
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 2)
            };
            Grid.SetRow(title, 1);
            content.Children.Add(title);
            var body = new TextBlock
            {
                Text = card.Text, FontSize = 12.5, Foreground = ColorBrush("#BCCDE0"), TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 16
            };
            Grid.SetRow(body, 2);
            content.Children.Add(body);
            border.Child = content;

            var frame = new Canvas { Width = CardWidth, Height = CardHeight };
            frame.Children.Add(border);
            AttachCardEvents(border, card);
            if (card.HasInput)
                frame.Children.Add(Port(card, false));
            if (card.HasOutput)
                frame.Children.Add(Port(card, true));
            var visual = new CardVisual(card, frame, border);
            visuals.Add(card.Key, visual);
            plane.Children.Add(frame);
            Place(visual);
        }

        linkPreview = new Path
        {
            Stroke = ColorBrush("#F4D28A"), StrokeThickness = 2.5, StrokeDashArray = new DoubleCollection { 4, 2 },
            IsHitTestVisible = false, Visibility = Visibility.Collapsed
        };
        plane.Children.Add(linkPreview);
        UpdateCurves();
        Highlight();
    }

    private void AttachCardEvents(Border border, CanvasCard card)
    {
        AutomationProperties.SetName(border, card.Kind + " " + card.Title);
        border.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            viewport.Focus();
            if (pendingLink is not null)
            {
                if (TryLink(pendingLink, card.Key) && cards.Any(item => item.Key == card.Key))
                    Select(card.Key);
                return;
            }

            Select(card.Key);
            draggingCard = card.Key;
            press = e.GetPosition(viewport);
            origin = positions[card.Key];
            moved = false;
            viewport.CaptureMouse();
        };
    }

    private FrameworkElement Port(CanvasCard card, bool output)
    {
        var port = new Grid { Width = 23, Height = 25, Background = Brushes.Transparent, Cursor = Cursors.Cross };
        var dot = new Ellipse
        {
            Width = 11, Height = 11, Fill = ColorBrush(card.Color), Stroke = ColorBrush("#122134"), StrokeThickness = 2
        };
        port.Children.Add(dot);
        Canvas.SetLeft(port, (output ? CardWidth : 0) - port.Width / 2);
        Canvas.SetTop(port, (CardHeight - port.Height) / 2);
        port.ToolTip = output ? "Drag or click to connect this bubble" : "Drop a connection here";
        port.MouseEnter += (_, _) => dot.Stroke = Brushes.White;
        port.MouseLeave += (_, _) => dot.Stroke = ColorBrush("#122134");
        port.MouseLeftButtonDown += (_, e) =>
        {
            viewport.Focus();
            e.Handled = true;
            if (output)
            {
                Select(card.Key);
                pendingLink = card.Key;
                press = e.GetPosition(viewport);
                moved = false;
                viewport.CaptureMouse();
                PointLink(press);
                SetMessage("Drop on a bubble or click its input dot.");
            }
            else if (pendingLink is not null)
            {
                if (TryLink(pendingLink, card.Key) && cards.Any(item => item.Key == card.Key))
                    Select(card.Key);
            }
            else
                Select(card.Key);
        };
        return port;
    }

    private void Place(CardVisual visual)
    {
        var position = positions[visual.Card.Key];
        Canvas.SetLeft(visual.Frame, position.X);
        Canvas.SetTop(visual.Frame, position.Y);
    }

    private void Highlight()
    {
        foreach (var entry in visuals.Values)
        {
            var active = selected?.Key == entry.Card.Key;
            entry.Border.BorderBrush = ColorBrush(active ? entry.Card.Color : "#42566B");
            entry.Border.Background = ColorBrush(active ? "#24334A" : "#192637");
            Panel.SetZIndex(entry.Frame, active ? 2 : 1);
        }
        if (linkPreview is not null)
            Panel.SetZIndex(linkPreview, 3);
        UpdateCurves();
    }

    private void UpdateCurves()
    {
        foreach (var entry in curves)
        {
            var from = Output(entry.Link.From);
            var to = Input(entry.Link.To);
            var returning = to.X < from.X - CardWidth;
            var active = selected?.Key == entry.Link.From || selected?.Key == entry.Link.To;
            entry.Curve.Data = Curve(from, to);
            entry.Curve.Stroke = ColorBrush(visuals[entry.Link.From].Card.Color);
            entry.Curve.StrokeDashArray = returning ? ReturnLine : null;
            entry.Curve.Opacity = returning ? (active ? .60 : .32) : (active ? 1 : .78);
        }
    }

    private Point Input(string key) => positions[key] + new Vector(0, CardHeight / 2);
    private Point Output(string key) => Input(key) + new Vector(CardWidth, 0);
    private static Geometry Curve(Point start, Point end)
    {
        var bend = Math.Clamp(Math.Abs(end.X - start.X) * .46, 45, 165);
        var figure = new PathFigure { StartPoint = start };
        figure.Segments.Add(new BezierSegment(start + new Vector(bend, 0), end - new Vector(bend, 0), end, true));
        return new PathGeometry([figure]);
    }

    private void BeginBackgroundPan(object sender, MouseButtonEventArgs e)
    {
        if (pendingLink is not null)
        {
            CancelLink();
            return;
        }

        BeginPan(e);
    }

    private void BeginPan(MouseButtonEventArgs e)
    {
        e.Handled = true;
        viewport.Focus();
        panning = true;
        moved = false;
        press = e.GetPosition(viewport);
        origin = (Point)offset;
        viewport.Cursor = Cursors.SizeAll;
        viewport.CaptureMouse();
    }

    private void PointerMoved(object sender, MouseEventArgs e)
    {
        var pointer = e.GetPosition(viewport);
        var delta = pointer - press;
        moved = moved || delta.Length > 5;

        if (panning)
        {
            offset = (Vector)(origin + delta);
            UpdateCamera();
        }
        else if (draggingCard is not null && moved)
        {
            positions[draggingCard] = origin + delta / zoom;
            Place(visuals[draggingCard]);
            UpdateCurves();
        }
        else if (pendingLink is not null)
            PointLink(pointer);
    }

    private void EndPointer(object sender, MouseButtonEventArgs e)
    {
        if (!viewport.IsMouseCaptured || e.ChangedButton is not (MouseButton.Left or MouseButton.Middle))
            return;

        var pointer = e.GetPosition(viewport);
        if (pendingLink is { } start && moved)
        {
            var worldPoint = ToWorld(pointer);
            var target = cards.LastOrDefault(card =>
                 card.HasInput && card.Key != start && HitBounds(card.Key).Contains(worldPoint));
            if (target is not null && TryLink(start, target.Key) && cards.Any(item => item.Key == target.Key))
                Select(target.Key);
            else if (target is null)
                SetMessage("Click a target bubble to finish, or press Esc.");
        }

        EndDrag();
        viewport.ReleaseMouseCapture();
        e.Handled = true;
    }

    private Rect HitBounds(string key)
    {
        var bounds = new Rect(positions[key], new Size(CardWidth, CardHeight));
        bounds.Inflate(12, 5);
        return bounds;
    }

    private void EndDrag()
    {
        if (draggingCard is not null && moved)
            SavePositions();
        draggingCard = null;
        panning = false;
        moved = false;
        viewport.ClearValue(CursorProperty);
    }

    private void PointLink(Point pointer)
    {
        if (pendingLink is null || linkPreview is null)
            return;
        linkPreview.Visibility = Visibility.Visible;
        linkPreview.Data = Curve(Output(pendingLink), ToWorld(pointer));
    }

    private void CancelLink()
    {
        pendingLink = null;
        if (linkPreview is not null)
            linkPreview.Visibility = Visibility.Collapsed;
        SetMessage("Drag bubbles to arrange them. Drag from an output dot to connect.");
    }

    private void ZoomAt(Point point, double multiplier)
    {
        var original = ToWorld(point);
        zoom = Math.Clamp(zoom * multiplier, MinimumZoom, MaximumZoom);
        offset = (Vector)point - (Vector)original * zoom;
        UpdateCamera();
    }

    private Point Center() => new(viewport.ActualWidth / 2, viewport.ActualHeight / 2);
    private Point ToWorld(Point point) => (Point)(((Vector)point - offset) / zoom);
    private Point ToScreen(Point point) => (Point)((Vector)point * zoom + offset);

    private void UpdateCamera()
    {
        camera.Matrix = new Matrix(zoom, 0, 0, zoom, offset.X, offset.Y);
        scaleLabel.Text = $"{zoom:P0}";
    }

    internal static Button Control(string text, Action action, string? tip = null)
    {
        var button = new Button
        {
            Content = text, ToolTip = tip, Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 5, 0), MinHeight = 29
        };
        button.SetResourceReference(StyleProperty, "GraphButton");
        AutomationProperties.SetName(button, tip ?? text);
        button.Click += (_, _) => action();
        return button;
    }

    internal static SolidColorBrush ColorBrush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    private static DrawingBrush CreateGrid()
    {
        var layer = new DrawingGroup();
        layer.Children.Add(new GeometryDrawing(ColorBrush("#101A28"), null, new RectangleGeometry(new Rect(0, 0, 22, 22))));
        layer.Children.Add(new GeometryDrawing(ColorBrush("#34495F"), null, new EllipseGeometry(new Point(1, 1), .85, .85)));
        var brush = new DrawingBrush(layer)
        {
            Viewport = new Rect(0, 0, 22, 22), ViewportUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile, Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }

    private sealed record CardVisual(CanvasCard Card, Canvas Frame, Border Border);
}
