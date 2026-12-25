using System.IO;
using IRLMMO.GameEditor;
using IRLMMO.Activities;

internal partial class SceneCheck
{
    // Validate exactly the selected draft. No seeding, publication or draft writes.
    static void CheckFestivalReadiness(string app,string output)
    {
        Directory.CreateDirectory(output);
        var draft=ContentFiles.OpenDraft(Path.Combine(app,"drafts","Workspace.draft.json"));
        var project=draft.Dungeons!;
        var state=project.Workspace!;
        var festival=SeasonalQuests.Current(state)??throw new Exception("Missing festival");
        festival.Validate();
        var plan=festival.Plan;
        plan.Validate(true);
        Check(plan.Entry!=null && plan.ProjectMap!=null && plan.Contains("frozen_toy_factory"),"Check village, project and Factory links");
        var images=FestivalMapUpload.Images(app);
        foreach(var link in plan.Maps){
            var map=project.Dungeons.Single(m=>m.Id==link.Id);
            Check(plan.Allows(link.Id,true,false,false) && plan.Allows(link.Id,true,true,true) &&
                plan.Allows(link.Id,true,true,false)==link.Permanent && plan.Allows(link.Id,false,false,true)==link.Permanent,
                "Off-season or staff gate for "+link.Id);
            var errors=DungeonFiles.Check(map,project,draft.Working,images);
            Check(errors.Count==0,link.Id+" "+string.Join(Environment.NewLine,errors));
            DungeonFiles.Export(Path.Combine(output,link.Id+".zip"),map,project,draft.Baseline,draft.Working,images);
            foreach(var route in map.Objects.Where(x=>x.Passage?.ToMap!=null)){
                var other=project.Dungeons.Single(m=>m.Id==route.Passage!.ToMap);
                Check(other.Objects.Any(r=>r.Id==route.Passage!.Landing&&r.Passage?.ToMap==map.Id&&r.Passage.Landing==route.Id),"Broken return "+route.Name);
                Console.WriteLine($"LINK {map.Id} -> {other.Id} at {route.Cell}");
            }
            Console.WriteLine("PASS "+map.Id+" gates, validation and export");
        }
        var tree=festival.Project!;
        var at=tree.CelebrationUtc;
        Check(tree.Stage(0,500,at.AddTicks(-1))==0 && tree.Stage(500,500,at.AddTicks(-1))==75 &&
            tree.Stage(0,500,at)==100,"Lighting time and shortfall");
        Console.WriteLine($"PASS tree lighting {IRLMMO.Authoring.VancouverClock.Local(at):yyyy-MM-dd HH:mm zzz}");
        var guild=festival.GuildProject!;
        var needs=guild.Goals(5);
        Check(guild.Stage(new int[needs.Length],needs)==0&&guild.Stage(needs,needs)==6,"Guild stages");
        var start=festival.StartsUtc!.Value;
        var end=festival.EndsUtc!.Value;
        Check(festival.Status(start.AddTicks(-1))=="Scheduled" && festival.Status(start).StartsWith("Active") &&
              festival.Status(end.AddTicks(-1)).StartsWith("Active") && festival.Status(end)=="Ended","Schedule boundaries");
        var next=SeasonalQuests.Copy(festival);
        next.Enabled=false;
        Check(next.Status(start)=="Disabled","Manual disable");
        IRLMMO.Authoring.ShopRules.Validate(MarketEditor.Offers(state));
        SeasonalQuests.CheckContacts(draft.Working,festival);
        Console.WriteLine("PASS start, end, manual closure, guild start and finish, vendors and quest contacts");
    }
}
