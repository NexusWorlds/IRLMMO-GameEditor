namespace IRLMMO.GameEditor;

internal static class DungeonFlood
{
    // Compare the original material, including its alternate fills and generated corners.
    // The four-way walk never jumps a diagonal gap or an occupied doorway.
    internal static HashSet<DungeonCell> Region(DungeonDefinition map, DungeonCell start,
        DungeonLayer layer, IEnumerable<TerrainBrush> styles, DungeonArea? limit = null)
    {
        var source = map.GetTile(start,layer);
        var matches = styles.Where(s=>s.Matches(source)).ToArray();
        var blocked = map.Objects.Where(o=>o.BlocksMovement || o.Kind==DungeonObjectKind.Gate)
            .SelectMany(o=>o.Footprint(o.Cell)).ToHashSet();
        var found = new HashSet<DungeonCell>();
        var pending = new Queue<DungeonCell>();
        var visited = new HashSet<DungeonCell>();
        void Visit(DungeonCell p)
        {
            if (!map.Contains(p) || limit?.Contains(p)==false || !visited.Add(p) || blocked.Contains(p)) return;
            if (layer!=DungeonLayer.Walls && map.GetTile(p,DungeonLayer.Walls)!=null ||
                map.GetTile(p,DungeonLayer.Props)?.BlocksMovement==true ||
                layer==DungeonLayer.FloorOverlay && map.GetTile(p,DungeonLayer.Floor)==null) return;
            var t = map.GetTile(p,layer);
            if (t?.WallFamily!=null || t?.WallFaceOf!=null) return;
            if (matches.Length>0 ? !matches.Any(s=>s.Matches(t)) :
                t?.AssetId!=source?.AssetId || t?.Index!=source?.Index) return;
            found.Add(p);
            pending.Enqueue(p);
        }
        Visit(start);
        while (pending.TryDequeue(out var p))
            for (int i=0;i<4;i++) Visit(p.Offset(TerrainBrush.Directions[i]));
        return found;
    }
}

internal sealed record Decoration(string Name, DungeonSpriteTile[] Pieces, bool Blocks)
{
    internal int Width => Pieces.Max(p=>p.Offset.X)+1;
    internal int Height => Pieces.Max(p=>p.Offset.Y)+1;
}

internal sealed class DecorationStroke
{
    private readonly DungeonDefinition map;
    internal readonly DungeonAsset Art;
    private readonly Decoration[] choices;
    private readonly int width, density, gap;
    private readonly Random random;
    private readonly HashSet<DungeonCell> taken = [], tried = [];
    private readonly TerrainBrush? ground;
    private DungeonCell? previous;
    private readonly bool keepCollision;
    internal readonly List<DungeonObject> Props = [];

    internal DecorationStroke(DungeonDefinition map, DungeonAsset art, Decoration[] choices, int width,
        int density, int gap, bool keepCollision, TerrainBrush? ground, int seed)
    {
        this.map=map;
        Art=art;
        this.choices=choices;
        this.width=width;
        this.density=density;
        this.gap=gap;
        this.ground=ground;
        this.keepCollision=keepCollision;
        random=new(seed);
        foreach (var obj in map.Objects) Reserve(obj);
        foreach (var marker in new[]{map.Entrance,map.Exit})
            if (marker is { } p) Reserve(p,Math.Max(1,gap));
        foreach (var t in map.Tiles)
            if (t.Layer==DungeonLayer.Props || t.Layer==DungeonLayer.Walls && !t.BlocksMovement) Reserve(t.Cell,gap);
    }

    private void Reserve(DungeonObject obj)
    {
        foreach (var p in obj.Footprint(obj.Cell)) Reserve(p,gap);
    }
    private void Reserve(DungeonCell p,int distance)
    {
        for(int y=-distance;y<=distance;y++)
        for(int x=-distance;x<=distance;x++) taken.Add(new(p.X+x,p.Y+y));
    }

    internal void Drag(DungeonCell point)
    {
        var fresh = TerrainBrush.Stroke(previous ?? point,point,width).Where(c=>map.Contains(c) && tried.Add(c)).ToArray();
        previous=point;
        random.Shuffle(fresh);
        foreach (var center in fresh)
        {
            if (taken.Contains(center) || random.Next(100)>=density) continue;
            var choice=choices[random.Next(choices.Length)];
            var at=new DungeonCell(center.X-(choice.Width-1)/2,center.Y-(choice.Height-1)/2);
            var obj=new DungeonObject
            {
                Id=Guid.NewGuid().ToString("N"), Kind=DungeonObjectKind.Prop, Cell=at,
                Name=choice.Name, AssetId=Art.Id, SpriteIndex=choice.Pieces[0].Index,
                SpriteTiles=choice.Pieces.Length==1 && choice.Pieces[0].Offset==default ? null : choice.Pieces,
                BlocksMovement=keepCollision && choice.Blocks
            };
            if (!obj.CanPlaceAt(map,at) || obj.Footprint(at).Any(p=>taken.Contains(p) ||
                ground!=null && !ground.Matches(map.GetTile(p,DungeonLayer.Floor)))) continue;
            Props.Add(obj);
            Reserve(obj);
        }
    }
}
