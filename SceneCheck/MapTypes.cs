using IRLMMO.GameEditor;
using IRLMMO.Activities;
using System.Text.Json;

internal partial class SceneCheck
{
    static void CheckMapTypes(DungeonProject project,DungeonDefinition arena)
    {
        var meadow=new DungeonDefinition{Id="meadow",Zone=new(),Width=32,Height=32,Entrance=new(0,0),Exit=new(31,31)};
        for(int y=0;y<32;y++)for(int x=0;x<32;x++)meadow.Tiles.Add(new(){Cell=new(x,y),Layer=DungeonLayer.Floor,CollisionOverride=false});
        var foe=new DungeonObject{Id="foe",Name="Scout",Cell=new(1,0),Kind=DungeonObjectKind.Enemy,AggroMeters=0,Interactable=true};
        meadow.Objects.Add(foe);
        var trial=new DungeonPlaytest(meadow,new(0,0));
        Check(trial.Engage(foe.Id),"preview pull");
        trial.ResolveFight();
        trial.AdvanceTime(299999);
        Check(trial.Objects["foe"].Defeated,"five minute delay");
        trial.AdvanceTime(300000);
        Check(!trial.Objects["foe"].Defeated&&trial.Objects["foe"].Cleared,"respawn retains progress");
        foe.RespawnDelay=0;
        Check(foe.CopyEnemy("other",new(2,0)).RespawnDelay==0&&trial.Engage(foe.Id),"zero survives copy and second pull");
        trial.ResolveFight();trial.AdvanceTime(99999999);
        Check(trial.Objects["foe"].Defeated,"disabled respawn");
        var pair=foe.CopyEnemy("partner",new(2,0));
        foe.EncounterId=pair.EncounterId="scouts";
        meadow.Encounters.Add(new(){Id="scouts",Name="Scouts",RespawnDelay=12});
        meadow.Objects.Add(pair);
        trial=new DungeonPlaytest(meadow,new(0,0));
        Check(trial.Engage(foe.Id)&&trial.PendingEnemies.Count()==2,"pull both");
        trial.ResolveFight();trial.AdvanceTime(11999);
        Check(trial.Objects.Values.All(s=>s.Defeated),"group cooldown");
        trial.AdvanceTime(12000);
        Check(trial.Objects.Values.All(s=>!s.Defeated),"group returns together");
        var timers=JsonSerializer.Deserialize<DungeonDefinition>(JsonSerializer.Serialize(meadow))!;
        Check(timers.Encounters.Single().RespawnDelay==12&&timers.Objects.All(o=>o.RespawnDelay==0),"group and individual timers survive save");
        meadow.Objects.Clear();meadow.Encounters.Clear();
        Console.WriteLine("PASS zone respawn default, disabled, retained progress and linked group");
        var vein=new DungeonObject{Id="ore",Name="Ore",Kind=DungeonObjectKind.Harvest,Cell=new(1,0),
            Interactable=true,Prize=new(){Profession="mining",Charges=3,Personal=true,Respawn=120}};
        meadow.Objects.Add(vein);
        trial=new DungeonPlaytest(meadow,new(0,0));
        for(int i=0;i<8;i++){
            Check(trial.Interact(vein.Id),"renewable node "+i);
            trial.AdvanceTime((i+1)*120000-1);
            Check(trial.Objects[vein.Id].Open&&!trial.Interact(vein.Id),"no early harvest");
            trial.AdvanceTime((i+1)*120000);
            Check(!trial.Objects[vein.Id].Open,"node returns on time");
        }
        vein.Prize.ZoneHarvestLimit=2;
        var zoneCopy=JsonSerializer.Deserialize<DungeonDefinition>(JsonSerializer.Serialize(meadow))!;
        Check(zoneCopy.Objects.Single().Prize!.ZoneHarvestLimit==2,"limit saved");
        trial=new DungeonPlaytest(zoneCopy,new(0,0));
        Check(trial.Interact(vein.Id),"limited first");trial.AdvanceTime(120000);
        Check(trial.Interact(vein.Id),"limited second");trial.AdvanceTime(240000);
        Check(!trial.Interact(vein.Id)&&trial.Objects[vein.Id].Open,"limited depleted");
        trial.AdvanceTime(86400000);
        Check(trial.Interact(vein.Id),"finite personal limit resets on new day");
        trial.AdvanceTime(172799000);
        Check(trial.Interact(vein.Id),"late harvest");
        trial.AdvanceTime(172800000);
        Check(!trial.Interact(vein.Id),"cooldown survives midnight");
        trial.AdvanceTime(172919000);
        Check(trial.Interact(vein.Id),"after remaining timer");
        zoneCopy.Objects.Single().Prize!.Personal=false;
        trial=new DungeonPlaytest(zoneCopy,new(0,0));
        Check(trial.Interact(vein.Id),"shared one");trial.AdvanceTime(120000);
        Check(trial.Interact(vein.Id),"shared two");trial.AdvanceTime(86400000);
        Check(!trial.Interact(vein.Id),"shared counts remain per run");
        Console.WriteLine("PASS daily personal limits, independent cooldown and shared run limit");
        Check((vein.Prize with {ZoneHarvestLimit=1001}).Error(true)!=null,"invalid limit");
        vein.Prize.ZoneHarvestLimit=0;
        Check(vein.Prize.AllowsHarvest(1001,true)&&!vein.Prize.AllowsHarvest(3,false),"dungeon finite");
        vein.Prize.Respawn=0;
        Check(vein.Prize.HarvestDelay(true)==120&&vein.Prize.HarvestDelay(false)==0,"safe zone delay");
        meadow.Objects.Clear();
        Console.WriteLine("PASS recurring nodes, cooldown, finite supply and dungeon defaults");
        var chest=new DungeonObject{Id="supply",Name="Supply",Kind=DungeonObjectKind.Chest,Cell=new(1,0),
            Interactable=true,Prize=new(){Gold=10,Minimum=0,Maximum=0}};
        meadow.Objects.Add(chest);
        trial=new DungeonPlaytest(meadow,new(0,0));
        Check(trial.Interact(chest.Id),"personal chest first opening");
        trial.AdvanceTime(1799999);
        Check(!trial.Interact(chest.Id)&&trial.Objects[chest.Id].Open,"chest cooldown");
        trial.AdvanceTime(1800000);
        Check(!trial.Objects[chest.Id].Open&&trial.Interact(chest.Id),"thirty minute chest return");
        chest.Prize.ChestDelay=0;
        var chestCopy=JsonSerializer.Deserialize<DungeonDefinition>(JsonSerializer.Serialize(meadow))!;
        Check(chestCopy.Objects.Single().Prize!.ChestDelay==0,"zero survives save");
        trial=new DungeonPlaytest(chestCopy,new(0,0));
        Check(trial.Interact(chest.Id),"single use chest");
        trial.AdvanceTime(86400001);
        Check(trial.Interact(chest.Id),"legacy zero resets daily");
        chestCopy.Objects.Single().Prize!.ZoneChestPolicy="once";
        trial=new DungeonPlaytest(chestCopy,new(0,0));
        Check(trial.Interact(chest.Id),"once first");
        trial.AdvanceTime(86400001);
        Check(!trial.Interact(chest.Id),"once stays open");
        chestCopy.Objects.Single().Prize!.ZoneChestPolicy=null;
        chest.Prize.ChestDelay=86401;
        Check(chest.Prize.Error(false)!=null,"chest timer maximum");
        chest.Prize.ChestDelay=15;
        chestCopy.Zone=null;
        chestCopy.Objects.Single().Prize!.ChestDelay=15;
        trial=new DungeonPlaytest(chestCopy,new(0,0));
        Check(trial.Interact(chest.Id),"dungeon chest first");
        trial.AdvanceTime(15000);
        Check(!trial.Interact(chest.Id),"dungeon stays shared and single use");
        meadow.Objects.Clear();
        Console.WriteLine("PASS personal chest countdown, zero, validation and dungeon regression");
        var site=new ZoneEventSite("clearing","Clearing",2,2);
        Check(site.Width==20&&site.Height==20&&site.Includes("future")&&site.Frequency=="natural","POI defaults");
        meadow.WorldEvents=[site];ZoneEventDesigner.Validate(meadow,project);
        Check(meadow.ChangeType(MapKind.Dungeon,project)!=null,"protect POI on type switch");
        var history=new DungeonEditHistory(meadow);
        meadow.WorldEvents=[site with{Width=12,Height=12,Events=["new.event"]}];history.Record(meadow);
        ZoneEventDesigner.Validate(meadow,project);
        Check(history.Undo()!.WorldEvents![0].Width==20&&history.Redo()!.WorldEvents![0].Includes("new.event"),"undo redo and allowlist");
        foreach(var invalid in new[]{site with{Width=11},site with{Height=11},site with{X=17},site with{MinimumPlayers=51},site with{X=0,Y=0}}){
            meadow.WorldEvents=[invalid];try{ZoneEventDesigner.Validate(meadow,project);throw new Exception("accepted invalid POI");}catch(System.IO.InvalidDataException){}
        }
        meadow.WorldEvents=[site,site with{Id="second",X=3}];
        try{ZoneEventDesigner.Validate(meadow,project);throw new Exception("accepted overlapping POIs");}catch(System.IO.InvalidDataException){}
        try{site.Clearing(32,32,site.Contains);throw new Exception("accepted inaccessible site");}catch(System.IO.InvalidDataException){}
        Console.WriteLine("PASS default and compact POIs, allowlist, undo, accessibility, overlap, caps and type changes");
        var d=new DungeonDefinition{Id="custom"};
        Check(d.Kind==MapKind.Dungeon && d.HasTab(5)&&!d.HasTab(8),"Private by default");
        var h=new DungeonEditHistory(d);
        Check(d.ChangeType(MapKind.AdventureZone,project)==null && d.Zone==new AdventureZone()&&!d.HasTab(5)&&d.HasTab(3),"shared");
        d.Zone=new(17,31,false);
        h.Record(d);
        Check(d.ChangeType(MapKind.Event,project)==null && d.HasTab(8)&&!d.HasTab(3)&&d.Zone.SoftCap==17,"event with caps");
        d.EventCombat=true;
        h.Record(d);
        Check(h.Undo()!.Kind==MapKind.AdventureZone&&h.Redo()!.CombatTools,"type undo redo");
        var reopened=JsonSerializer.Deserialize<DungeonDefinition>(JsonSerializer.Serialize(d))!;
        Check(reopened.Kind==MapKind.Event&&reopened.CombatTools&&reopened.Zone==new AdventureZone(17,31,false),"Event round trip");
        Check(reopened.ChangeType(MapKind.Arena,project)==null&&reopened.Width==32&&reopened.Height==24&&reopened.Zone==null,"Blank arena");
        d.Objects.Add(new(){Id="exit",Kind=DungeonObjectKind.Teleport,Passage=new(){ToMap="remote"}});
        Check(d.ChangeType(MapKind.Dungeon,project)!=null&&d.Kind==MapKind.Event&&Exploration.CopyMap(d,"second").Objects.Count==0,"protect links");
        var copy=Exploration.CopyMap(arena,"snow");
        Check(copy.ChangeType(MapKind.Event,project)!=null&&copy.Arena!=null,"protect arena");
        copy.Width=37;copy.Height=26;
        foreach(var role in new[]{"blue","red"}){
            int i=0;
            foreach(var o in copy.Objects.Where(o=>o.ArenaRole==role))
                o.ArenaRole=role+(i++%2==0?"Name":"Score");
        }
        copy.Arena!.Team1="Glaciers";
        copy.Arena.Modes=["duel"];
        var published=DungeonFiles.CompileArena(copy,project);
        Check(published.Columns==37&&published.Height==26&&published.RequiresUpdate&&published.Extended,"variable arena");
        var restored=WorkspaceState.RestoreArena(published,project);
        Check(restored.Arena!.Team1=="Glaciers"&&restored.Arena.Allows("duel")&&!restored.Arena.Allows("teams")&&restored.Objects.Any(o=>o.ArenaRole=="redName"),"restore rules");
        var first=DungeonFiles.CompileArena(arena,project);
        QueueBook book=new([new("ice","Ice Cup",null,[first.MapId!,published.MapId!]),new("other","Other","frostlight",[published.MapId!])],new(){["custom.npc"]="ice"});
        var saved=new QueueBundle("",book,[first,published]);
        var decoded=QueueBundle.Read(saved.Pack());
        var pools=decoded.Validate();
        Check(pools["ice"].Next("duel").MapId==first.MapId&&pools["ice"].Next("teams").MapId==first.MapId&&
              pools["ice"].Next("duel").MapId==published.MapId&&pools["ice"].Next("duel").MapId==first.MapId,"mode rotation");
        Check(pools["other"].Modes.SequenceEqual(new[]{"duel"})&&decoded.Book.Services["custom.npc"]=="ice","service and pool isolation");
        try{(saved with{Book=book with{Services=new(){["bad"]="missing"}}}).Pack();throw new Exception("Orphan NPC accepted");}catch(System.IO.InvalidDataException){}
        try{(saved with{Arenas=[first]}).Pack();throw new Exception("Orphan queue accepted");}catch(System.IO.InvalidDataException){}
        Console.WriteLine("PASS multi-map queues, independent rotations, NPC services and bad references");
        copy.Objects.RemoveAll(o=>o.ArenaRole=="blueScore");
        try{DungeonFiles.CompileArena(copy,project);throw new Exception("Missing score accepted");}catch(System.IO.InvalidDataException){}
        Check(arena.Width==32&&arena.Arena!.Team1==null,"source unchanged");
        Console.WriteLine("PASS map types, caps, combat, history, links, duplicate, 37x26 arena, split signs, queues and round trip");
    }
}
