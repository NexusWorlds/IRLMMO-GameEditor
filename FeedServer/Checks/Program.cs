using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Admin.Services;
using IRLMMO.Admin.Services.Feed;
using IRLMMO.GameEditor;

// Isolated release rehearsal with temporary signing keys and in-memory HTTP.
var dir = Directory.CreateTempSubdirectory("IRLMMO-Pack-");
try { await Rehearse(dir.FullName); }
finally { dir.Delete(true); }

static void Require(bool result,string name)
{
    if (!result) throw new Exception("Failed "+name);
    Console.WriteLine("PASS "+name);
}
static async Task Reject(Func<Task> operation,string text)
{
    try { await operation(); }
    catch(InvalidDataException e) when(e.Message.Contains(text,StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("PASS rejected "+text);
        return;
    }
    throw new Exception("Expected rejection "+text);
}

static async Task Rehearse(string root)
{
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    using var android=RSA.Create(2048);
    using var windows=RSA.Create(2048);
    File.WriteAllText(Path.Combine(root,"android-content-public.pem"),android.ExportSubjectPublicKeyInfoPem());
    File.WriteAllText(Path.Combine(root,"windows-public.pem"),windows.ExportSubjectPublicKeyInfoPem());
    static JsonObject Sign(byte[] bytes,RSA key,RSASignaturePadding mode) => new()
    {
        ["payload"]=Convert.ToBase64String(bytes),
        ["signature"]=Convert.ToBase64String(key.SignData(bytes,HashAlgorithmName.SHA256,mode))
    };
    string manifest=Path.Combine(root,"manifest.json");
    var active=Sign(JsonSerializer.SerializeToUtf8Bytes(new Release("0.0.112","0.0.96","win-x64","stable",
        Hash([0]),50,"windows-zip-v1",Hash([1]),null)),windows,RSASignaturePadding.Pss);
    active["policy"]=new JsonObject { ["androidPublished"]=704,["windowsMinimum"]="0.0.96" };
    File.WriteAllText(manifest,active.ToJsonString());
    var data=RandomNumberGenerator.GetBytes(4*1024*1024+8192);
    var digest=Hash(data);
    var file=Path.Combine(root,"Both-test.zip");
    void Generate(long revision,bool bad=false,bool restore=false,string target="0.0.112",bool wrongKey=false)
    {
        using var stream=new FileStream(file,FileMode.Create,FileAccess.Write);
        using var zip=new ZipArchive(stream,ZipArchiveMode.Create);
        void Entry(string name,byte[] bytes)
        {
            using var entry=zip.CreateEntry(name,CompressionLevel.NoCompression).Open();
            entry.Write(bytes);
        }
        var names="avatar pets enemies inventory combat-vfx documents media.index world crafting interiors interface music sounds".Split(' ');
        var change=new PackFile("world.irlpak",digest,data.Length,[digest]);
        var files=names.Select(n=>n=="world"&&!restore?change:new PackFile(n=="media.index"?n:n+".irlpak",Hash([2]),20,[])).ToArray();
        var a=Sign(JsonSerializer.SerializeToUtf8Bytes(new {format="irlmmo-android-packs-v1",build=704,revision,files},JsonSerializerOptions.Web),
            wrongKey?windows:android,RSASignaturePadding.Pkcs1);
        var w=Sign(JsonSerializer.SerializeToUtf8Bytes(new WindowsCatalog("irlmmo-windows-packs-v1",target,revision,
            restore?[]:[change]),JsonSerializerOptions.Web),windows,RSASignaturePadding.Pss);
        Entry("android.json",JsonSerializer.SerializeToUtf8Bytes(a));
        Entry("windows.json",JsonSerializer.SerializeToUtf8Bytes(w));
        if(!restore)Entry("packs/"+digest+".irlpak",bad?new byte[data.Length]:data);
    }

    var bridge=new Bridge(root);
    using var client=new FeedClient(new Uri("https://fixture.invalid/"),new string('B',64),bridge);
    Task<FeedResult> Stage()=>client.Stage(file,new Progress<string>(),default);
    Generate(1);
    bridge.Interrupt=true;
    bridge.LostReply=true;
    var proposal=await Stage();
    Require(!bridge.LostReply && !bridge.Interrupt && bridge.Resumed && proposal.Revision==1 && proposal.Android=="704","resumed upload and combined preview");
    Require(File.ReadAllText(manifest)==active.ToJsonString() && !File.Exists(Path.Combine(root,"android.json")),"no publication during staging");
    await Reject(()=>client.Publish(proposal with {Ticket="invalid"},default),"expired");
    bridge.CanPublish=false;
    await Reject(()=>client.Publish(proposal,default),"expired");
    bridge.CanPublish=true;
    File.AppendAllText(manifest," ");
    await Reject(()=>client.Publish(proposal,default),"changed since validation");
    await client.Publish(await Stage(),default);
    var verify=await client.Check("verify",default);
    var signed=JsonNode.Parse(File.ReadAllText(manifest))!;
    Require(verify.Revision==1 && JsonNode.DeepEquals(active["payload"],signed["payload"]) &&
        JsonNode.DeepEquals(active["policy"],signed["policy"]) && Directory.GetFiles(Path.Combine(root,"packs")).Length==1,
        "both downloads, policy preservation and shared piece");
    bridge.Corrupt=true;
    await Reject(()=>client.Check("verify",default),"hash mismatch");
    bridge.Corrupt=false;
    await Reject(Stage,"already published");
    Generate(2,bad:true);
    await Reject(Stage,"corrupt transfer");
    Generate(2,target:"0.0.111");
    await Reject(Stage,"targets");
    Generate(2,wrongKey:true);
    await Reject(Stage,"Invalid signature");
    Generate(2,restore:true);
    var reset=await Stage();
    await client.Publish(reset,default);
    Require((await client.Check("verify",default)).Revision==2,"higher-revision restore to both bundled sets");
    await client.Check("discard",default);
}

sealed class Bridge(string root) : HttpMessageHandler
{
    public bool Interrupt,Resumed,Corrupt,LostReply;
    public bool CanPublish=true;
    private readonly Guid actor=Guid.NewGuid();
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        var uri=request.RequestUri!;
        if(request.Method==HttpMethod.Get)
        {
            if(request.Headers.Contains("X-Pack-Key"))throw new Exception("Code leaked into public download");
            string path=uri.AbsolutePath switch
            {
                "/desktop/manifest.json"=>"manifest.json",
                "/content/android/manifest.json"=>"android.json",
                var p when p.StartsWith("/desktop/packs/") || p.StartsWith("/content/packs/") => "packs/"+Path.GetFileName(p),
                _=>throw new Exception("Unexpected download")
            };
            var bytes=File.ReadAllBytes(Path.Combine(root,path));
            if(Corrupt && path.StartsWith("packs/"))bytes[^1]^=1;
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
        }
        if(request.Headers.GetValues("X-Pack-Key").Single()!=new string('B',64))throw new Exception("Expected pack code");
        var action=uri.Segments[^1];
        var body=await request.Content!.ReadAsByteArrayAsync(ct);
        var req=action=="chunk"
            ? new FeedUpload.Request(request.Headers.GetValues("X-Feed-Hash").Single(),long.Parse(request.Headers.GetValues("X-Offset").Single()))
            : JsonSerializer.Deserialize<FeedUpload.Request>(body,JsonSerializerOptions.Web)!;
        if(Interrupt && action=="chunk" && req.Bytes>0)
        {
            Interrupt=false;
            throw new HttpRequestException("Simulated interruption");
        }
        using var http=new HttpClient(this,false);
        var response=await FeedUpload.Execute(root,http,uri,actor,action,req,new MemoryStream(body),body.Length,()=>Task.FromResult(CanPublish),ct);
        if(LostReply && action=="chunk"){
            LostReply=false;
            throw new HttpRequestException("Simulated lost acknowledgement");
        }
        if(action=="begin" && response.Offset==FeedUpload.Block)Resumed=true;
        return new(HttpStatusCode.OK){Content=JsonContent.Create(response)};
    }
}

namespace IRLMMO.GameEditor
{
    internal static class ServerSnapshotClient
    {
        internal static bool IsConnectionKey(string key)=>key.Length==64 && key.All(Uri.IsHexDigit);
    }
}
