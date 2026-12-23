using System.IO;
using System.Net.Http;

namespace IRLMMO.GameEditor;

internal static class FestivalMapUpload
{
    static readonly string[] MapIds = ["frostlight_bellrunner","frostlight_forest","frostlight_market_preview"];
    internal static bool HasMaps(DungeonProject project) =>
        MapIds.All(id => project.Dungeons.Count(map => map.Id == id) == 1);

    internal static string RouteSummary(DungeonProject project) =>
        string.Join("\n",project.Dungeons.Where(m=>m.Id==MapIds[0]).SelectMany(m=>m.Objects
            .Where(o=>o.Passage?.ToMap!=null).Select(o=>$"{o.Name} ({o.Cell.X}, {o.Cell.Y}) • "+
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
        Action<string> status, HttpMessageHandler? handler = null)
    {
        if (season.Id != "frostlight") throw new InvalidDataException("Select Frostlight Festival first.");
        if (images != null && (!season.Enabled || !season.StaffOnly || !HasMaps(project)))
            throw new InvalidDataException("Sending maps requires a staff preview and all three Frostlight maps in the main editor draft.");

        // Finish every local export before the first write to the portal.
        byte[] Export(Action<string> write)
        {
            var file = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".zip");
            try { write(file); return File.ReadAllBytes(file); }
            finally { File.Delete(file); }
        }
        var archive = Export(file => season.Export(file,season.ServerRevision??""));
        var maps = new List<(string Id,string Name,byte[] Bytes)>();
        if (images != null)
            foreach (var id in MapIds)
            {
                var map = project.Dungeons.Single(m => m.Id == id);
                try { maps.Add((id,map.Name,Export(file => DungeonFiles.Export(file,map,project,baseline,working,images)))); }
                catch (Exception error) { throw new InvalidDataException($"{map.Name} could not be exported. No uploads were made. {error.Message}",error); }
            }

        var confirmed = new List<string>();
        foreach (var map in maps)
        {
            status($"Sending {map.Name} to Test ({confirmed.Count+1} of {maps.Count})...");
            try { confirmed.Add(await DungeonUpload.Send(portal,key,map.Id,map.Bytes,handler)); }
            catch (Exception error) {
                throw new InvalidOperationException($"{map.Name} upload unconfirmed. {confirmed.Count} of 3 maps confirmed. The event was not sent. {error.Message}",error);
            }
        }
        status("Applying the Frostlight schedule...");
        var previous = confirmed.Count == 0 ? "Schedule only. Server maps were not replaced. " : "All three map uploads confirmed. "+RouteSummary(project)+"\n";
        try {
            var receipt = await DungeonUpload.Send(portal,key,season.Id,archive,handler);
            season.ServerRevision=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(archive));
            return previous+"Server confirmed "+receipt;
        }
        catch (Exception error) {
            var hint = error.Message.Contains("Upload all three Frostlight",StringComparison.Ordinal) && images == null
                ? season.StaffOnly
                    ? " Open the main Frostlight Festival draft, then select Send all 3 maps to Test in Publish Frostlight."
                    : " Check the three releases in Dungeon Testing. Keep Staff only checked for a private preview."
                : "";
            throw new InvalidOperationException(previous+"Event publication unconfirmed. "+error.Message+hint,error);
        }
    }
}
