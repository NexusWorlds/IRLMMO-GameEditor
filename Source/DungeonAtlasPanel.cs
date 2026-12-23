using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public sealed class DungeonAtlasPanel : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(nameof(Columns), typeof(int),
        typeof(DungeonAtlasPanel), new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty ThumbnailProperty = DependencyProperty.Register(nameof(Thumbnail), typeof(double),
        typeof(DungeonAtlasPanel), new FrameworkPropertyMetadata(64d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty ThumbnailHeightProperty = DependencyProperty.Register(nameof(ThumbnailHeight), typeof(double),
        typeof(DungeonAtlasPanel), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty TilePaddingProperty = DependencyProperty.Register(nameof(TilePadding), typeof(double),
        typeof(DungeonAtlasPanel), new FrameworkPropertyMetadata(3d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GroupedProperty = DependencyProperty.Register(nameof(Grouped), typeof(bool),
        typeof(DungeonAtlasPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty FullRowsProperty = DependencyProperty.Register(nameof(FullRows), typeof(int),
        typeof(DungeonAtlasPanel), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int Columns => Math.Max((int)GetValue(ColumnsProperty), 1);
    public double Thumbnail => (double)GetValue(ThumbnailProperty);
    public double ThumbnailHeight => (double)GetValue(ThumbnailHeightProperty);
    public double TilePadding => (double)GetValue(TilePaddingProperty);
    public bool Grouped => (bool)GetValue(GroupedProperty);
    public int FullRows => (int)GetValue(FullRowsProperty);
    private Size CellSize => new(Thumbnail + 2 * TilePadding,
        (ThumbnailHeight > 0 ? ThumbnailHeight : Thumbnail) + 2 * TilePadding);
    private readonly Dictionary<int, DungeonCell> positions = new();

    protected override Size MeasureOverride(Size availableSize)
    {
        var indices = new HashSet<int>();
        foreach (var item in InternalChildren.OfType<ListBoxItem>())
        {
            item.Measure(CellSize);
            if (item.Tag is int index)
                indices.Add(index);
        }
        positions.Clear();
        if (FullRows > 0)
        {
            foreach (var index in indices)
                positions[index] = new(index % Columns, index / Columns);
            return new Size(Columns * CellSize.Width, FullRows * CellSize.Height);
        }
        if (indices.Count == 0)
            return new Size();

        if (Grouped)
            ArrangeGroups(indices, double.IsInfinity(availableSize.Width) ? 4 : Math.Max(1, (int)(availableSize.Width / CellSize.Width)));
        else
        {
            var firstColumn = indices.Min(index => index % Columns);
            var firstRow = indices.Min(index => index / Columns);
            foreach (var index in indices)
                positions[index] = new(index % Columns - firstColumn, index / Columns - firstRow);
        }

        return new Size((positions.Values.Max(cell => cell.X) + 1) * CellSize.Width,
            (positions.Values.Max(cell => cell.Y) + 1) * CellSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var item in InternalChildren.OfType<ListBoxItem>())
            if (item.Tag is int index && positions.TryGetValue(index, out var cell))
                item.Arrange(CellBounds(cell));
        return finalSize;
    }

    private void ArrangeGroups(HashSet<int> indices, int columns)
    {
        var remaining = new HashSet<int>(indices);
        var x = 0;
        var y = 0;
        var shelfHeight = 0;
        foreach (var index in indices.Order())
        {
            if (!remaining.Remove(index))
                continue;

            var neighbors = new Queue<int>();
            var group = new List<int>();
            neighbors.Enqueue(index);
            while (neighbors.TryDequeue(out var tile))
            {
                group.Add(tile);
                if (tile % Columns > 0)
                    Visit(tile - 1);
                if (tile % Columns < Columns - 1)
                    Visit(tile + 1);
                Visit(tile - Columns);
                Visit(tile + Columns);
            }

            var firstColumn = group.Min(tile => tile % Columns);
            var lastColumn = group.Max(tile => tile % Columns);
            for (var start = firstColumn; start <= lastColumn; start += columns)
            {
                var band = group.Where(tile => tile % Columns >= start && tile % Columns < start + columns).ToArray();
                if (band.Length == 0)
                    continue;
                var left = band.Min(tile => tile % Columns);
                var top = band.Min(tile => tile / Columns);
                var width = band.Max(tile => tile % Columns) - left + 1;
                var height = band.Max(tile => tile / Columns) - top + 1;
                if (x + width > columns)
                {
                    x = 0;
                    y += shelfHeight;
                    shelfHeight = 0;
                }
                foreach (var tile in band)
                    positions[tile] = new(x + tile % Columns - left, y + tile / Columns - top);
                x += width;
                shelfHeight = Math.Max(shelfHeight, height);
            }

            void Visit(int candidate)
            {
                if (remaining.Remove(candidate))
                    neighbors.Enqueue(candidate);
            }
        }
    }

    private Rect CellBounds(DungeonCell cell)
    {
        var size = CellSize;
        return new Rect(cell.X * size.Width, cell.Y * size.Height, size.Width, size.Height);
    }

    internal IEnumerable<ListBoxItem> TilesWithin(Point start, Point end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var right = Math.Max(start.X, end.X);
        var bottom = Math.Max(start.Y, end.Y);
        var area = new Rect(left, top, Math.Max(right - left, 0.01), Math.Max(bottom - top, 0.01));
        foreach (var item in InternalChildren.OfType<ListBoxItem>())
        {
            if (item.Tag is not int index || !positions.TryGetValue(index, out var cell))
                continue;
            var bounds = CellBounds(cell);
            if (bounds.Left < area.Right && bounds.Right > area.Left && bounds.Top < area.Bottom && bounds.Bottom > area.Top)
                yield return item;
        }
    }
}
