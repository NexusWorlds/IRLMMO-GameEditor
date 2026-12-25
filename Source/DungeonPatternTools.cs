namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void UsePerimeter()
        {
            if (Art is null || Family?.SmartPerimeter != true)
                return;
            layer.SelectedValue = Family.PreferredLayer ?? DungeonLayer.Floor;
            Mode(Tool.Perimeter);
        }

        private void PreviewPerimeter(DungeonCell cell, bool first)
        {
            if (!first && canvas.PreviewArea is null)
                return;
            var start = first ? cell : canvas.PreviewArea!.Value.Start;
            var end = Family is { Pattern: { } pattern } family ? family.RepeatAxis switch
            {
                DungeonRepeatAxis.Horizontal => new DungeonCell(cell.X, start.Y + pattern.Length - 1),
                DungeonRepeatAxis.Vertical => new DungeonCell(start.X + pattern[0].Length - 1, cell.Y),
                _ => cell
            } : cell;
            canvas.PreviewArea = (start, end);
            canvas.InvalidateVisual();
        }

        private void CompletePerimeter(bool commit)
        {
            if (canvas.PreviewArea is not { } area)
                return;
            canvas.PreviewArea = null;
            canvas.InvalidateVisual();
            if (!commit || map is null || Art is not { } art || Family is not { SmartPerimeter: true, Pattern: { } pattern } family)
                return;

            var left = Math.Min(area.Start.X, area.End.X);
            var right = Math.Max(area.Start.X, area.End.X);
            var top = Math.Min(area.Start.Y, area.End.Y);
            var bottom = Math.Max(area.Start.Y, area.End.Y);
            var stretchX = family.RepeatAxis != DungeonRepeatAxis.Vertical;
            var stretchY = family.RepeatAxis != DungeonRepeatAxis.Horizontal;
            if ((stretchX && left == right) || (stretchY && top == bottom))
            {
                status.Text = "Drag at least two tiles in each adjustable direction.";
                return;
            }
            if (!map.Contains(new(right, bottom)))
            {
                status.Text = "Move inward so the whole set fits on the map.";
                return;
            }
            if (Layer == DungeonLayer.FloorOverlay)
            {
                var cells = Enumerable.Range(top, bottom - top + 1).SelectMany(y =>
                    Enumerable.Range(left, right - left + 1).Select(x => new DungeonCell(x, y)));
                if (cells.Any(point => map.GetTile(point, DungeonLayer.Floor) is null))
                {
                    status.Text = "Paint the floor beneath the whole overlay first.";
                    return;
                }
            }
            var pieces = new List<DungeonSpriteTile>();
            if (!family.Placeable) RememberArtwork(art);
            for (var y = top; y <= bottom; y++)
            {
                var row = stretchY ? y == top ? 0 : y == bottom ? 2 : 1 : y - top;
                for (var x = left; x <= right; x++)
                {
                    var column = stretchX ? x == left ? 0 : x == right ? 2 : 1 : x - left;
                    var index = pattern[row][column];
                    if (index < 0) continue;
                    if (family.Placeable) pieces.Add(new(new(x-left,y-top),index,SelectedAnimation(index)));
                    else PaintArt(new(x, y), art, index, SelectedAnimation(index));
                }
            }
            if (family.Placeable)
            {
                PlaceComposedProp(new(left,top),art,family.Name,pieces.ToArray(),family.BlocksMovement);
                return;
            }
            status.Text = $"Painted {right - left + 1} × {bottom - top + 1} tiles.";
            Changed();
        }

        private void UsePatternObject()
        {
            if (Art is not null && Family is { Placeable: true, Pattern: not null })
                Mode(Tool.PlacePattern);
        }

        private void PlacePatternObject(DungeonCell cell)
        {
            if (map is null || Art is not { } art || Family is not { Placeable: true, Pattern: { } pattern } family)
                return;
            PlaceComposedProp(cell, art, family.Name, PatternPieces(pattern,SelectedAnimation), family.BlocksMovement);
        }

        private static DungeonSpriteTile[] PatternPieces(int[][] pattern, Func<int, DungeonAnimation?>? animation = null)
        {
            var pieces = new List<DungeonSpriteTile>();
            for (var y = 0; y < pattern.Length; y++)
            for (var x = 0; x < pattern[y].Length; x++)
            {
                var index = pattern[y][x];
                if (index >= 0)
                    pieces.Add(new(new(x, y), index, animation?.Invoke(index)));
            }
            return pieces.ToArray();
        }

        private void PlaceComposedProp(DungeonCell cell, DungeonAsset art, string name, DungeonSpriteTile[] pieces, bool blocksMovement,
            decimal verticalOffsetTiles = 0m)
        {
            if (map is null || pieces.Length == 0)
                return;
            var single = pieces.Length == 1 && pieces[0].Offset == default;
            var prop = new DungeonObject
            {
                Id = Id(), Name = name, Kind = DungeonObjectKind.Prop, Cell = cell,
                AssetId = art.Id, SpriteIndex = pieces[0].Index, SpriteTiles = single ? null : pieces,
                Animation = single ? pieces[0].Animation : null, BlocksMovement = blocksMovement, VerticalOffsetTiles = verticalOffsetTiles
            };
            if (!prop.CanPlaceAt(map, cell))
            {
                status.Text = prop.IsAnimated ? "Choose a position where the whole effect fits on the map."
                    : "Choose a floor area large enough for the whole object.";
                return;
            }
            RememberArtwork(art);
            map.Objects.Add(prop);
            selectedObject = prop;
            selected = cell;
            inspectorTab = 1;
            Changed();
            Mode(Tool.Select);
            RenderInspector();
        }
    }
}
