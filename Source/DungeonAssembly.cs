namespace IRLMMO.GameEditor;

internal static class DungeonPrefabs
{
    internal static DungeonArea Bounds(DungeonDefinition map)=>new(default,new(map.Width-1,map.Height-1));
    private static string Fresh()=>Guid.NewGuid().ToString("N");

    // Save a detached snapshot. IDs and coordinates get remapped again on every stamp.
    internal static DungeonDefinition? Capture(DungeonDefinition source,DungeonArea area,string name,out string error)
    {
        var content=DungeonAreaContent.Capture(source,area,out error);
        if (content==null) return null;
        var selected=source.Objects.Where(o=>area.Contains(o.Cell)).ToArray();
        var ids=selected.Select(o=>o.Id).ToHashSet();
        var groups=selected.Where(o=>o.Group.Length>0).Select(o=>o.Group).ToHashSet();
        var fights=selected.Select(o=>o.EncounterId).OfType<string>().Where(s=>s.Length>0).ToHashSet();
        var touches=source.Rules.Count(r=>ids.Contains(r.SourceId)||ids.Contains(r.TargetId)||
            ids.Contains(r.RequiredSwitchId??"")||groups.Contains(r.Group)||fights.Contains(r.SourceId)||fights.Contains(r.TargetId));
        foreach (var o in selected)
            if (o.Passage is {} p && (p.Switch.Length>0 && !ids.Contains(p.Switch) ||
                p.Landing.Length>0 && !ids.Contains(p.Landing) || p.Encounter.Length>0 && !fights.Contains(p.Encounter)))
            {
                error=$"Expand the selection to include the link for {o.Name}.";
                return null;
            }
        if (source.Objects.Any(o=>!ids.Contains(o.Id) && (groups.Contains(o.Group)||fights.Contains(o.EncounterId??""))))
        {
            error="Select the entire enemy group or encounter.";
            return null;
        }
        var prefab=new DungeonDefinition {Id=Fresh(),Name=name,Width=area.Width,Height=area.Height};
        content.Paste(prefab,default,Fresh);
        if (prefab.Tiles.Count+prefab.Objects.Count==0) {error="Select artwork or objects to store.";return null;}
        if (prefab.Rules.Count!=touches || fights.Count!=prefab.Encounters.Count)
        {
            error="Include all linked encounter members, triggers, targets and rule destinations.";
            return null;
        }
        return prefab;
    }
}

internal enum StitchSide { East, South, West, North }

internal sealed class DungeonStitch
{
    internal DungeonDefinition Map {get;}
    internal DungeonArea First {get;}
    internal DungeonArea Second {get;}
    internal DungeonCell From {get;}
    internal DungeonCell To {get;}
    internal string Error {get;}="";
    internal string RouteNote {get;}="";
    internal DungeonConstruction? Connection { get; }
    internal bool Ready=>Connection?.Passage!=null && Error.Length==0;

    internal static DungeonCell EndPoint(DungeonDefinition d,StitchSide side,bool first)
    {
        var marker=first ? d.Exit : d.Entrance;
        if (marker is {} p && d.IsWalkable(p)) return p;
        var face=first ? side : (StitchSide)(((int)side+2)%4);
        var edge=face switch
        {
            StitchSide.West=>new DungeonCell(0,d.Height/2),
            StitchSide.East=>new DungeonCell(d.Width-1,d.Height/2),
            StitchSide.North=>new DungeonCell(d.Width/2,0),
            _=>new DungeonCell(d.Width/2,d.Height-1)
        };
        var used=d.Objects.SelectMany(o=>o.Footprint(o.Cell)).ToHashSet();
        return d.IndexedTiles.Where(t=>t.Layer==DungeonLayer.Floor && d.IsWalkable(t.Cell) && !used.Contains(t.Cell))
            .Select(t=>t.Cell).OrderBy(c=>c.DistanceTo(edge)).FirstOrDefault(edge);
    }

    internal DungeonStitch(DungeonDefinition a,DungeonDefinition b,StitchSide side,int gap,int width,
        DungeonCell from,DungeonCell to,TerrainBrush ground,BuildingWall? walls,DungeonArtLibrary library,
        Func<DungeonDefinition,TerrainBrush,TerrainStroke> stroke)
    {
        if(a.Arena!=null||b.Arena!=null||a.Kind!=b.Kind)throw new InvalidOperationException("Stitch two non-arena maps of the same type.");
        var shift=side switch
        {
            StitchSide.East=>new DungeonCell(a.Width+gap,from.Y-to.Y),
            StitchSide.West=>new DungeonCell(-b.Width-gap,from.Y-to.Y),
            StitchSide.South=>new DungeonCell(from.X-to.X,a.Height+gap),
            _=>new DungeonCell(from.X-to.X,-b.Height-gap)
        };
        var origin=new DungeonCell(Math.Max(0,-shift.X),Math.Max(0,-shift.Y));
        First=DungeonPrefabs.Bounds(a).Offset(origin);
        Second=DungeonPrefabs.Bounds(b).Offset(origin.Offset(shift));
        From=from.Offset(First.Start);
        To=to.Offset(Second.Start);
        int w=Math.Max(First.End.X,Second.End.X)+1, h=Math.Max(First.End.Y,Second.End.Y)+1;
        if (w>1024 || h>1024) throw new InvalidOperationException("Combined dimensions exceed the 1024 × 1024 map limit.");
        if (a.MetersPerTile!=b.MetersPerTile) throw new InvalidOperationException("Match the two maps’ metres per tile before stitching.");
        static string Id()=>Guid.NewGuid().ToString("N");
        Map=Exploration.Duplicate(a,Id());
        Map.Name=a.Name+" + "+b.Name;
        Map.Width=w;
        Map.Height=h;
        var left=DungeonAreaContent.Capture(Map,DungeonPrefabs.Bounds(a),out var error) ?? throw new InvalidOperationException(error);
        if (First.Start!=default) left.Move(Map,First.Start);
        var right=DungeonAreaContent.Capture(b,DungeonPrefabs.Bounds(b),out error) ?? throw new InvalidOperationException(error);
        int rules=Map.Rules.Count;
        right.Paste(Map,Second.Start,Id,ids=>{
            if(b.Stories is not {Length:>0})return;
            Map.Stories=[..Map.Stories??[],..b.Stories.Select(p=>p with{Id=Id(),
                X=p.X+Second.Start.X,Y=p.Y+Second.Start.Y,Target=ids.GetValueOrDefault(p.Target,p.Target)})];
        });
        Map.ValidateStories();
        if (Map.Rules.Count!=rules+b.Rules.Count || Map.Objects.Count!=a.Objects.Count+b.Objects.Count)
            throw new InvalidOperationException("Fix incomplete object and rule links on the second map first.");
        if(a.WorldEvents!=null||b.WorldEvents!=null){
            if(a.Kind!=MapKind.AdventureZone)throw new InvalidOperationException("Stitch event sites into an adventure zone.");
            Map.WorldEvents=[..(a.WorldEvents??[]).Select(p=>p with{X=p.X+First.Start.X,Y=p.Y+First.Start.Y}),
                ..(b.WorldEvents??[]).Select(p=>p with{Id=Id(),X=p.X+Second.Start.X,Y=p.Y+Second.Start.Y})];
        }
        if(b.ProjectSite!=null){
            if(Map.ProjectSite!=null)throw new InvalidOperationException("Keep one project marker on the stitched map.");
            Map.ProjectSite=Exploration.Duplicate(b,Id()).ProjectSite!;
            Map.ProjectSite.X+=Second.Start.X;Map.ProjectSite.Y+=Second.Start.Y;
        }
        Map.Exit=b.Exit?.Offset(Second.Start);
        Map.ExplorationEnabled=a.Enabled() || b.Enabled();
        if (!a.IsWalkable(from) || !b.IsWalkable(to))
        {
            Error="Pick a clear floor tile in each section.";
            return;
        }
        Connection=new(Map,walls,library,stroke);
        if (!Connection.Connect(From,To,ground,width,walls!=null,keepGround:true))
        {
            Error=Connection.Message;
            return;
        }
        if (Map.Entrance is not {} entry || Map.Exit is not {} exit)
        {
            RouteNote="Set an entrance and exit on the combined map to check the full route.";
            return;
        }
        var preview=Connection.Draft;
        preview.Objects.AddRange(Map.Objects);
        preview.Encounters.AddRange(Map.Encounters);
        var test=new DungeonPlaytest(preview,entry,"Stitch",survey:true);
        if (!test.CanWalk(entry)) RouteNote="The entrance is blocked.";
        else if (!test.Reachable().Contains(exit))
            RouteNote=test.PotentialRoute().Contains(exit)
                ? "The exit depends on gates or portal conditions. Playtest the route."
                : "The connector fits, but the exit is still unreachable from the entrance.";
    }

    internal void Create(DungeonProject project,string name)
    {
        if (!Ready || project.Dungeons.Contains(Map)) throw new InvalidOperationException("Choose a valid connection first.");
        Map.Name=name;
        Connection!.Commit(project);
        project.Dungeons.Add(Map);
    }
}
