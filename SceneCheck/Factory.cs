using System.IO;
using System.Text.Json;
using IRLMMO.Authoring;
using IRLMMO.GameEditor;
using Cell=IRLMMO.GameEditor.DungeonCell;
using Layer=IRLMMO.GameEditor.DungeonLayer;

internal partial class SceneCheck
{
    // Compose from native stamps, then exercise the actual map validator, simulator and exporter.
    static void Factory(string folder,string source,string output){
        var draft=ContentFiles.OpenDraft(Path.Combine(folder,"drafts","Workspace.draft.json"));
        var project=draft.Dungeons!;
        var images=FestivalMapUpload.Images(folder);
        foreach(var prefix in new[]{"companion_pet_","world_boss_pet_cage_"}){
            bool gift=prefix.StartsWith("world");
            if(draft.Working.Items.Any(t=>t.Id==prefix+"buttons"))continue;
            var data=JsonSerializer.SerializeToNode(draft.Working.Items.Single(t=>t.Id==prefix+"gingerbrute"),JsonSerializerOptions.Web)!;
            data["id"]=prefix+"buttons";
            data["name"]=gift?"Buttons' Present":"Buttons";
            data["description"]=gift?"Open this present to welcome Buttons to your companions.":"The last inspector of the Frozen Toy Factory.";
            data["server"]!["bindingRule"]="bind_on_pickup";
            data["server"]!["isTradeable"]=false;
            draft.Working.Items.Add(data.Deserialize<Item>(JsonSerializerOptions.Web)!);
        }
        var input=JsonSerializer.Deserialize<DungeonProject>(File.ReadAllText(source),JsonSerializerOptions.Web)!;
        var atlas=input.Assets.Single();
        if(!project.Assets.Any(t=>t.Id==atlas.Id))project.Assets.Add(atlas);
        var map=new DungeonDefinition{Id="frozen_toy_factory",Name="Frozen Toy Factory",Width=78,Height=163,
            Entrance=new(53,160),Exit=new(23,0),MinimumRecommendedLevel=1,MaximumRecommendedLevel=50,
            TargetMinutes=30,RecommendedPartySize=5,CombatLevel=50,FrostlightTokens=20,ExplorationEnabled=true,
            FirstClearItem="world_boss_pet_cage_buttons",
            PartyPolicy=new(){Type="Seasonal",Minimum=5,Tanks=1,HealerOrSupport=1},
            Description="Climb the pass to find Buttons. Pull both levers in each workshop and defeat the guards to ring the dispatch bell."};
        var pages=new List<MapStory>();
        Cell[] origins=[new(36,132),new(33,92),new(11,45),new(1,0)];
        Dictionary<string,string>[] ids=new Dictionary<string,string>[4];
        int next=0;
        for(int i=0;i<4;i++){
            var room=input.Dungeons.Single(m=>m.Id.EndsWith("0"+i));
            var corner=origins[i];
            var stamp=DungeonAreaContent.Capture(room,DungeonPrefabs.Bounds(room),out var why);
            Check(stamp!=null,why);
            stamp!.Paste(map,corner,()=>"part_"+(++next),keys=>ids[i]=keys);
            foreach(var p in WorkshopStories("0"+i)){
                pages.Add(p.Trigger=="arrival"&&i>0 ? p with{Trigger="area",X=room.Entrance!.Value.X+corner.X-5,
                    Y=corner.Y+room.Height-3,Width=11,Height=3} :
                    p.Trigger=="area"?p with{X=p.X+corner.X,Y=p.Y+corner.Y}:p with{Target=ids[i].GetValueOrDefault(p.Target,p.Target)});
            }
            if(i==0)continue;
            map.Rules.RemoveAll(r=>r.TargetId==ids[i]["gate"]);
            map.Rules.Add(new(){Id="release_"+i,Trigger=DungeonTrigger.EncounterDefeated,SourceId="boss_"+i,
                Action=DungeonAction.Open,TargetId=ids[i]["gate"]});
            int center=room.Entrance!.Value.X+corner.X;
            for(int y=corner.Y+room.Height;y<origins[i-1].Y;y++)
                for(int dx=-6;dx<=6;dx++){
                    var pos=new Cell(center+dx,y);
                    void Tile(Layer layer,int tile)=>map.Paint(pos,layer,new(){Cell=pos,Layer=layer,Index=tile,AssetId=atlas.Id});
                    Tile(Layer.Floor,i==1?(y+dx+7)%15:(i==2?536:544)+(3*y+dx+7)%8);
                    if(Math.Abs(dx)==6)Tile(Layer.Walls, map.GetTile(new(corner.X,corner.Y+4),Layer.Walls)?.Index??18);
                    if(Math.Abs(dx)==5)Tile(Layer.FloorOverlay,i==3?894:892);
                }
            for(int y=corner.Y+room.Height-2;y<=origins[i-1].Y;y++)
                for(int x=center-5;x<=center+5;x++)Check(map.IsWalkable(new(x,y)),$"Blocked hall {x},{y}");
        }
        map.Stories=pages.ToArray();
        void Fight(int wing,string id,string name,string? after,string? lever,string? pattern,params (int x,int y,string key,string name)[] enemies){
            map.Encounters.Add(new(){Id=id,Name=name,AfterEncounter=after,AfterSwitch=lever==null?null:ids[wing][lever],
                Pattern=pattern,Required=true});
            foreach(var (x,y,key,label) in enemies){
                var cell=new Cell(x,y).Offset(origins[wing]);
                Check(map.IsWalkable(cell),"Blocked spawn "+label+" "+cell);
                map.Objects.Add(new(){Id=id+"_"+(++next),Cell=cell,ContentId=key,Name=label,Kind=DungeonObjectKind.Enemy,
                    Level=50,EncounterId=id,Interactable=true,AggroMeters=pattern==null?10:14,
                    Difficulty=pattern==null?DungeonDifficulty.Hard:DungeonDifficulty.Boss,
                    Scale=pattern==null?1.1m:1.85m,HealthMultiplier=pattern==null?1.6m:wing+3m});
            }
        }
        Fight(0,"scouts","Lost in the snow",null,null,null,(16,21,"bear_white","Snowbound Teddy"),(19,20,"beetle_ice","Wind-up Scout"));
        Fight(1,"winders","The wind-up crew",null,"a",null,(14,17,"beetle_iron","Clockwork Winder"),(16,17,"crab_iron","Claw Clamp"));
        Fight(1,"inspection","Second inspection","winders","b",null,(25,14,"dungeon_elite_dragonfly_bot","Inspector"),(24,12,"beetle_iron","Clockwork Winder"));
        Fight(1,"boss_1","Captain Ratchet","inspection",null,"barrage",(20,7,"skeleton_soldier","Captain Ratchet"));
        Fight(2,"sorters","Reject chute",null,"b",null,(45,20,"crab_iron","Reject Sorter"),(42,20,"dungeon_elite_fly_iron","Scrap Collector"));
        Fight(2,"nightshift","The night shift","sorters",null,null,(29,23,"beetle_ice","Frost Riveter"),(27,24,"dungeon_elite_fairy_lamp","Furnace Spark"),(29,26,"beetle_iron","Riveter"));
        Fight(2,"boss_2","The Remaker","nightshift","a","repair",(12,10,"crab_iron","The Remaker"));
        Fight(3,"threads","Loose threads",null,"b",null,(34,22,"jellyfish_ice","Frozen Thread"),(32,20,"bear_white","Forgotten Teddy"));
        Fight(3,"echoes","Echoes of a wish","threads","a",null,(11,12,"dungeon_elite_fairy_lamp","Wishlight"),(13,14,"jellyfish_ice","Frozen Thread"));
        Fight(3,"boss_3","The Wish That Stayed","echoes",null,"winter",(22,12,"octopus_ice","The Wish That Stayed"));
        var existing=project.Dungeons.FirstOrDefault(m=>m.Id==map.Id);
        if(existing!=null){
            map=existing;
            var season=project.Workspace!.Edits["frostlight"];
            FestivalMapUpload.ValidatePlan(season,project);
            Check(season.Plan.Restricted.Contains(map.Id)&&season.Plan.Entry=="frostlight_bellrunner","Season registration");
            Check(map.FrostlightTokens==20,"Repeat payout");
            Check(map.FirstClearItem=="world_boss_pet_cage_buttons","Reward");
            Console.WriteLine("PASS workshop membership, village entrance and first clear item");
        }else project.Dungeons.Add(map);
        var errors=DungeonFiles.Check(map,project,draft.Working,images);
        Check(errors.Count==0,string.Join(Environment.NewLine,errors));
        var play=new DungeonPlaytest(map,map.Entrance!.Value);
        Check(!play.Visible(map.Objects.First(o=>o.EncounterId=="boss_1")),"Early boss");
        var report=play.AnalyzeProgression();
        Console.WriteLine(string.Join(Environment.NewLine,report.Warnings));
        Check(report.ExitReachable,"Exit unreachable");
        DungeonFiles.Export(Path.Combine(output,"Factory.zip"),map,project,draft.Baseline,draft.Working,images);
        File.WriteAllText(Path.Combine(output,"Factory.json"),JsonSerializer.Serialize(new {map,atlas,items=draft.Working.Items.Where(i=>i.Id=="companion_pet_buttons"||i.Id=="world_boss_pet_cage_buttons")},JsonSerializerOptions.Web));
        var old=map.Encounters[0].AfterEncounter;
        map.Encounters[0].AfterEncounter=map.Encounters[0].Id;
        Check(DungeonFiles.Check(map,project,draft.Working,images).Any(x=>x.Contains("circular")),"Cycle allowed");
        map.Encounters[0].AfterEncounter=old;
        Console.WriteLine($"PASS {map.Encounters.Count} encounters, {map.Stories!.Length} pages, three 11-wide corridors, exit, cycle rejection and export");
    }
}
