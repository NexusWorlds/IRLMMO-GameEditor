namespace IRLMMO.GameEditor;

internal static class DungeonRoute
{
    internal const int MaxWidth=16;
    // A* over brush centres. Test the whole cross section at bends as well as on straights.
    // Prefer an existing doorway to cutting another hole in the same wall.
    internal static HashSet<DungeonCell>? Find(DungeonDefinition map,DungeonCell start,DungeonCell end,int width)
    {
        var avoid = map.Objects.SelectMany(o=>o.Footprint(o.Cell)).ToHashSet();
        foreach (var room in map.Rooms)
            if (!room.Area.Contains(start) && !room.Area.Contains(end))
                avoid.UnionWith(TerrainBrush.Cells(room.Area));
        var costs = new Dictionary<DungeonCell,int>();
        int Cost(DungeonCell p)
        {
            if (!map.Contains(p)) return -1;
            if (costs.TryGetValue(p,out int value)) return value;
            int cost=10;
            foreach (var c in TerrainBrush.Cells(TerrainBrush.Footprint(p,width)))
            {
                var floor=map.GetTile(c,DungeonLayer.Floor);
                var wall=map.GetTile(c,DungeonLayer.Walls);
                if (!map.Contains(c) || avoid.Contains(c) || floor?.BlocksMovement==true ||
                    map.GetTile(c,DungeonLayer.Props)!=null || map.GetTile(c,DungeonLayer.FloorOverlay)?.BlocksMovement==true ||
                    wall is { WallFamily:null, BlocksMovement:true })
                    return costs[p]=-1;
                if (wall?.BlocksMovement==true) cost=50;
            }
            return costs[p]=cost;
        }
        if (Cost(start)<0 || Cost(end)<0) return null;
        var open=new PriorityQueue<(DungeonCell Cell,int Cost),(int Estimate,int Distance)>();
        var best=new Dictionary<DungeonCell,int> { [start]=0 };
        var parent=new Dictionary<DungeonCell,DungeonCell>();
        open.Enqueue((start,0),(0,0));
        while(open.TryDequeue(out var node,out _))
        {
            var p=node.Cell;
            if (node.Cost!=best[p]) continue;
            if (p==end)
            {
                var passage=new HashSet<DungeonCell>();
                while (true)
                {
                    passage.UnionWith(TerrainBrush.Cells(TerrainBrush.Footprint(p,width)));
                    if (p==start) return passage;
                    p=parent[p];
                }
            }
            for (int i=0;i<4;i++)
            {
                var direction=TerrainBrush.Directions[i];
                var next=p.Offset(direction);
                int step=Cost(next);
                if (step<0) continue;
                int turn=parent.TryGetValue(p,out var prev) && prev.Offset(direction)!=p ? 14 : 0;
                int score=node.Cost+step+turn;
                if (best.TryGetValue(next,out int old) && score>=old) continue;
                best[next]=score;
                parent[next]=p;
                int d=next.DistanceTo(end);
                open.Enqueue((next,score),(score+d*10,d));
            }
        }
        return null;
    }
}
