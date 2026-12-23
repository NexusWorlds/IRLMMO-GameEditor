using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    sealed class PullPortal(string folder,DungeonReleaseInfo[] maps):HttpMessageHandler
    {
        public HttpStatusCode Status=HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Check(req.Method==HttpMethod.Get && req.RequestUri!.AbsolutePath=="/DungeonDownload" &&
                req.Headers.GetValues("X-Dungeon-Key").Single()==new string('B',64),"Only read-only requests with dungeon credential");
            var query=req.RequestUri!.Query;
            var doc=query.Length==0?JsonSerializer.SerializeToUtf8Bytes(maps):
                File.ReadAllBytes(Path.Combine(folder,maps.Single(d=>query=="?id="+d.Id+"&revision="+d.Revision).Id+".zip"));
            var msg=new HttpResponseMessage(Status){Content=new ByteArrayContent(doc)};
            msg.Content.Headers.ContentType=new MediaTypeHeaderValue(query.Length==0?"application/json":"application/zip");
            return Task.FromResult(msg);
        }
    }
    static void CheckMapDraft(string path)
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var draft=ContentFiles.OpenDraft(path);
        var project=draft.Dungeons!;
        var temp=Directory.CreateTempSubdirectory("MapDraft").FullName;
        var images=FestivalMapUpload.Images(Path.Combine(root,"App"));
        images.RescueSource=(display,record)=>display.Look==null?null:
            AvatarPreview.Load(Path.GetFullPath(Path.Combine(root,"../IRLMMO.Android/app/src/main/assets/avatar/layerlab"))).Render(display.Look);
        Console.WriteLine(FestivalMapUpload.RouteSummary(project));
        int index=0;
        foreach(var map in project.Dungeons){
            string file=Path.Combine(temp,(index++)+".zip");
            DungeonFiles.Export(file,map,project,draft.Baseline,draft.Working,images);
            var read=DungeonDownload.Read(File.ReadAllBytes(file),map.Id);
            Console.WriteLine($"PASS {map.Name} {read.Map.Objects.Count(o=>o.Kind==DungeonObjectKind.Enemy && o.Interactable)} selectable enemies");
        }
    }
    static void DungeonPullChecks()
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var folder=Path.Combine(root,"Docs","Frostlight","737");
        var temp=Directory.CreateTempSubdirectory("MapReview").FullName;
        var draft=ContentFiles.OpenDraft(Path.Combine(root,"App","drafts","Default.draft.json"));
        var maps=Directory.GetFiles(folder,"*.zip").Select((file,i)=>new DungeonReleaseInfo(Path.GetFileNameWithoutExtension(file),
            Path.GetFileNameWithoutExtension(file),new[]{"Test","Pre-Release","Published"}[i],Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))),[],0,0)).ToArray();
        var portal=new Uri("https://portal.invalid/");
        var key=new string('B',64);
        using var http=new PullPortal(folder,maps);
        var list=DungeonDownload.List(portal,key,http).GetAwaiter().GetResult();
        Check(list.Length==3,"Missing stages");
        var sources=list.Select(m=>DungeonDownload.Read(DungeonDownload.Fetch(portal,key,m,http).GetAwaiter().GetResult(),m.Id)).ToList();
        var local=new DungeonProject();
        local.Dungeons.Add(new(){Id="prior",Name="Local dungeon"});
        local.Prefabs.Add(new(){Id="keep"});
        var merged=DungeonDownload.Merge(local,draft.Working,sources,temp,false);
        Check(FestivalMapUpload.HasMaps(merged.Project)&&local.Dungeons.Count==1&&merged.Project.Prefabs.Single().Id=="keep","Keep local");
        var summary=FestivalMapUpload.RouteSummary(merged.Project);
        Check(summary.Contains("north edge")&&summary.Contains("east edge"),"Route positions");
        var images=new DungeonImages(temp);
        CheckSyncedDaily(root,temp,images,merged.Project,merged.Working,draft.Baseline);
        foreach(var item in sources){
            var errors=DungeonFiles.Check(item.Map,merged.Project,merged.Working,images);
            Check(errors.Count==0,item.Map.Name+" "+string.Join(" / ",errors.Take(6)));
            var file=Path.Combine(temp,item.Map.Id+".zip");
            DungeonFiles.Export(file,item.Map,merged.Project,draft.Baseline,merged.Working,images);
            var reopened=DungeonDownload.Read(File.ReadAllBytes(file),item.Map.Id);
            Check(reopened.Map.Objects.Count==item.Map.Objects.Count && reopened.Map.Tiles.Count==item.Map.Tiles.Count,"Map content lost");
        }
        var save=Path.Combine(temp,"current.draft.json");
        ContentFiles.SaveDraft(save,draft.Baseline,merged.Working,dungeons:merged.Project);
        var restored=ContentFiles.OpenDraft(save);
        Check(restored.Dungeons!.Dungeons.Count==4 && restored.Dungeons.Prefabs.Count==1,"Persist merged maps");
        try{DungeonDownload.Merge(merged.Project,merged.Working,sources,temp,false);throw new Exception("Silent overwrite");}catch(InvalidOperationException){}
        var again=DungeonDownload.Merge(merged.Project,merged.Working,sources,temp,true);
        Check(again.Project.Dungeons.Count==4 && again.Added==0 && again.Project.Assets.Count==merged.Project.Assets.Count,"Duplicates");
        try{DungeonDownload.Merge(local,draft.Working,[sources[0]],temp,false);throw new Exception("Unlinked");}catch(InvalidDataException){}
        try{DungeonDownload.Read(File.ReadAllBytes(Path.Combine(folder,list[0].Id+".zip")),"wrong");throw new Exception("Identity");}catch(InvalidDataException){}
        http.Status=HttpStatusCode.Forbidden;
        try{DungeonDownload.List(portal,key,http).GetAwaiter().GetResult();throw new Exception("Access");}catch(UnauthorizedAccessException){}
        http.Status=HttpStatusCode.Conflict;
        try{DungeonDownload.Fetch(portal,key,list[0],http).GetAwaiter().GetResult();throw new Exception("Stale");}catch(InvalidDataException){}
        var seed=Path.Combine(root,"TestDungeonServer","server","IRLMMO.Api","PublishedDungeons","IRLMMOTestDungeon.zip");
        if(File.Exists(seed))Console.WriteLine("Legacy import: "+DungeonDownload.Read(File.ReadAllBytes(seed)).Map.Name);
        Console.WriteLine("PASS all stages, Default content, round trip, links, overwrite, artwork, identity, access and stale revisions. Added records "+merged.Added);
    }

    static void CheckSyncedDaily(string root,string temp,DungeonImages images,DungeonProject project,ContentSnapshot current,ContentSnapshot baseline)
    {
        const string id="adventure.frostlight_bellrunner.heart_of_frostlight";
        var village=project.Dungeons.Single(d=>d.Id=="frostlight_bellrunner");
        var copy=ContentFiles.Copy(current);
        var original=copy.Quests.Single(q=>q.Id==id);
        var snapshot=Path.Combine(root,"App","cache","server-snapshot.json");
        var synced=File.Exists(snapshot)?ContentFiles.OpenSnapshot(snapshot).Quests.SingleOrDefault(q=>q.Id==id):null;
        var daily=synced??original;
        (daily.AdditionalFields??=new())["server"]=JsonSerializer.SerializeToElement(new {key=id,targetKind="inventory_items"});
        copy.Quests.Remove(original);
        copy.Quests.Add(daily);
        var file=Path.Combine(temp,"village-after-sync.zip");
        DungeonFiles.Export(file,village,project,baseline,copy,images);
        using(var zip=System.IO.Compression.ZipFile.OpenRead(file))
        using(var linked=JsonDocument.Parse(zip.GetEntry("linked-content.json")!.Open())){
            var records=linked.RootElement.GetProperty("definitions").EnumerateArray()
                .ToDictionary(r=>r.GetProperty("id").GetString()!,r=>r.GetProperty("record"));
            Check(records.ContainsKey(id),"Server sync dropped Santa's daily from the village ZIP");
            var quest=records[id];
            Check(quest.GetProperty("cadence").GetString()=="Daily"&&quest.GetProperty("mailOverflowRewards").GetBoolean()
                &&quest.GetProperty("gold").GetInt64()==0&&quest.GetProperty("experience").GetInt64()==0
                &&quest.GetProperty("objectives")[0].GetProperty("kind").GetString()=="inventory_items"
                &&quest.GetProperty("conditions").GetArrayLength()==3&&quest.GetProperty("rewards")[0].GetProperty("target").GetString()=="frostlight.idol"
                &&new[]{"winterberry_sprig","rimeglass_shard","solstice_ember","idol"}.All(k=>records.ContainsKey("frostlight."+k)),
                "Daily terms and all inventory records must survive sync");
        }
        Check(!project.Dungeons.Where(d=>d!=village).SelectMany(d=>DungeonFiles.LocalQuests(d,copy)).Any(q=>q.Id==id),"Daily leaked to another map");
        copy.Quests.Remove(daily);
        Check(DungeonFiles.Check(village,project,copy,images).Any(x=>x.Contains("Heart of Frostlight")),"Missing daily must block export");
        Console.WriteLine("PASS Santa daily after sync, all reagents, idol and missing daily check. Snapshot available: "+(synced!=null));
    }
}
