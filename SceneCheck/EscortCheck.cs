using System.IO;
using IRLMMO.GameEditor;
using System.Text.Json;
internal partial class SceneCheck {
    static void EscortCheck(string folder,string output){
        var draft=ContentFiles.OpenDraft(Path.Combine(folder,"drafts","Workspace.draft.json"));
        var project=draft.Dungeons!;
        var map=project.Dungeons.Single(m=>m.Id=="frozen_toy_factory");
        var guide=map.Escort??=StoryRoutes.Preset(map)!;
        var problem=StoryRoutes.Validate(map,guide);
        Check(problem==null,problem??"");
        var images=FestivalMapUpload.Images(folder);
        var errors=DungeonFiles.Check(map,project,draft.Working,images);
        Check(errors.Count==0,string.Join(Environment.NewLine,errors));
        var data=new System.Text.Json.Nodes.JsonObject();
        DungeonFiles.ExportWalk(map,guide,data);
        Check(data["walkPath"]!.AsArray().Last()!["y"]!.GetValue<int>()==0,"Finish at exit");
        var parsed=JsonSerializer.Deserialize<DungeonDefinition>(JsonSerializer.Serialize(map,JsonSerializerOptions.Web),JsonSerializerOptions.Web)!;
        Check(StoryRoutes.Validate(parsed,parsed.Escort!)==null,"Draft round trip");
        if(map.Encounters.Any(n=>n.Victory!=null)){
            Check(parsed.Encounters.Select(n=>n.Victory).SequenceEqual(map.Encounters.Select(n=>n.Victory)),"Victory settings retained");
            var encounter=map.Encounters.First(n=>n.Victory!=null);
            var prize=encounter.Victory!;
            foreach(int? amount in new int?[]{null,0,100}){
                encounter.Victory=prize with{BaseXp=amount};
                var saved=JsonSerializer.Deserialize<DungeonEncounter>(JsonSerializer.Serialize(encounter,JsonSerializerOptions.Web),JsonSerializerOptions.Web)!;
                Check(saved.Victory==encounter.Victory,"Default, zero and fixed base XP");
            }
            encounter.Victory=prize;
            Console.WriteLine("PASS victory settings including default, disabled and custom base XP");
        }
        DungeonFiles.Export(Path.Combine(output,"Factory.zip"),map,project,draft.Baseline,draft.Working,images);
        Console.WriteLine("PASS "+data["walkPath"]!.AsArray().Count+" tiles, "+data["walkStops"]!.AsArray().Count+" stops, draft and export");
        var waits=guide.Patrol!.Waits!;
        foreach(var k in waits.Keys.ToArray()){
            var saved=waits[k];
            if(saved.Gate==null)continue;
            waits.Remove(k);Check(StoryRoutes.Validate(map,guide)!=null,"Missing gate guard "+saved.Gate);waits[k]=saved;
        }
        Console.WriteLine("PASS four closed gate guards");
        WaypointChecks(output);
    }
}
