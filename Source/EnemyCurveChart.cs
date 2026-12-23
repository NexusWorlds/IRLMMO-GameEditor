using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed class EnemyCurveChart : FrameworkElement
{
    private static readonly Pen Axis = new(Brushes.SlateGray, 1);
    private static readonly Pen GridLine = new(Brushes.LightSlateGray, 0.35);
    private static readonly Pen BaseLine = new(Brushes.SlateGray, 1.5);
    private static readonly Pen EffectiveLine = new(Brushes.Teal, 2.5);
    private (int Level, decimal Base, decimal Effective)[] points = [];
    private int selectedLevel;
    private bool percentage;

    internal event Action<int>? LevelSelected;

    internal void Show((int Level, decimal Base, decimal Effective)[] samples, int level, bool percentage = false)
    {
        points = samples;
        selectedLevel = level;
        this.percentage = percentage;
        InvalidateVisual();
    }

    private (Rect Plot, double Maximum, FormattedText[] Labels) GetAxis()
    {
        var highest = points.Select(row => (double)Math.Max(row.Base, row.Effective)).DefaultIfEmpty(0d).Max();
        var units = percentage ? 100d : 1d;
        var step = Math.Max(1d, Math.Ceiling(highest * units / 4d)) / units;
        var labels = Enumerable.Range(0, 5).Select(tick => Format((step * tick)
            .ToString(percentage ? "P0" : "N0", CultureInfo.CurrentCulture))).ToArray();
        var left = Math.Max(32, labels.Max(label => label.Width) + 12);
        return (new Rect(left, 12, Math.Max(1, ActualWidth - left - 12), Math.Max(1, ActualHeight - 38)), step * 4, labels);
    }

    private FormattedText Format(string text) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 10, Brushes.DarkSlateGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var location = e.GetPosition(this);
        var (plot, _, _) = GetAxis();
        if (plot.Contains(location))
        {
            var progress = (location.X - plot.Left) / plot.Width;
            LevelSelected?.Invoke(Math.Clamp(1 + (int)Math.Round(progress * (EnemyScaling.GrowthAnchorLevel - 1)),
                1, EnemyScaling.GrowthAnchorLevel));
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize));
        var (plot, max, labels) = GetAxis();
        double X(int level) => plot.Left + (level - 1) / (EnemyScaling.GrowthAnchorLevel - 1d) * plot.Width;
        double Y(decimal value) => plot.Bottom - (double)value / max * plot.Height;

        for (var tick = 0; tick <= 4; tick++)
        {
            var y = plot.Bottom - plot.Height * tick / 4;
            dc.DrawLine(GridLine, new Point(plot.Left, y), new Point(plot.Right, y));
            dc.DrawText(labels[tick], new Point(plot.Left - labels[tick].Width - 7, y - 7));
        }

        foreach (var level in new[] { 1, 10, 20, 30, 40, 50 })
            dc.DrawText(Format(level.ToString()), new Point(X(level) - 6, plot.Bottom + 5));
        dc.DrawLine(Axis, plot.TopLeft, plot.BottomLeft);
        dc.DrawLine(Axis, plot.BottomLeft, plot.BottomRight);
        if (selectedLevel is >= 1 and <= EnemyScaling.GrowthAnchorLevel)
            dc.DrawLine(Axis, new Point(X(selectedLevel), plot.Top), new Point(X(selectedLevel), plot.Bottom));
        for (var index = 1; index < points.Length; index++)
        {
            var previous = points[index - 1];
            var next = points[index];
            dc.DrawLine(BaseLine, new Point(X(previous.Level), Y(previous.Base)), new Point(X(next.Level), Y(next.Base)));
            dc.DrawLine(EffectiveLine, new Point(X(previous.Level), Y(previous.Effective)), new Point(X(next.Level), Y(next.Effective)));
        }
    }
}
