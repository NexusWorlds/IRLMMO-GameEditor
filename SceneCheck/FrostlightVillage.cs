using System.IO;
using System.Windows;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    // Run in a scratch folder so the example can never replace an actively edited draft.
    static void FrostlightVillage()
    {
        var library=new DungeonArtLibrary(AppContext.BaseDirectory);
        var images=new DungeonImages(Path.GetFullPath("art-cache"));
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../art"));
        var sheet=library.Sheets.Single(s=>s.Pack=="Frostlight" && s.Width==64);
        images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[root])!);
        var families=library.Families(sheet.Asset);
        var sets=families.Select(f=>TerrainBrush.Create(sheet.Asset,f)).OfType<TerrainBrush>().ToArray();
        var map=new DungeonDefinition {
            Id="frostlight_bellrunner",Name="Frostlight Village",Width=34,Height=24,
            Description="The Bellrunner leaves at first light. Find three lost parcels by the cottage, the market and the frozen pond. Meet the sleigh at the north trail.",
            Entrance=new(16,22),Exit=new(16,1),ExplorationEnabled=true,TargetMinutes=5,
            MinimumRecommendedLevel=1,MaximumRecommendedLevel=50,RecommendedPartySize=1
        };
        var project=new DungeonProject {Dungeons={map}};
        static DungeonArea Area(int x,int y,int w,int h)=>new(new(x,y),new(x+w-1,y+h-1));
        static IEnumerable<DungeonCell> Box(int x,int y,int w,int h)=>TerrainBrush.Cells(Area(x,y,w,h));
        void Fill(string style,int chance,IEnumerable<DungeonCell> cells)
        {
            var brush=sets.Single(s=>s.Family.Name==style);
            var stroke=new TerrainStroke(map,brush,images,sets,1,brush.Fills,chance,false,1212);
            stroke.Add(cells);
            stroke.Commit(project);
        }
        Fill("Powder snow",30,Box(0,0,34,24));
        var square=Box(10,5,14,11).Where(c=>Math.Abs(c.X-16.5)+Math.Abs(c.Y-10)<=9)
            .Except(Box(14,7,6,6));
        Fill("Hearthstone path",24,square.Concat(Box(15,0,4,6)).Concat(Box(15,15,4,9))
            .Concat(Box(5,6,3,5)).Concat(Box(5,9,8,3))
            .Concat(Box(22,8,9,3)).Concat(Box(24,6,7,3))
            .Concat(Box(7,10,2,8)).Concat(Box(7,17,10,2))
            .Concat(Box(18,16,4,2)).Concat(Box(20,13,2,4)));
        Fill("Cedar boards",0,Box(19,0,5,4));
        Fill("Frozen pond",35,Box(23,14,9,8).Where(c=>Math.Abs(c.X-27)+Math.Abs(c.Y-17.5)<7));
        Check(project.Assets.Count==1,"This example must use only the bundled Frostlight sheet.");
        var occupied=new HashSet<DungeonCell>();
        void Place(string name,int x,int y,string? parcel=null)
        {
            var family=families.Single(f=>f.Name==name && f.Placeable);
            var pieces=family.Pattern!.SelectMany((row,j)=>row.Select((frame,i)=>new DungeonSpriteTile(new(i,j),frame)))
                .Where(t=>t.Index>=0).ToArray();
            var o=new DungeonObject{
                Id=$"village_{x}_{y}",Name=parcel??name,Cell=new(x,y),AssetId=sheet.Asset.Id,
                Kind=parcel==null?DungeonObjectKind.Prop:DungeonObjectKind.Rescue,
                SpriteIndex=pieces[0].Index,SpriteTiles=pieces.Length>1?pieces:null,
                BlocksMovement=parcel==null && family.BlocksMovement,Interactable=parcel!=null,Objective=parcel!=null,
                Passage=parcel==null?null:new(){Style="Pickup"},
                InteractionVisual=parcel==null?null:new(){Transition=DungeonTransition.Fade,
                    DurationMilliseconds=DungeonInteractionVisual.RescueFadeMs,HideWhenOpen=true}
            };
            foreach (var p in o.Footprint(o.Cell))
                Check(map.Contains(p)&&occupied.Add(p),$"{name} overlaps at {p}");
            map.Objects.Add(o);
        }
        void Group(string name,params (int x,int y)[] at)
        {
            foreach(var p in at) Place(name,p.x,p.y);
        }
        Place("Frostlight fir",15,7);
        Group("Ribbon lamp",(13,5),(20,5),(13,12),(20,12),(14,18),(19,18));
        Group("Holly",(14,11),(19,11),(15,12),(18,12));
        Place("Bellrunner sleigh",20,1);
        Group("Hanging lantern",(14,0),(19,1),(31,6),(5,16),(9,16),(22,16));
        Place("Crossroads",19,4);
        Place("Waymarker",14,21);
        Place("Hearth cottage",4,2);
        Place("Firewood",2,6);
        Place("Snowman",9,6);
        Group("Gift market",(24,4),(28,4));
        Place("Village well",6,15);
        Place("Winter oak",2,13);
        Place("Winter oak",28,11);
        Place("Snowman",24,12);
        Group("Crystal outcrop",(22,20),(32,17),(3,20));
        Group("Blue spruce",(0,0),(10,0),(24,0),(31,0),(0,9),(10,20),(31,20),(19,20));
        Group("Crooked pine",(29,0),(32,12),(0,17),(8,21),(5,19),(21,4),(26,21));
        Group("Little spruce",(0,5),(5,12),(10,13),(1,21),(13,22),(28,22));
        Group("Snowy boulder",(32,15),(10,15),(5,22));
        Group("Winterberry",(2,5),(9,5),(11,4),(1,14),(4,17),(8,19),(12,19),(22,10),(31,13),(20,18),(30,23));
        Group("Holly",(4,1),(8,7),(9,13),(13,4),(32,5),(25,11),(22,19));
        Place("Parcels",4,8,"The baker's parcel");
        Place("Parcels",27,7,"The toymaker's parcel");
        Place("Parcels",29,16,"The skater's parcel");
        foreach(var (name,area) in new[]{
            ("Starfall Square",Area(10,5,13,11)),("Hearth Lane",Area(0,0,10,12)),
            ("Bellrunner Landing",Area(14,0,10,5)),("Ribbon Market",Area(24,3,8,8)),
            ("Winterwell",Area(0,12,10,12)),("Mirror Pond",Area(23,11,11,13))})
            map.Rooms.Add(new($"area_{map.Rooms.Count}",name,area){NoFog=true});
        foreach (var (name,area) in new[]{
            ("Frostlight fir and lamps",Area(13,5,8,9)),("Cottage and woodpile",Area(0,0,9,8)),
            ("Bellrunner landing",Area(19,0,5,4)),("Ribbon stalls",Area(24,4,7,3))})
            project.Prefabs.Add(DungeonPrefabs.Capture(map,area,name,out var problem)??throw new Exception(problem));
        var world=ContentFiles.OpenSnapshot(Path.Combine(AppContext.BaseDirectory,"starter-content.json"));
        const string file="Frostlight-Village.draft.json";
        if (File.Exists(file)) throw new IOException("Run --frostlight in a new scratch folder to preserve the existing village draft.");
        ContentFiles.SaveDraft(file,world,world,dungeons:project);
        var draft=ContentFiles.OpenDraft(file);
        var saved=draft.Dungeons!;
        var village=saved.Dungeons.Single();
        var errors=DungeonFiles.Check(village,saved,draft.Working,images);
        Check(errors.Count==0,string.Join("\n",errors));
        var routes=new DungeonConnectivity(village);
        Console.WriteLine(routes.Summary);
        Check(routes.Open.Contains(village.Exit!.Value) && routes.Isolated.Count==0,"Disconnected snow");
        var pond=sets.Single(s=>s.Family.Name=="Frozen pond");
        Check(village.Tiles.Count(t=>pond.PatternOffsets.ContainsKey(t.Index))==16,"Lost pond reflection");
        var play=new DungeonPlaytest(village,village.Entrance!.Value);
        var canvas=new DungeonCanvas {Dungeon=village,Playtest=play,Artwork=(id,i)=>images.Tile(sheet.Asset,i)};
        canvas.Measure(new Size(1396,996));canvas.Arrange(new Rect(0,0,1396,996));canvas.Fit();
        Shot(canvas,1396,996,"Frostlight-Village.png");
        var items=village.Objects.Where(o=>o.Objective).ToArray();
        Check(items.Length==3 && saved.Prefabs.Count==4,"Missing parcels or prefabs");
        foreach(var first in items)
        foreach(var second in items.Where(o=>o!=first))
        {
            play=new DungeonPlaytest(village,village.Entrance.Value);
            WalkTo(village.Exit.Value);
            Check(!play.Exited,"Left without parcels");
            var last=items.Single(o=>o!=first && o!=second);
            foreach(var item in new[]{first,second,last})
            {
                WalkTo(item.Cell);
                Check(play.Interact(item.Id) && !play.Interact(item.Id),"Collection failed for "+item.Name);
                WalkTo(village.Exit.Value);
                Check(play.Exited==(item==last),"Exit state after "+item.Name);
            }
        }
        DungeonFiles.Export("Frostlight-check.zip",village,saved,world,world,images);
        Console.WriteLine($"PASS {village.Objects.Count} placements, {saved.Prefabs.Count} prefabs, all six parcel orders and export.");

        void WalkTo(DungeonCell target)
        {
            var q=new Queue<DungeonCell>();
            var prior=new Dictionary<DungeonCell,DungeonCell>{{play.Player,play.Player}};
            q.Enqueue(play.Player);
            while(q.TryDequeue(out var p)&&p!=target)
                foreach(var d in TerrainBrush.Directions.Take(4)){
                    var next=p.Offset(d);
                    if(play.CanWalk(next)&&prior.TryAdd(next,p))q.Enqueue(next);
                }
            var path=new Stack<DungeonCell>();
            for(var p=target;p!=play.Player;p=prior[p])path.Push(p);
            while(path.TryPop(out var step))play.Move(new(step.X-play.Player.X,step.Y-play.Player.Y));
            Check(play.Player==target,"Walk failed at "+target);
        }
    }
}
