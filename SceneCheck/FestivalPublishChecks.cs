using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    sealed class FestivalTransport(string root, int failAt=0,string version="732") : HttpMessageHandler
    {
        public readonly List<string> Calls=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Check(request.RequestUri?.AbsoluteUri=="https://portal.invalid/DungeonUpload" &&
                request.Headers.GetValues("X-Dungeon-Key").Single()==new string('A',64),"Wrong upload endpoint");
            var bytes=await request.Content!.ReadAsByteArrayAsync(ct);
            using var zip=new ZipArchive(new MemoryStream(bytes));
            var eventFile=zip.GetEntry("definition.json");
            using var doc=JsonDocument.Parse((eventFile??zip.GetEntry("dungeon.json")!).Open());
            var info=eventFile==null?doc.RootElement.GetProperty("dungeon"):doc.RootElement;
            var id=info.GetProperty("id").GetString()!;
            Calls.Add(id);
            if(eventFile==null){
                using var expected=ZipFile.OpenRead(Path.Combine(root,"Docs","Frostlight",version,id+".zip"));
                // Legacy archives lack authoring.json. FestivalEdges and the workshop
                // compare fresh exports, which already include the authoring source.
                var legacy=expected.GetEntry("authoring.json")==null;
                Check(expected.Entries.Count+(legacy?1:0)==zip.Entries.Count &&
                    zip.Entries.Count(e=>e.FullName=="authoring.json")==1,id+" original files and one editor source");
                using var source=zip.GetEntry("authoring.json")!.Open();
                var authored=JsonSerializer.Deserialize<DungeonDefinition>(source,JsonSerializerOptions.Web);
                Check(authored?.Id==id&&authored.Tiles.Count>0,id+" missing authoring data");
                foreach(var entry in expected.Entries){
                    using var original=entry.Open();
                    using var upload=zip.GetEntry(entry.FullName)!.Open();
                    if(legacy&&entry.FullName=="dungeon.json"&&authored!.Kind==MapKind.AdventureZone){
                        // Only the new active-class policy and initial enemy display level differ from the legacy release.
                        var reference=System.Text.Json.Nodes.JsonNode.Parse(original)!;
                        reference["enemyLevelPolicy"]="activeClass";
                        foreach(var obj in reference["dungeon"]!["objects"]!.AsArray())
                            if(obj!["kind"]!.GetValue<int>()==0)obj["level"]=1;
                        Check(System.Text.Json.Nodes.JsonNode.DeepEquals(reference,System.Text.Json.Nodes.JsonNode.Parse(upload)),id+" differs beyond the active-class policy");
                        continue;
                    }
                    Check(SHA256.HashData(original).SequenceEqual(SHA256.HashData(upload)),id+" differs in "+entry.FullName);
                }
            }else Check(info.GetProperty("staffOnly").GetBoolean(),"Staff only");
            var stage=eventFile==null?"Test":"Staff only";
            var revision=Convert.ToHexStringLower(SHA256.HashData(bytes));
            return new HttpResponseMessage(Calls.Count==failAt?HttpStatusCode.Forbidden:HttpStatusCode.OK){
                Content=new StringContent(JsonSerializer.Serialize(new{id,name=id,stage,revision}))};
        }
    }
    static void FestivalPublishChecks()
    {
        VerifyDungeonUpload();
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var app=AppContext.BaseDirectory;
        var draft=ContentFiles.OpenDraft(Path.Combine(root,"Docs","Frostlight","Frostlight-732.draft.json"));
        var project=draft.Dungeons!;
        Check(FestivalMapUpload.HasMaps(project)&&!FestivalMapUpload.HasMaps(new DungeonProject()),"Three distinct maps required");
        var images=FestivalMapUpload.Images(app);
        var sheet=new DungeonArtLibrary(app).Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64);
        images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[Path.Combine(root,"art")])!);
        var season=SeasonWorkspace.Festival();
        season.Enabled=true;
        string Send(FestivalTransport handler,bool maps=true)=>FestivalMapUpload.Publish(new Uri("https://portal.invalid/"),
            new string('A',64),season,project,draft.Baseline,draft.Working,maps?images:null,Console.WriteLine,handler).GetAwaiter().GetResult();
        var ok=new FestivalTransport(root);
        Check(Send(ok).Contains("Staff only")&&ok.Calls.SequenceEqual(new[]{"frostlight_bellrunner","frostlight_forest","frostlight_market_preview","frostlight"}),"Staff preview order");
        var fail=new FestivalTransport(root,2);
        try{Send(fail);throw new Exception("Expected failure");}
        catch(InvalidOperationException error){Check(fail.Calls.Count==2&&error.Message.Contains("1 of 3"),"Stop before event after failed map");}
        var only=new FestivalTransport(root);
        Send(only,false);
        Check(only.Calls.SequenceEqual(new[]{"frostlight"}),"Schedule only");
        season.StaffOnly=false;
        try{Send(only);throw new Exception("Expected public refusal");}catch(InvalidDataException){}
        Check(only.Calls.Count==1,"Never send maps while enabling public mode");
        var zone=project.Dungeons.First(m=>m.Kind==MapKind.AdventureZone&&m.Objects.Any(o=>o.Kind==DungeonObjectKind.Harvest));
        var node=zone.Objects.First(o=>o.Kind==DungeonObjectKind.Harvest);
        Check(node.Prize is {ZoneHarvestLimit:0,Charges:3,ZoneDelay:120},"legacy forest timers");
        node.Prize!.ZoneHarvestLimit=6;
        node.Prize.ZoneDelay=35;
        DungeonFiles.Export("harvest-zone.zip",zone,project,draft.Baseline,draft.Working,images);
        using var archive=ZipFile.OpenRead("harvest-zone.zip");
        using var parsed=JsonDocument.Parse(archive.GetEntry("dungeon.json")!.Open());
        var settings=parsed.RootElement.GetProperty("dungeon").GetProperty("objects").EnumerateArray()
            .Single(row=>row.GetProperty("id").GetString()==node.Id).GetProperty("prize");
        Check(settings.GetProperty("zoneHarvestLimit").GetInt32()==6&&settings.GetProperty("respawn").GetInt32()==35,"zone harvest publication");
        Console.WriteLine("PASS legacy zone defaults and explicit harvest settings export");
        Console.WriteLine("PASS verified three matching archives, staff publication, partial failure, schedule-only update and public guard");
    }
}
