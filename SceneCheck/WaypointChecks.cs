using IRLMMO.GameEditor;
using System.Text.Json;
using System.IO;
internal partial class SceneCheck {
    static void WaypointChecks(string folder){
        var map=new DungeonDefinition{Width=12,Height=8};
        for(int i=0;i<12;i++)for(int j=0;j<8;j++)map.Tiles.Add(new(){Cell=new(i,j),Layer=DungeonLayer.Floor});
        var plan=new PatrolPlan{Points=[new(5,1),new(5,5)]};
        var actor=new DungeonObject{Cell=new(1,1),Id="escort",Kind=DungeonObjectKind.Npc,Patrol=plan,BlocksMovement=false};
        map.Objects.Add(actor);
        plan.SetWait(0,new(Seconds:3));
        plan.SetWait(1,new(Tile:new(2,4),Nearby:4));
        plan.SetWait(2,new(Seconds:5,Once:true));
        var stops=new Dictionary<int,int>();var times=new List<int>();
        var route=plan.Path(map,actor,out var error,times,stops);
        Check(error==null&&route.Length==16&&stops[1]==4&&stops[2]==8&&times.Count==16,error??"Route");
        var exported=new System.Text.Json.Nodes.JsonObject();
        DungeonFiles.ExportWalk(map,actor,exported);
        var waits=exported["walkStops"]!.AsArray();
        Check(waits.Select(w=>w!["index"]!.GetValue<int>()).SequenceEqual(new[]{0,4,8,12})&&
            waits[3]!["point"]!.GetValue<int>()==1&&waits[2]!["wait"]!["once"]!.GetValue<bool>(),"Reverse visits");
        File.WriteAllText(Path.Combine(folder,"WaypointRoute.json"),exported.ToJsonString());
        var copy=plan.Shift(2,1);
        Check(copy.Waits![1].Tile==new DungeonCell(4,5),"Copy wait tile");
        copy.SwapStops(1,2);
        Check(copy.Waits[1].Seconds==5,"Reorder");
        copy.RemoveStop(1);
        Check(copy.Waits[1].Nearby==4&&copy.Waits[0].Seconds==3,"Remove stop");
        plan.Loop=true;
        Check(plan.Path(map,actor,out error).Length==16,"Loop");
        var loop=new System.Text.Json.Nodes.JsonObject();
        DungeonFiles.ExportWalk(map,actor,loop);
        Check(loop["walkStops"]!.AsArray().Count==3,"Loop visits");
        var loaded=JsonSerializer.Deserialize<PatrolPlan>(JsonSerializer.Serialize(plan))!;
        Check(loaded.Waits![2].Once&&loaded.Waits[1].Tile==new DungeonCell(2,4),"Restore wait settings");
        loaded.SetWait(1,new(Switch:"gone"));
        Check(loaded.Path(map,actor,out error).Length==0&&error!=null,"Missing switch");
        Console.WriteLine("PASS waypoint indices, wait editing, invalid target, draft round trip");
    }
}
