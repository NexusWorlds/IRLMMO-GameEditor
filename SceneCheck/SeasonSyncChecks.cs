using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    sealed class SeasonReadTransport(Uri endpoint,byte[] bytes,string revision):HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            string path="SeasonDownload?id=frostlight"+(Calls==2?"&revision="+revision:"");
            Check(request.Method==HttpMethod.Get&&request.RequestUri==new Uri(endpoint,path),"Unexpected season sync destination");
            Check(request.Headers.GetValues("X-Dungeon-Key").Single()==new string('B',64),"Missing dungeon code");
            var response=new HttpResponseMessage(HttpStatusCode.OK);
            if(Calls==2){
                response.Content=new ByteArrayContent(bytes);
                response.Content.Headers.ContentType=new("application/zip");
            }else response.Content=new StringContent(JsonSerializer.Serialize(new{
                id="frostlight",published=true,revision,enabled=false,staffOnly=true,
                projectKey="great_tree",edition="2026",total=150,goal=500,contributors=2
            }),System.Text.Encoding.UTF8,"application/json");
            return Task.FromResult(response);
        }
    }
    static void SeasonSyncChecks()
    {
        var season=SeasonWorkspace.Festival();
        season.Project=new(){Edition="2026",DailyTokens=37};
        var file=Path.GetTempFileName();
        byte[] data;
        try{season.Export(file);data=File.ReadAllBytes(file);}
        finally{File.Delete(file);}
        string revision=Convert.ToHexStringLower(SHA256.HashData(data));
        foreach(string address in new[]{ServerSnapshotClient.DefaultPortal,"https://portal.invalid/staff/","http://localhost:5081/"}){
            var portal=ServerSnapshotClient.PortalAddress(address);
            using var handler=new SeasonReadTransport(portal,data,revision);
            SeasonRead Read(bool full)=>SeasonSync.Read(portal,new string('B',64),season.Id,full,handler).GetAwaiter().GetResult();
            var result=Read(true);
            Check(result.Event?.Project?.DailyTokens==37&&result.Event.ServerRevision==revision&&handler.Calls==2,"Season sync did not load the published project");
            Check(Read(false) is {Event:null,Info.Total:150}&&handler.Calls==3,"Status-only refresh retrieved an archive");
        }
        foreach(string address in new[]{"http://portal.invalid/","http://192.168.1.72:5082/","http://192.168.1.73:5081/","http://192.168.1.72:5081/other/"}){
            var portal=ServerSnapshotClient.PortalAddress(address);
            using var handler=new SeasonReadTransport(portal,data,revision);
            bool rejected=false;
            try{SeasonSync.Read(portal,new string('B',64),season.Id,true,handler).GetAwaiter().GetResult();}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected&&handler.Calls==0,"Unexpected HTTP portal received an editor request");
        }
        Console.WriteLine("Season sync passed for the configured LAN portal, HTTPS and loopback. Four other HTTP addresses blocked before transfer.");
    }
}
