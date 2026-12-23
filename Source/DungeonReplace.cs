namespace IRLMMO.GameEditor;

internal sealed partial class DungeonConstruction
{
    internal int MatchCount { get; private set; }
    internal bool Replace(DungeonCell point,DungeonLayer layer,DungeonArea? limit,
        IReadOnlyList<TerrainBrush> materials,TerrainBrush? target,DungeonTile frame,bool exact)
    {
        var sample=original.GetTile(point,layer);
        if (sample==null) return Fail($"Click existing artwork on {layer}.");
        if (limit?.Contains(point)==false) return Fail("Click inside the selected rectangle.");
        if (wall!=null)
        {
            if (sample.WallFamily==null) return Fail("Click a smart wall to replace its style.");
            var group=original.IndexedTiles.Where(t=>t.Layer==layer && t.AssetId==sample.AssetId &&
                t.WallFamily==sample.WallFamily).ToArray();
            bool Included(DungeonTile t)=>limit?.Contains(t.Cell)!=false;
            if (group.Any(t=>t.WallFaceOf is {} anchor && Included(t)!=(limit?.Contains(anchor)!=false)))
                return Fail("Include both parts of each wall in the rectangle.");
            var chosen=group.Where(Included).ToArray();
            Draft.ReplaceTiles(chosen.Select(t=>(t.Cell,t.Layer)),[]);
            if (sample.AssetId is {} id && library.Sheet(id) is {} sheet &&
                library.Families(sheet.Asset).FirstOrDefault(f=>f.Name==sample.WallFamily) is {} prior)
                DungeonSmartWalls.Refresh(Draft,id,prior,chosen.Select(t=>t.Cell));
            var anchors=chosen.Where(t=>t.WallFaceOf==null).ToArray();
            Trace(Draft,wall,anchors.Select(t=>t.Cell));
            foreach (var t in anchors)
                if (Draft.GetTile(t.Cell,layer) is {} next) next.CollisionOverride=t.CollisionOverride;
            Assets.Assets.Add(wall.Art);
            MatchCount=anchors.Length;
        }
        else
        {
            if (sample.WallFamily!=null) return Fail("Choose a smart wall set to change connected walls.");
            var candidates=materials.Where(m=>m.Matches(sample)).ToArray();
            var style=exact ? null : candidates.FirstOrDefault();
            if (!exact && candidates.Length>1) return Fail("This fill belongs to several sets. Pick a distinctive edge.");
            var matches=original.IndexedTiles.Where(t=>t.Layer==layer && t.WallFamily==null &&
                (style?.Matches(t) ?? (t.AssetId==sample.AssetId && t.Index==sample.Index)));
            var cells=new HashSet<DungeonCell>();
            if (style==null) cells.UnionWith(matches.Select(t=>t.Cell));
            else
            {
                // Different banks can share the same water. Only include shared fill connected
                // to a distinctive tile of this style, even when the selection cuts off the bank.
                var others=materials.Where(m=>m!=style && m.Art.Id==style.Art.Id && m.Layer==layer).ToArray();
                var shared=new HashSet<DungeonCell>();
                foreach (var t in matches)
                    if (others.Any(m=>m.Matches(t))) shared.Add(t.Cell);
                    else cells.Add(t.Cell);
                if (shared.Count>0)
                {
                    var queue=new Queue<DungeonCell>(cells);
                    while (shared.Count>0 && queue.TryDequeue(out var p))
                        for (int i=0;i<4;i++)
                        {
                            var adjacent=p.Offset(TerrainBrush.Directions[i]);
                            if (shared.Remove(adjacent)) {cells.Add(adjacent);queue.Enqueue(adjacent);}
                        }
                }
            }
            var points=cells.Where(p=>limit?.Contains(p)!=false).ToArray();
            MatchCount=points.Length;
            if (target!=null && !exact)
            {
                if (target.Layer!=layer) return Fail("Choose a replacement on the same layer.");
                Paint(target,points);
            }
            else
            {
                var replacements=points.Select(p=>new DungeonTile
                {
                    Cell=p,Layer=layer,AssetId=frame.AssetId,Index=frame.Index,Animation=frame.Animation,
                    CollisionOverride=original.GetTile(p,layer)?.CollisionOverride ?? frame.CollisionOverride,
                    ImpassableTerrain=frame.ImpassableTerrain,WalkableSurface=frame.WalkableSurface,
                    ShadowOverWalls=frame.ShadowOverWalls
                }).ToArray();
                Draft.ReplaceTiles([],replacements);
            }
        }
        if (original.Objects.SelectMany(o=>o.Footprint(o.Cell)).Concat(new[]{original.Entrance,original.Exit}.OfType<DungeonCell>())
            .Any(p=>original.IsWalkable(p) && !Draft.IsWalkable(p)))
            return Fail("This would block an object, entrance or exit. Narrow the selection or move that placement first.");
        Message=$"{MatchCount} matches on {layer}. Review the preview, then apply or cancel.";
        return MatchCount>0;
    }
}
