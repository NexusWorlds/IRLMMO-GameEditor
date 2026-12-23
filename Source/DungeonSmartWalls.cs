namespace IRLMMO.GameEditor;

internal static class DungeonSmartWalls
{
    private static readonly DungeonCell Up = new(0, -1);
    private static readonly DungeonCell Right = new(1, 0);
    private static readonly DungeonCell Down = new(0, 1);
    private static readonly DungeonCell Left = new(-1, 0);
    private static readonly DungeonCell[] Directions = [Up, Right, Down, Left];

    internal static List<DungeonTile> Paint(DungeonDefinition dungeon, DungeonAsset sheet, DungeonTileFamily family, DungeonCell from, DungeonCell to)
    {
        var changed = new List<DungeonCell>();
        var replaced = new List<DungeonTile>();
        foreach (var point in Stroke(from, to))
        {
            var previous = dungeon.GetTile(point, DungeonLayer.Walls);
            if (!dungeon.Contains(point) || (previous?.AssetId == sheet.Id && previous.WallFamily == family.Name && !previous.WallFaceOf.HasValue))
                continue;
            if (previous is { WallFamily: not null, WallFaceOf: null })
                replaced.Add(previous);
            dungeon.Paint(point, DungeonLayer.Walls, new()
            {
                Cell = point, Layer = DungeonLayer.Walls, AssetId = sheet.Id, WallFamily = family.Name,
                CollisionOverride = previous?.CollisionOverride
            });
            changed.Add(point);
        }
        if (changed.Count > 0)
            Refresh(dungeon, sheet.Id, family, changed);
        return replaced;
    }

    internal static int[][] Sample(DungeonAsset sheet, DungeonTileFamily family)
    {
        const int size = 6;
        var map = new DungeonDefinition { Width = size, Height = size };
        Paint(map, sheet, family, new(0, 0), new(size - 1, 0));
        Paint(map, sheet, family, new(size - 1, 0), new(size - 1, size - 1));
        Paint(map, sheet, family, new(size - 1, size - 1), new(0, size - 1));
        Paint(map, sheet, family, new(0, size - 1), new(0, 0));
        return Enumerable.Range(0, size).Select(y => Enumerable.Range(0, size)
            .Select(x => map.GetTile(new(x, y), DungeonLayer.Walls)?.Index ?? -1).ToArray()).ToArray();
    }

    internal static void Refresh(DungeonDefinition dungeon, string sheetId, DungeonTileFamily family, IEnumerable<DungeonCell> changed)
    {
        if (family.HasWallProfile)
        {
            DungeonWallFaces.Refresh(dungeon, sheetId, family);
            return;
        }
        if (family.Pattern is not { Length: 3 } pattern)
            return;

        var affected = new HashSet<DungeonCell>();
        foreach (var point in changed)
        {
            affected.Add(point);
            foreach (var direction in Directions)
            {
                var neighbor = Add(point, direction);
                while (Find(neighbor) is not null)
                {
                    affected.Add(neighbor);
                    neighbor = Add(neighbor, direction);
                }
            }
        }
        foreach (var cell in affected)
            if (Find(cell) is { } tile)
                tile.Index = Piece(cell);

        return;

        DungeonTile? Find(DungeonCell cell) =>
            dungeon.GetTile(cell, DungeonLayer.Walls) is { WallFamily: { } style } tile &&
            style == family.Name && tile.AssetId == sheetId && tile.WallFaceOf is null ? tile : null;

        int Piece(DungeonCell cell)
        {
            var north = Find(Add(cell, Up)) is not null;
            var east = Find(Add(cell, Right)) is not null;
            var south = Find(Add(cell, Down)) is not null;
            var west = Find(Add(cell, Left)) is not null;

            if (north && !south && east != west)
                return pattern[2][east ? 0 : 2];
            if (south && !north && east != west)
                return pattern[0][east ? 0 : 2];

            if ((north || south) && (west || east))
                return pattern[1][1] >= 0 ? pattern[1][1] : pattern[0][1];
            if (north || south)
                return pattern[1][Facing(cell, Up, Down, Right, Left) > 0 ? 2 : 0];
            if (east || west)
                return pattern[Facing(cell, Left, Right, Down, Up) > 0 ? 2 : 0][1];
            return pattern[1][1] >= 0 ? pattern[1][1] : pattern[0][1];
        }

        int Facing(DungeonCell cell, DungeonCell first, DungeonCell second, DungeonCell atStart, DungeonCell atEnd)
        {
            var left = Turn(cell, first, atStart, atEnd);
            var right = Turn(cell, second, atStart, atEnd);
            return left.Distance <= right.Distance ? left.Side : right.Side;
        }

        (int Distance, int Side) Turn(DungeonCell cell, DungeonCell direction, DungeonCell atStart, DungeonCell atEnd)
        {
            var current = Add(cell, direction);
            for (var distance = 1; Find(current) is not null; distance++, current = Add(current, direction))
            {
                var before = Find(Add(current, atStart)) is not null;
                var after = Find(Add(current, atEnd)) is not null;
                if (before != after)
                    return (distance, after ? 1 : 0);
            }
            return (int.MaxValue, 0);
        }
    }

    private static IEnumerable<DungeonCell> Stroke(DungeonCell from, DungeonCell to)
    {
        var cell = from;
        yield return cell;
        // Connect samples orthogonally so fast drags leave a continuous wall.
        while (cell != to)
        {
            var dx = to.X - cell.X;
            var dy = to.Y - cell.Y;
            cell = Math.Abs(dx) >= Math.Abs(dy) && dx != 0
                ? new DungeonCell(cell.X + Math.Sign(dx), cell.Y)
                : new DungeonCell(cell.X, cell.Y + Math.Sign(dy));
            yield return cell;
        }
    }

    private static DungeonCell Add(DungeonCell cell, DungeonCell offset) => new(cell.X + offset.X, cell.Y + offset.Y);
}
