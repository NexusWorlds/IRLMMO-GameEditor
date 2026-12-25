using System.IO;
using System.Net.Http;

namespace IRLMMO.GameEditor;

internal static class FestivalMapUpload
{
    static IRLMMO.Activities.SeasonMapPlan Legacy=>IRLMMO.Activities.SeasonMapPlan.Defaults("frostlight");
    internal static bool HasMaps(DungeonProject project,SeasonDefinition? season=null) =>
        (season?.Plan??Legacy).Ids.All(id=>project.Dungeons.Count(map=>map.Id==id&&map.Arena==null)==1);

    internal static DungeonDefinition[] PendingMaps(SeasonDefinition doc,DungeonProject project)=>
        doc.Plan.Ids.Select(id=>project.Dungeons.FirstOrDefault(m=>m.Id==id&&m.Arena==null))
            .OfType<DungeonDefinition>().Where(map=>project.Workspace?.Maps.GetValueOrDefault(map.Id)?.Hash!=WorkspaceState.Hash(map)).ToArray();

    internal static string Summary(SeasonDefinition doc,DungeonProject project){
        var plan=doc.Plan;
        string Name(string? id)=>project.Dungeons.FirstOrDefault(d=>d.Id==id)?.Name??id??"None";
        if(plan.Maps.Length==0)return "No Festival entrance. This event has no attached travel maps."+
                (plan.Closed?.Length>0?"\nClosed on detach   "+string.Join(", ",plan.Closed.Select(Name)):"");
        var lines=new List<string>{$"Entrance   {Name(plan.Entry)}",$"{plan.Maps.Length} linked   /   {plan.Maps.Count(m=>m.Permanent)} permanent"};
        foreach(var m in plan.Maps){
            var d=project.Dungeons.FirstOrDefault(x=>x.Id==m.Id);
            var state=project.Workspace?.Maps.GetValueOrDefault(m.Id);
            string stage=d==null?"Missing":state==null?"New":state.Hash!=WorkspaceState.Hash(d)?"Edited":state.Stage;
            lines.Add(Name(m.Id)+"   ·   "+stage+(m.Permanent?"   ·   year-round":""));
        }
        if(plan.Entry==null)lines.Add("Choose the Festival entrance above.");
        if(doc.Project!=null&&plan.ProjectMap==null)lines.Add("Choose the community tree map.");
        if(plan.Closed?.Length>0)lines.Add("Closed on detach   "+string.Join(", ",plan.Closed.Select(Name)));
        return string.Join("\n",lines);
    }

    internal static void ValidatePlan(SeasonDefinition doc,DungeonProject project){
        var plan=doc.Plan;
        plan.Validate(doc.Enabled);
        if(!doc.Enabled)return;
        foreach(var m in plan.Maps){
            var map=project.Dungeons.SingleOrDefault(d=>d.Id==m.Id);
            if(map==null||map.Arena!=null)throw new InvalidDataException($"Map {m.Id} is unavailable. Sync the catalogue or update Maps & entry.");
            if(plan.CheckLayout(m.Id,map.Zone!=null) is {} issue)throw new InvalidDataException(issue);
        }
        if(doc.MapPlan!=null&&doc.Project!=null&&!project.Dungeons.Any(m=>m.Id==plan.ProjectMap&&m.ProjectSite?.Key==doc.Project.Key))
            throw new InvalidDataException("Choose a linked map with the matching community tree marker.");
        if(doc.Arena!=null&&!plan.Contains("frostlight_bellrunner"))
            throw new InvalidDataException("Keep the village marshal linked or detach Snowball Fight.");
    }

    internal static string RouteSummary(DungeonProject project,SeasonDefinition? season=null) =>
        string.Join("\n",project.Dungeons.Where(m=>m.Id==(season?.Plan??Legacy).Entry).SelectMany(m=>m.Objects
            .Where(o=>o.Passage?.ToMap!=null).Select(o=>$"{o.Name} ({o.Cell.X}, {o.Cell.Y})  ·  "+
            (o.Cell.Y==0?"north edge":o.Cell.X==m.Width-1?"east edge":o.Cell.X==0?"west edge":o.Cell.Y==m.Height-1?"south edge":"interior"))));

    internal static DungeonImages Images(string app)
    {
        var images = new DungeonImages(Path.Combine(app,"dungeon-assets"));
        var roots = new List<string> {Path.Combine(app,"art")};
        var settings = Path.Combine(app,"dungeon-art-folder.txt");
        if (File.Exists(settings)) roots.Add(File.ReadAllText(settings).Trim());
        roots.Add(Path.GetFullPath(Path.Combine(app,"..","art")));
        foreach (var sheet in new DungeonArtLibrary(app).Sheets)
            if (DungeonArtLibrary.Locate(sheet,roots) is { } file)
                images.RegisterLibrarySheet(sheet.Asset,file);
        return images;
    }

    internal static async Task<string> Publish(Uri portal, string key, SeasonDefinition season,
        DungeonProject project, ContentSnapshot baseline, ContentSnapshot working, DungeonImages? images,
        Action<string> status, HttpMessageHandler? handler = null, Action<string,byte[],string,string>? confirmedMap=null)
    {
        if (images != null && (!season.Enabled || !season.StaffOnly || !HasMaps(project,season)))
            throw new InvalidDataException("Sending maps requires an enabled staff preview and all linked maps in the catalogue.");
        if(images!=null||season.MapPlan!=null)ValidatePlan(season,project);

        // Finish every local export before the first write to the portal.
        byte[] Export(Action<string> write)
        {
            var file = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".zip");
            try { write(file); return File.ReadAllBytes(file); }
            finally { File.Delete(file); }
        }
        if(season.Id=="frostlight"){
            if(season.QuestBook==null)SeasonalQuests.Prepare(season,working);
            SeasonalQuests.CheckContacts(working,season);
        }
        var archive = Export(file => season.Export(file,season.ServerRevision??""));
        var maps = new List<(string Id,string Name,byte[] Bytes)>();
        if (images != null)
            foreach (var map in PendingMaps(season,project))
            {
                var id=map.Id;
                try { maps.Add((id,map.Name,Export(file => DungeonFiles.Export(file,map,project,baseline,working,images)))); }
                catch (Exception error) { throw new InvalidDataException($"{map.Name} could not be exported. No uploads were made. {error.Message}",error); }
            }

        var confirmed = new List<string>();
        foreach (var map in maps)
        {
            status($"Sending {map.Name} to Test ({confirmed.Count+1} of {maps.Count})...");
            try { confirmed.Add(await DungeonUpload.Send(portal,key,map.Id,map.Bytes,handler,(stage,revision)=>confirmedMap?.Invoke(map.Id,map.Bytes,stage,revision))); }
            catch (Exception error) {
                throw new InvalidOperationException($"{map.Name} upload unconfirmed. {confirmed.Count} of {maps.Count} maps confirmed. The event was not sent. {error.Message}",error);
            }
        }
        status("Applying seasonal event settings...");
        var previous = confirmed.Count == 0 ? "Settings sent without replacing maps. " : $"All {maps.Count} map uploads confirmed. "+RouteSummary(project,season)+"\n";
        try {
            var receipt = await DungeonUpload.Send(portal,key,season.Id,archive,handler);
            season.ServerRevision=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(archive));
            return previous+"Server confirmed "+receipt;
        }
        catch (Exception error) {
            var hint=images==null?" Review Maps & entry and verify the selected releases in Dungeon Testing.":"";
            throw new InvalidOperationException(previous+"Event publication unconfirmed. "+error.Message+hint,error);
        }
    }
}
