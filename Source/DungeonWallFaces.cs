namespace IRLMMO.GameEditor;

internal sealed record DungeonWallProfile(int[][] Straights, int[][] OutsideCorners, int[][] InsideCorners, int Junction);
internal sealed record DungeonFrontWallProfile(int[] Horizontal, int Vertical, int[][] Corners, int[][] Ends);

internal static class DungeonWallFaces
{
    private static readonly DungeonCell[] Directions = [new(0, 1), new(-1, 0), new(0, -1), new(1, 0)];

    internal static bool Refresh(DungeonDefinition dungeon, string sheetId, DungeonTileFamily family)
    {
        var profile = family.WallProfile;
        if (!family.HasWallProfile)
            return false;

        var group = dungeon.IndexedTiles.Where(tile => tile.Layer == DungeonLayer.Walls &&
            tile.AssetId == sheetId && tile.WallFamily == family.Name).ToArray();
        var anchors = group.Where(tile => !tile.WallFaceOf.HasValue).ToDictionary(tile => tile.Cell);
        var graph = anchors.Keys.ToDictionary(cell => cell, cell => Directions.Select(direction => Add(cell, direction))
            .Where(anchors.ContainsKey).ToArray());
        var pieces = new Dictionary<DungeonCell, WallPiece>();

        // Draw each unbranched path. For closed loops the winding tells us which side faces the room.
        var edges = new HashSet<(DungeonCell, DungeonCell)>();
        var ordered = graph.OrderBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X).ToArray();
        if (family.FrontWall is { } front)
        {
            foreach (var (cell, neighbors) in ordered)
                FrontFacing(cell, neighbors, front);
        }
        else
        {
            foreach (var (cell, neighbors) in ordered.Where(pair => pair.Value.Length != 2))
            {
                if (neighbors.Length == 0)
                    Straight(cell, Directions[0]);
                else if (neighbors.Length > 2)
                    Offer(cell, cell, profile!.Junction, 4);

                foreach (var next in neighbors)
                    Trace(cell, next);
            }
            foreach (var (cell, neighbors) in ordered.Where(pair => pair.Value.Length == 2))
                foreach (var next in neighbors)
                    Trace(cell, next);
        }

        var modified = false;
        foreach (var tile in group)
        {
            if (!tile.WallFaceOf.HasValue)
            {
                if (pieces.TryGetValue(tile.Cell, out var piece) && tile.Index != piece.Index)
                {
                    tile.Index = piece.Index;
                    modified = true;
                }
                continue;
            }

            if (!pieces.TryGetValue(tile.Cell, out var face))
            {
                dungeon.Paint(tile.Cell, DungeonLayer.Walls, null);
                modified = true;
            }
            else if (tile.Index != face.Index || tile.WallFaceOf != face.Anchor)
            {
                tile.Index = face.Index;
                tile.WallFaceOf = face.Anchor;
                modified = true;
            }
        }
        foreach (var (cell, piece) in pieces)
        {
            if (!dungeon.Contains(cell) || dungeon.GetTile(cell, DungeonLayer.Walls) is not null)
                continue;
            dungeon.Paint(cell, DungeonLayer.Walls, new()
            {
                Cell = cell, Layer = DungeonLayer.Walls, AssetId = sheetId, WallFamily = family.Name,
                WallFaceOf = piece.Anchor, Index = piece.Index
            });
            modified = true;
        }
        return modified;

        void Trace(DungeonCell start, DungeonCell next)
        {
            if (!Take(start, next))
                return;
            var path = new List<DungeonCell> { start, next };
            var current = next;
            var previous = start;
            while (current != start && graph[current].Length == 2)
            {
                var following = graph[current].First(cell => cell != previous);
                if (!Take(current, following))
                    break;
                path.Add(following);
                previous = current;
                current = following;
            }
            var loop = current == start;
            if (loop)
                path.RemoveAt(path.Count - 1);

            var side = loop ? Math.Sign(path.Select((cell, index) => Cross(cell, path[(index + 1) % path.Count])).Sum())
                : FirstTurn(path);
            if (side == 0)
            {
                var step = Delta(path[0], path[1]);
                side = step.X != 0 ? step.X : -step.Y;
            }

            for (var i = 0; i < path.Count; i++)
            {
                var cell = path[i];
                var cameFrom = i > 0 || loop;
                var continues = i + 1 < path.Count || loop;
                var outgoing = continues ? Delta(cell, path[(i + 1) % path.Count]) : default;
                var incoming = cameFrom ? Delta(path[(i + path.Count - 1) % path.Count], cell) : default;
                if (cameFrom && continues && incoming != outgoing)
                    Corner(cell, incoming, outgoing, side);
                else if (graph[cell].Length <= 2)
                    Straight(cell, RightOf(continues ? outgoing : incoming, side));
            }
        }

        bool Take(DungeonCell first, DungeonCell second)
        {
            if (!edges.Add((first, second)))
                return false;
            edges.Add((second, first));
            return true;
        }

        void FrontFacing(DungeonCell cell, DungeonCell[] neighbors, DungeonFrontWallProfile front)
        {
            var north = neighbors.Contains(Add(cell, Directions[2]));
            var east = neighbors.Contains(Add(cell, Directions[3]));
            var south = neighbors.Contains(Add(cell, Directions[0]));
            var west = neighbors.Contains(Add(cell, Directions[1]));
            if (neighbors.Length == 2 && north && south)
            {
                Offer(cell, cell, front.Vertical, 0);
                return;
            }
            var pair = neighbors.Length switch
            {
                1 => front.Ends[north ? 0 : east ? 1 : south ? 2 : 3],
                2 when (north || south) && (east || west) => front.Corners[(north ? 2 : 0) + (west ? 1 : 0)],
                _ => front.Horizontal
            };
            Offer(cell, cell, pair[0], 1);
            Offer(Add(cell, Directions[0]), cell, pair[1], 2);
        }

        void Straight(DungeonCell cell, DungeonCell inward)
        {
            if (!dungeon.Contains(Add(cell, inward)))
                inward = new(-inward.X, -inward.Y);
            var frames = profile!.Straights[Array.IndexOf(Directions, inward)];
            Offer(cell, cell, frames[0], 0);
            Offer(Add(cell, inward), cell, frames[1], 0);
        }

        void Corner(DungeonCell cell, DungeonCell incoming, DungeonCell outgoing, int side)
        {
            var previousArm = new DungeonCell(-incoming.X, -incoming.Y);
            var dx = previousArm.X + outgoing.X;
            var dy = previousArm.Y + outgoing.Y;
            var quadrant = (dy < 0 ? 2 : 0) + (dx < 0 ? 1 : 0);
            var convex = Cross(incoming, outgoing) == side;
            var frames = (convex ? profile!.OutsideCorners : profile!.InsideCorners)[quadrant];
            if (!convex)
            {
                dx = -dx;
                dy = -dy;
            }
            Offer(cell, cell, frames[0], 3);
            Offer(Add(cell, new(dx, 0)), cell, frames[1], 2);
            Offer(Add(cell, new(0, dy)), cell, frames[2], 2);
            Offer(Add(cell, new(dx, dy)), cell, frames[3], 1);
        }

        void Offer(DungeonCell cell, DungeonCell anchor, int index, int priority)
        {
            if (index < 0)
                return;
            if (!pieces.TryGetValue(cell, out var existing) || existing.Priority < priority ||
                (existing.Priority == priority && anchor == cell && existing.Anchor != cell))
                pieces[cell] = new(index, anchor, priority);
        }
    }

    private static int FirstTurn(List<DungeonCell> path)
    {
        for (var i = 1; i + 1 < path.Count; i++)
        {
            var turn = Cross(Delta(path[i - 1], path[i]), Delta(path[i], path[i + 1]));
            if (turn != 0)
                return Math.Sign(turn);
        }
        return 0;
    }

    private static DungeonCell Add(DungeonCell a, DungeonCell b) => new(a.X + b.X, a.Y + b.Y);
    private static DungeonCell Delta(DungeonCell a, DungeonCell b) => new(b.X - a.X, b.Y - a.Y);
    private static DungeonCell RightOf(DungeonCell step, int side) => new(-step.Y * side, step.X * side);
    private static int Cross(DungeonCell a, DungeonCell b) => a.X * b.Y - a.Y * b.X;
    private readonly record struct WallPiece(int Index, DungeonCell Anchor, int Priority);
}
