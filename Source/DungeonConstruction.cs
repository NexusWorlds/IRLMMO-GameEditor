namespace IRLMMO.GameEditor;

internal sealed record BuildingWall(DungeonAsset Art, DungeonTileFamily Family);
internal enum RoomOpening { South, North, East, West, None }

// A preview owns its wall tiles because the smart-wall solver updates faces in place.
// TerrainStroke replaces floor and overlay tiles without modifying their previous values.
internal sealed partial class DungeonConstruction
{
    private readonly DungeonDefinition original;
    private readonly BuildingWall? wall;
    private readonly DungeonArtLibrary library;
    private readonly Func<DungeonDefinition,TerrainBrush,TerrainStroke> stroke;
    internal readonly DungeonDefinition Draft;
    internal readonly DungeonProject Assets = new();
    internal DungeonRoom? Room { get; private set; }
    internal string Message { get; private set; }="";
    internal HashSet<DungeonCell>? Passage { get; private set; }

    internal DungeonConstruction(DungeonDefinition map, BuildingWall? wall, DungeonArtLibrary library,
        Func<DungeonDefinition,TerrainBrush,TerrainStroke> stroke)
    {
        original=map;
        this.wall=wall;
        this.library=library;
        this.stroke=stroke;
        Draft=new() {Width=map.Width,Height=map.Height};
        foreach (var t in map.Tiles)
            Draft.Tiles.Add(t.WallFamily==null ? t : new DungeonTile
            {
                Cell=t.Cell, Layer=t.Layer, AssetId=t.AssetId, Index=t.Index, Animation=t.Animation,
                WallFamily=t.WallFamily, WallFaceOf=t.WallFaceOf, CollisionOverride=t.CollisionOverride,
                ImpassableTerrain=t.ImpassableTerrain, WalkableSurface=t.WalkableSurface, ShadowOverWalls=t.ShadowOverWalls
            });
    }

    internal void Commit(DungeonProject project)
    {
        foreach (var art in Assets.Assets)
            if (project.Assets.All(a=>a.Id!=art.Id)) project.Assets.Add(art);
        original.ReplaceTiles(original.Tiles.Select(t=>(t.Cell,t.Layer)),Draft.Tiles);
        if (Room!=null) original.Rooms.Add(Room);
    }

    private void Paint(TerrainBrush style,IEnumerable<DungeonCell> points)
    {
        var paint=stroke(Draft,style);
        paint.Add(points);
        paint.Commit(Assets);
    }

    private static void Trace(DungeonDefinition target,BuildingWall style,IEnumerable<DungeonCell> outline)
    {
        var tiles=outline.Select(p=>new DungeonTile { Cell=p, Layer=DungeonLayer.Walls,
            AssetId=style.Art.Id, WallFamily=style.Family.Name }).ToArray();
        target.ReplaceTiles([],tiles);
        DungeonSmartWalls.Refresh(target,style.Art.Id,style.Family,tiles.Select(t=>t.Cell));
    }

    private bool Fail(string reason) { Message=reason; return false; }

    internal bool BuildRoom(DungeonArea area,TerrainBrush floor,TerrainBrush? trim,RoomOpening opening,string name)
    {
        int side=wall==null ? 0 : wall.Family.WallProfile!=null ? 2 : 1;
        int depth=wall?.Family.FrontWall?.Horizontal[1]>=0 ? 2 : side;
        int minW=side*2+3, minH=depth*2+3;
        if (area.Width<minW || area.Height<minH)
            return Fail($"Drag at least {minW} × {minH} tiles for these walls.");
        if (!Draft.Contains(area.Start) || !Draft.Contains(area.End)) return Fail("Keep the entire room on the map.");
        if (original.Rooms.Any(r=>r.Area.Start.X<=area.End.X && r.Area.End.X>=area.Start.X &&
            r.Area.Start.Y<=area.End.Y && r.Area.End.Y>=area.Start.Y)) return Fail("This overlaps a named room.");
        var cells=TerrainBrush.Cells(area).ToArray();
        if (cells.Any(p=>Draft.GetTile(p,DungeonLayer.Walls)!=null))
            return Fail("This area has walls. Drag on clear ground or connect rooms with Corridor.");
        var inside=new DungeonArea(area.Start.Offset(new(side,depth)),area.End.Offset(new(-side,-depth)));
        if (wall!=null)
        {
            Assets.Assets.Add(wall.Art);
            int bottom=area.End.Y-(wall.Family.FrontWall?.Horizontal[1]>=0 ? 1 : 0);
            var boundary=cells.Where(p=>p.Y<=bottom && (p.X==area.Start.X || p.X==area.End.X ||
                p.Y==area.Start.Y || p.Y==bottom)).ToList();
            if (opening!=RoomOpening.None)
            {
                var center=area.Center;
                var entry=opening switch
                {
                    RoomOpening.North => new DungeonCell(center.X,area.Start.Y),
                    RoomOpening.South => new DungeonCell(center.X,bottom),
                    RoomOpening.West => new DungeonCell(area.Start.X,center.Y),
                    _ => new DungeonCell(area.End.X,center.Y)
                };
                var door=wall.Family.WallProfile==null ? null : library.Families(wall.Art)
                    .FirstOrDefault(f=>f.Passage!=null && f.Name.StartsWith(opening+" ",StringComparison.Ordinal));
                if (door?.Pattern is { } pattern)
                {
                    var origin=opening switch
                    {
                        RoomOpening.North => entry.Offset(new(-1,0)),
                        RoomOpening.South => entry.Offset(new(-1,-1)),
                        RoomOpening.West => entry.Offset(new(0,-1)),
                        _ => entry.Offset(new(-1,-1))
                    };
                    for (int y=0;y<pattern.Length;y++)
                    for (int x=0;x<pattern[y].Length;x++)
                    {
                        var p=origin.Offset(new(x,y));
                        boundary.Remove(p);
                        Draft.Paint(p,DungeonLayer.Walls,new() {Cell=p,Layer=DungeonLayer.Walls,AssetId=wall.Art.Id,
                            Index=pattern[y][x],CollisionOverride=door.Passage!.Contains(new(x,y)) ? false : null});
                    }
                }
                else
                {
                    boundary.Remove(entry);
                    // Town end caps project one tile down into a side opening.
                    if (wall.Family.FrontWall?.Horizontal[1]>=0 && opening is RoomOpening.East or RoomOpening.West)
                        boundary.Remove(entry.Offset(new(0,-1)));
                }
            }
            Trace(Draft,wall,boundary);
        }
        Paint(floor,cells);
        if (trim!=null) Paint(trim,TerrainBrush.Cells(inside));
        if (original.Objects.SelectMany(o=>o.Footprint(o.Cell)).Concat(new[]{original.Entrance,original.Exit}.OfType<DungeonCell>())
            .Any(p=>area.Contains(p) && !Draft.IsWalkable(p)) ||
            cells.Any(p=>Draft.GetTile(p,DungeonLayer.Props)!=null && Draft.GetTile(p,DungeonLayer.Walls)!=null))
            return Fail("Move the room edge away from objects, entrances and exits.");
        Room=new(Guid.NewGuid().ToString("N"),name,area);
        Message=$"{name} · {area.Width} × {area.Height} tiles";
        return true;
    }

    internal bool Connect(DungeonCell start,DungeonCell end,TerrainBrush floor,int width,bool line,bool keepGround=false)
    {
        var route=DungeonRoute.Find(original,start,end,width);
        if (route==null) return Fail("No clear route at this width. Try a narrower corridor or different endpoints.");
        Passage=route;
        // A newly exposed Town wall end may extend down one cell into the opening.
        CutWalls(route);
        if (route.Any(p=>Draft.GetTile(p,DungeonLayer.Walls)?.WallFaceOf!=null)) CutWalls(route);
        // Preserve both rooms' floors and trim, including existing door thresholds.
        var pavement=route.Where(p=>original.GetTile(p,DungeonLayer.Floor)==null ||
            !keepGround && !original.Rooms.Any(r=>r.Area.Contains(p))).ToArray();
        Paint(floor,pavement);
        if (line && wall!=null) LineCorridor(route,wall);
        if (route.Any(p=>!Draft.IsWalkable(p))) return Fail("A wall face blocks the route. Move the endpoint away from a corner.");
        Message=$"Corridor · {width} wide · {route.Count} floor tiles";
        return true;
    }

    private void CutWalls(HashSet<DungeonCell> route)
    {
        var cuts=route.Select(p=>Draft.GetTile(p,DungeonLayer.Walls)).OfType<DungeonTile>()
            .Where(t=>t.WallFamily!=null).Select(t=>t.WallFaceOf ?? t.Cell).ToHashSet();
        var removed=Draft.Tiles.Where(t=>t.Layer==DungeonLayer.Walls && cuts.Contains(t.WallFaceOf ?? t.Cell)).ToArray();
        Draft.ReplaceTiles(removed.Select(t=>(t.Cell,t.Layer)),[]);
        foreach (var group in removed.GroupBy(t=>(t.AssetId,t.WallFamily)))
        {
            if (group.Key.AssetId is { } id && library.Sheet(id) is { } sheet &&
                library.Families(sheet.Asset).FirstOrDefault(f=>f.Name==group.Key.WallFamily) is { } family)
                DungeonSmartWalls.Refresh(Draft,id,family,group.Select(t=>t.Cell));
        }
    }

    private void LineCorridor(HashSet<DungeonCell> route,BuildingWall style)
    {
        // Render the entire expanded outline first so even a short isolated stretch
        // faces the passage. Keep only wall artwork in empty space outside rooms.
        int w=style.Family.WallProfile!=null ? 2 : 1;
        int up=style.Family.FrontWall?.Horizontal[1]>=0 ? 2 : w;
        var expanded=new HashSet<DungeonCell>();
        foreach (var p in route)
            for(int y=-up;y<=w;y++)
            for(int x=-w;x<=w;x++) expanded.Add(p.Offset(new(x,y)));
        var outline=expanded.Where(p=>TerrainBrush.Directions.Any(d=>!expanded.Contains(p.Offset(d))));
        var shell=new DungeonDefinition {Width=Draft.Width,Height=Draft.Height};
        Trace(shell,style,outline);
        var occupied=original.Objects.SelectMany(o=>o.Footprint(o.Cell)).ToHashSet();
        var lining=new List<DungeonTile>();
        foreach (var t in shell.Tiles)
        {
            var p=t.Cell;
            if (!Draft.Contains(p) || route.Contains(p) || Draft.GetTile(p,DungeonLayer.Floor)!=null ||
                Draft.GetTile(p,DungeonLayer.Walls)!=null || Draft.GetTile(p,DungeonLayer.Props)!=null ||
                p==original.Entrance || p==original.Exit || occupied.Contains(p)) continue;
            lining.Add(new() {Cell=p,Layer=DungeonLayer.Walls,AssetId=style.Art.Id,Index=t.Index});
        }
        if (lining.Count==0) return;
        Draft.ReplaceTiles([],lining);
        Assets.Assets.Add(style.Art);
    }
}
