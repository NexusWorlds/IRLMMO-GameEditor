namespace IRLMMO.GameEditor;

internal sealed class DungeonConnectivity
{
    internal HashSet<DungeonCell> Open { get; }=[];
    internal HashSet<DungeonCell> Locked { get; }=[];
    internal HashSet<DungeonCell> Isolated { get; }=[];
    internal HashSet<DungeonCell> Blocked { get; }=[];
    internal List<(DungeonCell Cell,string Label)> Issues { get; }=[];
    internal string Summary { get; }

    internal DungeonConnectivity(DungeonDefinition map)
    {
        var floor=map.IndexedTiles.Where(t=>t.Layer==DungeonLayer.Floor && map.IsWalkable(t.Cell))
            .Select(t=>t.Cell).ToHashSet();
        var gates=new HashSet<DungeonCell>();
        foreach (var prop in map.Objects.Where(o=>o.BlocksMovement && !(o.OpensCollision && o.StartsOpen)))
        {
            if (prop.OpensCollision) gates.UnionWith(prop.Footprint(prop.Cell));
            else floor.ExceptWith(prop.Footprint(prop.Cell));
        }
        var start=map.Entrance ?? floor.Where(p=>!gates.Contains(p)).OrderBy(p=>p.Y).ThenBy(p=>p.X)
            .Select(p=>(DungeonCell?)p).FirstOrDefault();
        string from=map.Entrance==null ? $"First clear floor at {start}" : $"Entrance at {start}";
        if (start is {} p && floor.Contains(p) && !gates.Contains(p))
        {
            var survey=new DungeonPlaytest(map,p,"Connectivity",survey:true);
            Open=survey.Reachable();
            Locked=survey.PotentialRoute();
            Locked.ExceptWith(Open);
        }
        else if (start is {} entry) Issues.Add((entry,"Blocked entrance"));
        Isolated=new(floor);
        Isolated.ExceptWith(Open);
        Isolated.ExceptWith(Locked);
        if (map.Exit is {} exit && !Open.Contains(exit) && !Locked.Contains(exit)) Issues.Add((exit,"Unreachable exit"));
        foreach (var room in map.Rooms)
            if (!TerrainBrush.Cells(room.Area).Any(cell=>Open.Contains(cell)||Locked.Contains(cell)))
                Issues.Add((room.Area.Center,$"Disconnected room · {room.Name}"));
        var passages=map.IndexedTiles.Where(t=>t.Layer==DungeonLayer.Walls && !t.BlocksMovement)
            .Select(t=>t.Cell).Concat(gates).ToHashSet();
        foreach (var door in passages)
        {
            bool Clear(int i)=>floor.Contains(door.Offset(TerrainBrush.Directions[i]));
            if (!floor.Contains(door) || !(Clear(0) && Clear(2) || Clear(1) && Clear(3)))
            {
                Blocked.Add(door);
                Issues.Add((door,"Check doorway clearance"));
            }
        }
        var left=new HashSet<DungeonCell>(Isolated);
        foreach (var cell in Isolated)
        {
            if (!left.Remove(cell)) continue;
            var queue=new Queue<DungeonCell>();
            queue.Enqueue(cell);
            int count=0;
            while (queue.TryDequeue(out var here))
            {
                count++;
                for (int i=0;i<4;i++)
                {
                    var next=here.Offset(TerrainBrush.Directions[i]);
                    if (left.Remove(next)) queue.Enqueue(next);
                }
            }
            Issues.Add((cell,$"Disconnected floor · {count} tiles"));
        }
        Summary=start==null ? "Paint a floor to check connectivity." :
            $"{from}\n{Open.Count} reachable · {Locked.Count} conditional\n{Isolated.Count} isolated · {Blocked.Count} suspect doors";
    }
}

internal static class DungeonShadows
{
    // The hand-painted cast-shadow sheet has a fading right edge, bottom edge and tip.
    // A union of caster footprints avoids overlapping dark strips on shared edges.
    internal static int Apply(DungeonDefinition map,DungeonAsset? art,bool walls,bool props,DungeonArea? area=null)
    {
        bool InArea(DungeonCell p)=>area?.Contains(p)!=false;
        var old=map.IndexedTiles.Where(t=>t.GeneratedShadow && t.Layer==DungeonLayer.Shadows && InArea(t.Cell)).ToArray();
        var sources=new HashSet<DungeonCell>();
        if (art!=null)
        {
            foreach (var t in map.IndexedTiles)
                if (walls && t.Layer==DungeonLayer.Walls && t.BlocksMovement ||
                    props && t.Layer==DungeonLayer.Props && t.BlocksMovement) sources.Add(t.Cell);
            if (props)
                foreach (var obj in map.Objects.Where(o=>o.Kind==DungeonObjectKind.Prop && !o.IsAnimated))
                    sources.UnionWith(obj.Footprint(obj.Cell));
        }
        var targets=new HashSet<DungeonCell>();
        foreach (var p in sources)
        {
            targets.Add(p.Offset(new(1,0)));
            targets.Add(p.Offset(new(0,1)));
            targets.Add(p.Offset(new(1,1)));
        }
        var next=new List<DungeonTile>();
        foreach (var p in targets)
        {
            if (!InArea(p) || !map.Contains(p) || sources.Contains(p) || map.GetTile(p,DungeonLayer.Floor)==null ||
                map.GetTile(p,DungeonLayer.Walls)?.BlocksMovement==true ||
                map.GetTile(p,DungeonLayer.Shadows) is {GeneratedShadow:false}) continue;
            bool west=sources.Contains(p.Offset(new(-1,0))), north=sources.Contains(p.Offset(new(0,-1)));
            int frame=(west,north) switch {(true,true)=>8,(true,false)=>1,(false,true)=>9,_=>10};
            next.Add(new() {Cell=p,Layer=DungeonLayer.Shadows,AssetId=art!.Id,Index=frame,GeneratedShadow=true});
        }
        if (old.Length!=0 || next.Count!=0) map.ReplaceTiles(old.Select(t=>(t.Cell,t.Layer)),next);
        return art==null ? old.Length : next.Count;
    }
}
