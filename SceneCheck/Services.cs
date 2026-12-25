using System.IO;
using System.IO.Compression;
using System.Text.Json;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void Services(string folder,string file,string output)
    {
        var draft=ContentFiles.OpenDraft(file);
        var project=draft.Dungeons!;
        var images=FestivalMapUpload.Images(folder);
        var map=project.Dungeons.Single(m=>m.Id=="frostlight_bellrunner");
        var guide=map.Objects.Single(m=>m.ContentId=="adventure.frostlight_bellrunner.santa");
        var service=guide.FinderService!;
        Check(service is {DungeonId:"frozen_toy_factory",MinimumLevel:1},"Missing Santa service");
        Check(guide.CopyPlacement("copy",guide.Cell,null,"").FinderService==service,"Copy lost service");
        var factory=project.Dungeons.Single(m=>m.Id==service.DungeonId);
        var choices=MapUploadChoice.Review([map,factory],false,project,draft.Working,images);
        Check(choices.All(c=>c.Send)&&choices[0].Map==factory,"Destination must stage first");
        choices[0].Send=false;
        Check(MapUploadChoice.MissingDestination(choices,new WorkspaceState())!=null,"Accepted missing destination");
        choices[0].Send=true;
        Check(MapUploadChoice.MissingDestination(choices,new WorkspaceState())==null,"Selected destination rejected");
        var world=ContentFiles.WorldChanges(draft.Baseline,draft.Working,project.Dungeons);
        Check(!world.World.Any(c=>c.Id==guide.ContentId),"Map NPC entered the world publication");
        Check(draft.Baseline.Npcs.Any(n=>!ContentFiles.BundledNpc(n)),"Missing world NPC control");
        VerifyDungeonUpload();
        var errors=DungeonFiles.Check(map,project,draft.Working,images);
        Check(errors.Count==0,string.Join(Environment.NewLine,errors));
        string path=Path.Combine(output,"Village.zip");
        DungeonFiles.Export(path,map,project,draft.Baseline,draft.Working,images);
        VerifyMapReceipt(map.Id,File.ReadAllBytes(path));
        using var archive=ZipFile.OpenRead(path);
        using var reader=archive.GetEntry("dungeon.json")!.Open();
        var data=JsonDocument.Parse(reader).RootElement.GetProperty("dungeon").GetProperty("objects");
        var saved=data.EnumerateArray().Single(o=>o.GetProperty("id").GetString()==guide.Id);
        Check(saved.GetProperty("finderService").GetProperty("dungeonId").GetString()==service.DungeonId,"Export lost service");
        using var content=new StreamReader(archive.GetEntry("linked-content.json")!.Open());
        Check(content.ReadToEnd().Contains("help in my workshop"),"Missing workshop request");
        guide.FinderService=service with {DungeonId=map.Id,MinimumLevel=0};
        Check(DungeonFiles.Check(map,project,draft.Working,images).Count(x=>x.Contains("Dungeon Finder"))>=2,"Accepted invalid service");
        var mixed=MapUploadChoice.Review([map,factory],false,project,draft.Working,images);
        Check(!mixed.Any(c=>c.Send)&&mixed[0].Error==null&&mixed[1].Error!=null,"Bad map must require explicit selection");
        Console.WriteLine("PASS bundled NPC routing, selection, destination order and delayed receipt on editor thread");
        Console.WriteLine("PASS NPC placement, copy, linked greeting, service export, bad level and invalid destination");
    }
}
