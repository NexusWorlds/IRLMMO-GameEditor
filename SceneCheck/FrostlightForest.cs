using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    const string Sprig="frostlight.winterberry_sprig", Ice="frostlight.rimeglass_shard", Ember="frostlight.solstice_ember";
    const string WoodId="frostlight_forest";
    static void FrostlightForest()
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var docs=Path.Combine(root,"Docs/Frostlight");
        var snapshot=Path.Combine(root,"App/cache/server-snapshot.json");
        var baseline=ContentFiles.OpenSnapshot(snapshot);
        var world=ContentFiles.OpenSnapshot(snapshot);
        var project=ContentFiles.OpenDraft(Path.Combine(docs,"Frostlight-Linked.draft.json")).Dungeons!;
        var village=project.Dungeons.Single(m=>m.Id=="frostlight_bellrunner");
        var market=project.Dungeons.Single(m=>m.Id=="frostlight_market_preview");
        var library=new DungeonArtLibrary(AppContext.BaseDirectory);
        var images=new DungeonImages(Path.GetFullPath("art-cache"));
        var sheet=library.Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64);
        images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[Path.Combine(root,"art")])!);
        var families=library.Families(sheet.Asset);
        var sets=families.Select(f=>TerrainBrush.Create(sheet.Asset,f)).OfType<TerrainBrush>().ToArray();
        var map=new DungeonDefinition{
            Id=WoodId,Name="Frostlight Forest",Width=49,Height=37,ExplorationEnabled=true,
            Description="Gather in the west grove or defeat its snowfinch. Mine in the east or defeat the ice beetle. A white bear guards the last ember beneath the northern fir. Return south to the village with all three idol reagents.",
            Zone=new(20,30,false),Entrance=new(24,34),Exit=new(28,33),MinimumRecommendedLevel=1,
            MaximumRecommendedLevel=5,RecommendedPartySize=1,TargetMinutes=10
        };
        project.Dungeons.Add(map);
        village.Description+=" The north crossroads lead to Frostlight Forest.";
        // Use the real server catalogue for enemy references and reviewable world item creations.
        Check(WorldReview.CanCreate(baseline),"Refresh the editor snapshot with world creation enabled.");
        void Material(string key,string name,string art,string description)
        {
            var row=JsonNode.Parse(ContentFiles.SerializeRecord(world.Items.Single(i=>i.Id=="wild_herb")).GetRawText())!;
            row["id"]=key;row["name"]=name;row["description"]=description+" One is needed for the Frostlight Idol.";
            row["iconKey"]=world.Items.Single(i=>i.Id==art).IconKey;
            row["maximumStack"]=50;
            var server=row["server"]!;
            server["isTradeable"]=false;server["vendorPurchaseValue"]=0;server["vendorResaleBasisPoints"]=0;
            world.Items.Add(row.Deserialize<Item>(JsonSerializerOptions.Web)!);
        }
        Material(Sprig,"Winterberry Sprig","brightroot","A sprig with red berries that stay warm under snow. Found in the west grove of Frostlight Forest.");
        Material(Ice,"Rimeglass Shard","hollowheart_crystal","A blue sliver that rings like a bell. Found in the east quarry of Frostlight Forest.");
        Material(Ember,"Solstice Ember","crownlight_core","An ember from beneath the northern fir. Defeat the Snowmantle Bear in Frostlight Forest to claim it.");

        static IEnumerable<DungeonCell> RectCells(int x,int y,int w,int h)=>
            TerrainBrush.Cells(new(new(x,y),new(x+w-1,y+h-1)));
        void Fill(string family,int chance,IEnumerable<DungeonCell> area)
        {
            var brush=sets.Single(s=>s.Family.Name==family);
            var paint=new TerrainStroke(map,brush,images,sets,1,brush.Fills,chance,false,1221);
            paint.Add(area);paint.Commit(project);
        }
        Fill("Powder snow",33,RectCells(0,0,49,37));
        var path=new HashSet<DungeonCell>();
        void Trail(int x,int y,int w,int h)=>path.UnionWith(RectCells(x,y,w,h));
        Trail(23,26,3,11);Trail(21,26,7,4);Trail(17,27,15,2);
        Trail(12,28,7,2);Trail(9,26,5,3);Trail(30,26,7,2);Trail(35,24,5,3);
        Trail(9,14,2,9);Trail(8,21,3,6);Trail(37,14,2,9);Trail(38,20,2,5);
        Trail(10,18,5,2);Trail(13,17,4,2);Trail(32,18,6,2);
        Trail(15,13,2,6);Trail(31,11,2,9);
        Trail(15,12,7,2);Trail(20,11,5,2);Trail(25,11,8,2);Trail(23,5,3,8);
        path.UnionWith(RectCells(21,6,7,5).Where(c=>Math.Abs(c.X-24)+Math.Abs(c.Y-8)<=4));
        Trail(26,32,4,3);
        foreach(var cx in new[]{10,38})Trail(cx-1,9,2,7);
        Fill("Hearthstone path",58,path);
        var pond=RectCells(18,15,13,10).Where(p=>Math.Pow((p.X-24)/6.7,2)+Math.Pow((p.Y-19.5)/5.2,2)<=1).ToHashSet();
        Fill("Frozen pond",0,pond);
        var pier=RectCells(23,22,3,5).ToArray();
        Fill("Cedar boards",0,pier);
        var ice=sets.Single(s=>s.Family.Name=="Frozen pond");
        foreach(var (frame,offset) in ice.PatternOffsets){
            var tile=map.GetTile(new DungeonCell(22,17).Offset(offset),DungeonLayer.Floor)!;
            Check(ice.Fills.Contains(tile.Index),"Reflection crossed the shoreline");
            tile.Index=frame;
        }
        void Region(string id,string name,int x,int y,int x2,int y2)=>
            map.Rooms.Add(new(id,name,new DungeonArea(new(x,y),new(x2,y2))));
        Region("grove","Winterberry Grove",3,4,14,20);
        Region("quarry","Rimeglass Quarry",33,4,44,20);
        Region("lake","Mirror Lake",15,14,32,26);
        Region("fir","The Northern Fir",15,0,32,13);
        var used=new HashSet<DungeonCell>();
        var reserve=path.Concat(pond).Concat(pier).ToHashSet();
        reserve.UnionWith(RectCells(22,30,6,6));
        reserve.UnionWith(RectCells(20,4,9,8));
        foreach(var cx in new[]{10,38})reserve.UnionWith(RectCells(cx-3,7,6,11));
        void Put(DungeonObject o)
        {
            foreach(var cell in o.Footprint(o.Cell))
                Check(map.Contains(cell)&&used.Add(cell),$"{o.Name} overlaps at {cell}.");
            map.Objects.Add(o);
        }
        var patterns=families.Where(f=>f.Placeable).ToDictionary(f=>f.Name,f=>f.Pattern!
            .SelectMany((row,y)=>row.Select((frame,x)=>new DungeonSpriteTile(new(x,y),frame))).Where(t=>t.Index>=0).ToArray());
        DungeonObject Art(string style,int x,int y,DungeonObjectKind kind=DungeonObjectKind.Prop,string? id=null,string? name=null)
        {
            var tiles=patterns[style];
            return new(){Id=id??$"ff_{x}_{y}",Kind=kind,Name=name??style,Cell=new(x,y),
                AssetId=sheet.Asset.Id,SpriteIndex=tiles[0].Index,SpriteTiles=tiles.Length>1?tiles:null,BlocksMovement=kind!=DungeonObjectKind.Chest};
        }
        void Decor(string style,int x,int y)=>Put(Art(style,x,y));
        void Monster(string id,string name,string baseId,int x,int y,int level,decimal radius=2.2m,string? encounter=null)
        {
            var template=world.Enemies.Single(e=>e.Id==baseId);
            Check(template.Rank=="standard"&&template.IsEnabled&&template.VisualAssetKey.Length>0,"Use an ordinary enabled enemy.");
            Put(new(){Id=id,Kind=DungeonObjectKind.Enemy,Name=name,ContentId=baseId,Level=level,
                StartsAs=DungeonDisposition.Hostile,Cell=new(x,y),AggroMeters=radius,EncounterId=encounter});
        }
        void Node(string id,string name,string job,int x,int y)
        {
            Put(new(){Id=id,Name=name,Kind=DungeonObjectKind.Harvest,Cell=new(x,y),Interactable=true,Passage=new(),
                Prize=new(){Profession=job,Level=1,Charges=3,Respawn=120,Personal=true,Minimum=0,Maximum=0}});
        }
        void Cache(string id,string title,string item,int x,int y,string encounter="")
        {
            var box=Art("Gift stack",x,y,DungeonObjectKind.Chest,id,title);
            box.Passage=new(){Encounter=encounter};box.Interactable=true;
            box.Prize=new(){Minimum=0,Maximum=0,Lines=[new(){Item=item,Each=true,Guaranteed=true}]};
            box.InteractionVisual=new(){Transition=DungeonTransition.SlideUp,DurationMilliseconds=450,HideWhenOpen=true};
            Put(box);
        }
        // Each thicket has two independent paths to its cache. Opening twice must never close it.
        foreach(var west in new[]{true,false})
        {
            int cx=west?10:38;
            string tag=west?"grove":"quarry",job=west?"herbalism":"mining";
            for(int dx=-5;dx<=3;dx+=2)Decor("Little spruce",cx+dx,5);
            foreach(var dx in new[]{-5,3})
            {
                Decor("Crooked pine",cx+dx,7);
                Decor("Crooked pine",cx+dx,10);
            }
            foreach(var dx in new[]{-5,-3,1,3})Decor(west?"Little spruce":"Snowy boulder",cx+dx,13);
            var barrier=Art(west?"Firewood":"Crystal outcrop",cx-1,13,DungeonObjectKind.Gate,tag+"_seal",
                west?"Harvest a sprig or defeat the Grove Snowfinch":"Mine a seam or defeat the Quarry Beetle");
            barrier.Passage=new(){Style="Custom",Sound="OPEN"};
            barrier.InteractionVisual=new(){Transition=DungeonTransition.SlideDown,DurationMilliseconds=450,HideWhenOpen=true,PassableAtPercent=85};
            Put(barrier);
            Decor("Hanging lantern",cx-3,8);Decor("Hanging lantern",cx+2,8);
            Cache(tag+"_cache",west?"Winterberry Sprig":"Rimeglass Shard",west?Sprig:Ice,cx,9);
            Node(tag+"_left",west?"Winterberry patch":"Rimeglass seam",job,cx-3,16);
            Node(tag+"_right",west?"Winterberry patch":"Rimeglass seam",job,cx+2,17);
            Monster(tag+"_guard",west?"Grove Snowfinch":"Quarry Beetle",west?"bird_snow":"beetle_ice",cx+(west?-3:3),19,west?2:3);
            foreach(var suffix in new[]{"left","right","guard"})
                map.Rules.Add(new(){Id=tag+"_open_"+suffix,SourceId=tag+"_"+suffix,TargetId=barrier.Id,
                    Trigger=suffix=="guard"?DungeonTrigger.EnemyDefeated:DungeonTrigger.Interact,Action=DungeonAction.Open});
        }
        map.Encounters.Add(new(){Id="north_fir",Name="The Northern Fir"});
        Decor("Frostlight fir",22,0);
        Cache("fir_cache","Solstice Ember",Ember,24,5,"north_fir");
        Monster("snowmantle","Snowmantle Bear","bear_white",24,8,5,3.4m,"north_fir");
        Decor("Ribbon lamp",21,4);Decor("Ribbon lamp",26,4);
        Decor("Winter oak",16,4);Decor("Winter oak",30,4);
        Decor("Holly",20,6);Decor("Holly",28,6);
        Decor("Ribbon lamp",19,10);Decor("Ribbon lamp",29,10);
        Decor("Crossroads",22,10);
        Decor("Ribbon lamp",21,24);Decor("Ribbon lamp",27,24);
        Decor("Hanging lantern",22,30);Decor("Hanging lantern",26,30);
        Decor("Waymarker",27,32);
        Decor("Snowman",19,30);
        Decor("Crossroads",26,27);
        Decor("Firewood",29,30);
        Decor("Winter oak",3,24);Decor("Winter oak",42,24);
        Decor("Crystal outcrop",32,23);Decor("Winterberry",15,24);
        Decor("Hanging lantern",12,24);Decor("Hanging lantern",36,24);
        Node("south_herb","Snowdrop bed","herbalism",18,28);
        Node("west_herb","Snowdrop bed","herbalism",13,22);
        Node("south_ore","Glacier vein","mining",31,28);
        Node("east_ore","Glacier vein","mining",35,22);
        Monster("west_wolf","Frostpine Wolf","gray_wolf",10,24,2);
        Monster("east_wolf","Frostpine Wolf","gray_wolf",38,24,2);
        Monster("lake_beetle","Bluebell Beetle","beetle_ice",31,16,3);
        Monster("lake_bird","Frostwing Finch","bird_snow",17,16,2);
        Monster("ridge_wolf","Frostpine Wolf","gray_wolf",20,12,3);
        Monster("ridge_bird","Frostwing Finch","bird_snow",28,12,2);
        // Keep all approaches open. Pack the outer groves with a fixed seed for repeatable exports.
        foreach(var o in map.Objects.Where(o=>o.Kind is DungeonObjectKind.Harvest or DungeonObjectKind.Enemy))
            reserve.UnionWith(RectCells(o.Cell.X-1,o.Cell.Y-1,3,3));
        var random=new Random(7821);
        foreach(var style in new[]{"Blue spruce","Crooked pine","Little spruce","Snowy boulder","Winterberry","Holly"})
        {
            int budget=style switch{"Blue spruce"=>52,"Crooked pine"=>40,"Little spruce"=>33,"Snowy boulder"=>14,"Holly"=>13,_=>20};
            var locations=RectCells(0,0,map.Width,map.Height).OrderBy(_=>random.Next());
            foreach(var c in locations){
                if(budget==0)break;
                var prop=Art(style,c.X,c.Y);
                var cells=prop.Footprint(c).ToArray();
                if(cells.Any(p=>!map.Contains(p)||used.Contains(p)||reserve.Contains(p)))continue;
                Put(prop);budget--;
            }
        }
        MapTravel.Pair(village,new(16,4),map,new(24,31));
        // Stable endpoint IDs let a new forest export match an earlier export of the village.
        var north=village.Objects.Single(o=>o.Passage?.ToMap==map.Id);
        var south=map.Objects.Single(o=>o.Passage?.ToMap==village.Id);
        static void StableLink(DungeonDefinition d,DungeonObject o,string id,string other)
        {
            d.Objects.Remove(o);
            d.Objects.Add(new(){Id=id,Cell=o.Cell,Kind=o.Kind,Name=o.Name,Interactable=true,Passage=o.Passage! with{Landing=other}});
        }
        StableLink(village,north,"village_to_forest","forest_to_village");
        StableLink(map,south,"forest_to_village","village_to_forest");
        const string file="Frostlight-Forest.draft.json";
        var awards=MainWindow.SnapshotAwards(baseline);
        ContentFiles.SaveDraft(file,baseline,world,dungeons:project,achievements:awards);
        var draft=ContentFiles.OpenDraft(file);
        var saved=draft.Dungeons!;
        var forest=saved.Dungeons.Single(m=>m.Id==WoodId);
        var edits=WorldReview.Build(draft.Baseline,draft.Working,saved.Dungeons,awards);
        foreach(var group in edits)Console.WriteLine(group.Caption+" "+group.Reason);
        Check(edits.Count==3&&edits.All(g=>g.Reason==null&&g.Edits is [{Kind:"item",Field:"create"}]),"Unexpected publication changes");
        var android=Path.GetFullPath(Path.Combine(root,"../IRLMMO.Android"));
        WorldReview.CheckPackInputs(WorldReview.Combine(edits),android,new IconCatalogue(android));
        Check(ContentFiles.Compare(draft.Baseline,draft.Working).Count==3,"Unexpected world changes");
        foreach(var d in saved.Dungeons){
            var issues=DungeonFiles.Check(d,saved,draft.Working,images);
            Check(issues.Count==0,string.Join("\n",issues));
            DungeonFiles.Export(d.Id+".zip",d,saved,draft.Baseline,draft.Working,images);
        }
        CheckHarvestSprites(android);
        var canvas=new DungeonCanvas{Dungeon=forest,Playtest=new DungeonPlaytest(forest,south.Cell),Artwork=(id,frame)=>images.Tile(sheet.Asset,frame)};
        canvas.Measure(new Size(1580,1200));canvas.Arrange(new Rect(0,0,1580,1200));canvas.Fit();
        Shot(canvas,1580,1200,"Frostlight-Forest.png");
        Console.WriteLine($"Forest {forest.Objects.Count} placements, {forest.Tiles.Count} tiles.");
        CheckForest(saved,forest);
    }

    static void CheckHarvestSprites(string android)
    {
        using var zip=ZipFile.OpenRead(WoodId+".zip");
        using var stream=zip.Entries.Single(e=>e.FullName.StartsWith("assets/harvest_")).Open();
        using var buffer=new MemoryStream();
        stream.CopyTo(buffer);
        buffer.Position=0;
        var atlas=BitmapFrame.Create(buffer,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        using var data=zip.GetEntry("dungeon.json")!.Open();
        using var layout=JsonDocument.Parse(data);
        var map=layout.RootElement.GetProperty("dungeon");
        var nodes=map.GetProperty("objects").EnumerateArray().Where(o=>o.GetProperty("kind").GetInt32()==10).ToArray();
        Check(atlas.PixelWidth==384&&atlas.PixelHeight==192&&nodes.Length==8,"Unexpected harvest sheet");
        static byte[] Pixels(BitmapSource image){
            var result=new byte[192*192*4];
            new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0).CopyPixels(result,192*4,0);
            return result;
        }
        foreach(var (job,name,index) in new[]{("mining","ore",0),("herbalism","herb",1)}){
            var path=Path.Combine(android,"app/src/main/res/drawable-nodpi/resource_node_"+name+".png");
            var original=BitmapFrame.Create(new Uri(path),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var frame=new CroppedBitmap(atlas,new Int32Rect(index*192,0,192,192));
            Check(Pixels(original).SequenceEqual(Pixels(frame)),"Client and editor differ for "+job);
            Check(nodes.Count(o=>o.GetProperty("prize").GetProperty("profession").GetString()==job&&
                o.GetProperty("spriteIndex").GetInt32()==index)==4,"Bad automatic frame for "+job);
        }
        Console.WriteLine("PASS both exported node frames match Android source pixels.");
    }

    static void CheckForest(DungeonProject project,DungeonDefinition forest)
    {
        var village=project.Dungeons.Single(m=>m.Id=="frostlight_bellrunner");
        var north=village.Objects.Single(o=>o.Id=="village_to_forest");
        var south=forest.Objects.Single(o=>o.Id=="forest_to_village");
        var byId=forest.Objects.ToDictionary(o=>o.Id);
        var spawn=south.Cell;
        var home=new DungeonPlaytest(village,village.Entrance!.Value);
        var test=new DungeonPlaytest(forest,spawn);
        home.CrossMap=o=>o.Passage?.Landing==south.Id&&test.Arrive(spawn);
        Check(home.Reachable().Contains(north.Cell)&&home.Arrive(north.Cell)&&home.Interact(north.Id),"Village route");
        Check(test.Reachable().Contains(forest.Exit!.Value),"Forest exit unreachable");
        Check(forest.Objects.Count(o=>o.Kind==DungeonObjectKind.Harvest)==8,"Node count");
        Check(forest.Objects.Count(o=>o.Kind==DungeonObjectKind.Enemy)==9,"Enemy count");
        Check(forest.Objects.Where(o=>o.Kind is DungeonObjectKind.Harvest or DungeonObjectKind.Enemy)
            .All(o=>test.Reachable().Contains(o.Cell)),"Inaccessible node or enemy");
        var caches=forest.Objects.Where(o=>o.Kind==DungeonObjectKind.Chest).ToArray();
        Check(caches.SelectMany(c=>c.Prize!.Draw(_=>true,_=>0)).Where(d=>d.Quantity==1&&d.Line.Guaranteed&&d.Line.Each)
            .Select(d=>d.Line.Item).Order().SequenceEqual(new[]{Sprig,Ice,Ember}.Order()),"Guaranteed personal grants");
        foreach(var mode in new[]{"left","right","guard"})
        {
            test=new DungeonPlaytest(forest,spawn);
            test.CrossMap=o=>o.Passage?.Landing==north.Id&&home.Arrive(north.Cell);
            foreach(var tag in new[]{"grove","quarry"}){
                var box=byId[tag+"_cache"];
                var source=byId[tag+"_"+mode];
                Check(!test.Reachable().Any(c=>c.DistanceTo(box.Cell)<=2),"Early access "+box.Id);
                Check(test.Arrive(source.Cell),"Unreachable "+source.Id);
                if(mode=="guard"){
                    Check(test.PendingFight?.Id==source.Id||test.Engage(source.Id),"Missing fight "+source.Id);
                    test.ResolveFight();
                }else Check(test.Interact(source.Id)&&!test.Interact(source.Id),"Harvest or cooldown "+source.Id);
                test.AdvanceTime(test.TimeMilliseconds+1000);
                Check(test.Reachable().Contains(box.Cell),"Cache blocked after "+source.Id);
                Check(test.Arrive(box.Cell)&&test.Interact(box.Id)&&!test.Interact(box.Id),"Claim "+box.Id);
            }
            Check(test.Arrive(byId["fir_cache"].Cell)&&!test.Interact("fir_cache"),"Ember before bear");
            Check(test.Arrive(byId["snowmantle"].Cell)&&test.PendingFight?.Id=="snowmantle","Missing bear");
            test.ResolveFight();
            Check(test.Arrive(byId["fir_cache"].Cell)&&test.Interact("fir_cache")&&!test.Interact("fir_cache"),"Bear cache");
            Check(test.Arrive(spawn)&&test.Interact(south.Id)&&home.Player==north.Cell&&home.Interact(north.Id),"Return trip");
            Check(test.Arrive(byId["grove_cache"].Cell)&&!test.Interact("grove_cache"),"Duplicate after return");
        }
        // A complete walk, using only movement and interactions. Take both gathering shortcuts.
        test=new DungeonPlaytest(forest,spawn);
        test.CrossMap=o=>o.Id==south.Id&&home.Arrive(north.Cell);
        var steps=0;
        foreach(var key in new[]{"grove_right","grove_cache","snowmantle","fir_cache","quarry_left","quarry_cache",south.Id}){
            var target=byId[key].Cell;
            var queue=new Queue<DungeonCell>();
            var prior=new Dictionary<DungeonCell,DungeonCell>{{test.Player,test.Player}};
            queue.Enqueue(test.Player);
            while(queue.TryDequeue(out var at)&&at!=target)
                foreach(var direction in TerrainBrush.Directions.Take(4)){
                    var next=at.Offset(direction);
                    if(test.CanWalk(next)&&next!=forest.Exit&&prior.TryAdd(next,at))queue.Enqueue(next);
                }
            Check(prior.ContainsKey(target),"No walking route to "+key);
            var path=new Stack<DungeonCell>();
            for(var at=target;at!=test.Player;at=prior[at])path.Push(at);
            while(path.TryPop(out var next)){
                test.Move(new(next.X-test.Player.X,next.Y-test.Player.Y));
                Check(test.Player==next,"Stuck before "+key);
                steps++;
                while(test.PendingFight is {} fight){
                    Check(!fight.Id.EndsWith("_guard"),"Gathering route forces a guard fight");
                    test.ResolveFight();
                }
            }
            if(key=="snowmantle")Check(test.Objects[key].Defeated,"Bear still active");
            else Check(test.Interact(key),"Walking interaction "+key);
            test.AdvanceTime(test.TimeMilliseconds+1000);
        }
        Console.WriteLine($"PASS {steps} walking steps, forest access, links, alternate harvests and fights, cooldowns, three personal rewards and no repeat claims.");
    }
}
