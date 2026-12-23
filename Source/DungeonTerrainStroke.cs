namespace IRLMMO.GameEditor;

// Stage a drag against the unmodified map. Only the changed cells and one ring
// of neighbours need new shapes. The canvas previews exactly what Commit writes.
internal sealed class TerrainStroke(DungeonDefinition map, TerrainBrush brush, DungeonImages images,
    IReadOnlyList<TerrainBrush> transitions, int width, int[] fills, int variation, bool remove, int seed,
    bool animate = true, DungeonAsset? restoreArt = null, bool shadowAbove = false, bool straight = false)
{
    private readonly HashSet<DungeonCell> covered = [];
    private readonly HashSet<DungeonCell> reserved = [];
    private readonly HashSet<(TerrainBrush Style,DungeonCell Origin)> broken = [];
    private int slots;
    private DungeonCell? last, anchor;
    private bool? horizontal;
    internal DungeonCell? Tip => last;
    internal readonly Dictionary<DungeonCell,DungeonTile?> Pending = [];
    internal readonly Dictionary<string,DungeonAsset> Artwork = [];
    internal DungeonLayer Layer => brush.Layer;
    internal int Count => covered.Count;
    internal int Skipped { get; private set; }

    internal void Drag(DungeonCell point)
    {
        anchor ??= point;
        if (straight && point != anchor.Value)
        {
            horizontal ??= Math.Abs(point.X-anchor.Value.X) >= Math.Abs(point.Y-anchor.Value.Y);
            point = horizontal.Value ? new(point.X,anchor.Value.Y) : new(anchor.Value.X,point.Y);
        }
        Add(TerrainBrush.Stroke(last ?? point,point,width));
        last = point;
    }

    internal void Add(IEnumerable<DungeonCell> cells)
    {
        var dirty = new HashSet<DungeonCell>();
        foreach (var cell in cells)
        {
            if (!map.Contains(cell) || covered.Contains(cell)) continue;
            var old = map.GetTile(cell,Layer);
            if (remove && (!brush.CanRemove || !brush.Matches(old))) continue;
            if (old?.WallFamily != null || old?.WallFaceOf != null ||
                (Layer == DungeonLayer.FloorOverlay && map.GetTile(cell,DungeonLayer.Floor) == null))
            {
                Skipped++;
                continue;
            }
            covered.Add(cell);
            dirty.Add(cell);
            if (brush.Border == null && old == null) continue;
            foreach (var delta in TerrainBrush.Directions)
            {
                var near = cell.Offset(delta);
                if (map.Contains(near)) dirty.Add(near);
            }
        }
        foreach (var cell in dirty) Resolve(cell);
        if (dirty.Count == 0) return;
        foreach (var style in transitions)
            if (style.PatternOffsets.Count != 0) ClearBrokenPatterns(style,dirty);
        if (!remove && variation > 0 && brush.Family.FillPattern?.Pattern is { } stamp)
            PlacePatterns(stamp,dirty);
    }

    // A cut through a saved stamp can affect cells beyond the one-tile shoreline ring.
    // Replace just the surviving pieces of that stamp, keeping collisions and new banks.
    private void ClearBrokenPatterns(TerrainBrush style, HashSet<DungeonCell> dirty)
    {
        foreach (var cell in dirty)
        {
            var old = map.GetTile(cell,Layer);
            if (old == null || old.AssetId != style.Art.Id || !style.PatternOffsets.TryGetValue(old.Index,out var offset)) continue;
            var origin = new DungeonCell(cell.X-offset.X,cell.Y-offset.Y);
            if (!Pending.ContainsKey(cell) || !broken.Add((style,origin))) continue;
            foreach (var (frame,part) in style.PatternOffsets)
            {
                var at = origin.Offset(part);
                var tile = map.GetTile(at,Layer);
                if (tile == null || tile.AssetId != style.Art.Id || tile.Index != frame || Pending.ContainsKey(at)) continue;
                Artwork[style.Art.Id] = style.Art;
                Pending[at] = new DungeonTile { Cell=at, Layer=Layer, AssetId=style.Art.Id, Index=style.Fills[0],
                    CollisionOverride=tile.CollisionOverride, ImpassableTerrain=tile.ImpassableTerrain, WalkableSurface=tile.WalkableSurface };
            }
        }
    }

    // Pack complete stamps into newly available ice. Reserve even the plain slots
    // so skipped patches do not get another roll at every overlapping origin.
    private void PlacePatterns(int[][] stamp, HashSet<DungeonCell> dirty)
    {
        int w = stamp[0].Length, h = stamp.Length;
        int left = Math.Max(0,dirty.Min(c=>c.X)-w+1), right = dirty.Max(c=>c.X);
        int top = Math.Max(0,dirty.Min(c=>c.Y)-h+1), bottom = dirty.Max(c=>c.Y);
        var available = new List<DungeonCell>();
        bool Fits(int x,int y)
        {
            bool changed = false;
            for (int j=0; j<h; j++)
            for (int i=0; i<w; i++)
            {
                var cell = new DungeonCell(x+i,y+j);
                if (reserved.Contains(cell) || anchor == null && !covered.Contains(cell)) return false;
                // Several narrow strokes can widen a pond enough for a reflection.
                // Rectangle fills, on the other hand, must stay within the selection.
                if (!Pending.TryGetValue(cell,out var tile)) tile = map.GetTile(cell,Layer);
                else changed = true;
                if (tile?.AssetId != brush.Art.Id || !brush.Fills.Contains(tile.Index)) return false;
            }
            return changed;
        }
        for (int y=top; y<=bottom; y++)
        for (int x=left; x<=right; x++)
        {
            if (!Fits(x,y)) continue;
            available.Add(new(x,y));
            for (int j=0; j<h; j++)
            for (int i=0; i<w; i++) reserved.Add(new(x+i,y+j));
        }
        if (available.Count == 0) return;
        int Target(int count) => (count * variation + 99) / 100;
        int add = Target(slots + available.Count) - Target(slots);
        var random = new Random(unchecked(seed + slots));
        slots += available.Count;
        for (int k=0; k<add; k++)
        {
            int pick = random.Next(k,available.Count);
            (available[k],available[pick]) = (available[pick],available[k]);
            var origin = available[k];
            for (int j=0; j<h; j++)
            for (int i=0; i<w; i++)
            {
                var cell = new DungeonCell(origin.X+i,origin.Y+j);
                var tile = Pending.GetValueOrDefault(cell) ?? map.GetTile(cell,Layer)!;
                Pending[cell] = new DungeonTile { Cell=cell, Layer=Layer, AssetId=brush.Art.Id, Index=stamp[j][i],
                    CollisionOverride=tile.CollisionOverride, ImpassableTerrain=tile.ImpassableTerrain, WalkableSurface=tile.WalkableSurface };
            }
        }
    }

    private bool Connected(TerrainBrush style, DungeonCell cell) =>
        covered.Contains(cell) ? !remove && style == brush : style.Matches(map.GetTile(cell,Layer));

    private void Resolve(DungeonCell cell)
    {
        var old = map.GetTile(cell,Layer);
        bool painted = covered.Contains(cell);
        if (reserved.Contains(cell)) return;
        if (painted && remove)
        {
            var source = restoreArt ?? brush.Art;
            Pending[cell] = brush.Family.Terrain?.Restore is int floor ? new DungeonTile
            {
                Cell = cell, Layer = Layer, Index = floor, AssetId = source.Id, CollisionOverride = old?.CollisionOverride
            } : null;
            Artwork[source.Id] = source;
            return;
        }

        TerrainBrush? style = painted ? brush : old == null ? null :
            brush.Border != null && brush.Matches(old) ? brush : transitions.FirstOrDefault(b => b.Matches(old));
        if (style == null) return;
        int mask = 255;
        if (style.Border != null)
        {
            int bits = 0;
            for (int i = 0; i < 8; i++)
                if (Connected(style,cell.Offset(TerrainBrush.Directions[i]))) bits |= 1 << i;
            mask = TerrainBrush.Normalize(bits);
        }
        DungeonAsset asset;
        int index;
        if (mask == 255 && !style.Trim)
        {
            // Keep interior detail stable when a nearby edge moves.
            if (old != null && old.AssetId == style.Art.Id &&
                (!painted && style.Fills.Contains(old.Index) ||
                    (!painted || anchor != null) && style.PatternOffsets.TryGetValue(old.Index,out var part) &&
                    !broken.Contains((style,new(cell.X-part.X,cell.Y-part.Y)))))
            {
                Pending.Remove(cell);
                return;
            }
            asset = style.Art;
            index = painted ? Choose(cell) : style.Fills[0];
        }
        else
        {
            (asset,index) = style.Shape(mask,images);
            if (asset == style.Art) index = style.Edge(mask,index,old,seed,cell);
        }

        Artwork[asset.Id] = asset;
        Pending[cell] = new DungeonTile
        {
            Cell = cell, Layer = Layer, AssetId = asset.Id, Index = index,
            Animation = (painted ? animate : old?.Animation != null) ? style.Animation(asset,index) : null,
            ShadowOverWalls = Layer == DungeonLayer.Shadows && (painted ? shadowAbove : old?.ShadowOverWalls == true),
            CollisionOverride = old?.CollisionOverride, ImpassableTerrain = style.Family.ImpassableTerrain,
            WalkableSurface = style.Family.WalkableSurface
        };
    }

    private int Choose(DungeonCell cell)
    {
        if (fills.Length == 1 || variation == 0) return fills[0];
        // Coordinate-based randomness stays stable during a drag, even when the
        // same cell changes from cap to corner to interior several times.
        var random = unchecked((uint)HashCode.Combine(seed,cell.X,cell.Y));
        return random % 100 < variation ? fills[1 + (random / 100) % (fills.Length-1)] : fills[0];
    }

    internal void Commit(DungeonProject project)
    {
        if (Pending.Count == 0) return;
        var tiles = Pending.Values.OfType<DungeonTile>().ToArray();
        foreach (var id in tiles.Select(tile => tile.AssetId!).Distinct().Append(brush.Art.Id))
            if (project.Assets.All(asset => asset.Id != id))
                project.Assets.Add(id == brush.Art.Id ? brush.Art : Artwork[id]);
        map.ReplaceTiles(Pending.Keys.Select(c => (c,Layer)),tiles);
    }
}
