using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed record DungeonRouteInfo(string To,int X,int Y,bool Edge);
internal sealed record DungeonReleaseInfo(string Id,string Name,string Stage,string Revision,
    DungeonRouteInfo[] Routes,int Hostiles,int Selectable)
{
    internal string Details => string.Join("   •   ",Routes.Select(r=>$"{r.To} ({r.X}, {r.Y}) {(r.Edge?"edge":"interior")}")
        .Concat(Hostiles>0?new[]{$"{Selectable}/{Hostiles} enemies clickable"}:Array.Empty<string>()));
}
internal static class DungeonDownload
{
    const int Limit=40*1024*1024;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web){RespectNullableAnnotations=true};
    static async Task<byte[]> Get(Uri portal,string key,DungeonReleaseInfo? map,HttpMessageHandler? handler)
    {
        if(!ServerSnapshotClient.IsConnectionKey(key))throw new InvalidDataException("Use the dungeon code from Dungeon testing.");
        using var client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false},handler==null)
            {Timeout=TimeSpan.FromSeconds(100),MaxResponseContentBufferSize=map==null?4*1024*1024:Limit};
        string url="DungeonDownload"+(map==null?"":"?id="+Uri.EscapeDataString(map.Id)+"&revision="+Uri.EscapeDataString(map.Revision));
        using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(portal,url));
        request.Headers.Add("X-Dungeon-Key",key);
        using var response=await client.SendAsync(request).ConfigureAwait(false);
        if(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Get a fresh dungeon code. Manage dungeon releases is required.");
        if(response.StatusCode==HttpStatusCode.Conflict)throw new InvalidDataException("The map changed. Refresh the server list and choose again.");
        if(!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType!=(map==null?"application/json":"application/zip"))
            throw new InvalidDataException($"Cannot read maps (HTTP {(int)response.StatusCode}). Check the portal address and Dungeon Sync server update.");
        var bytes=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        if(map!=null && Hash(bytes)!=map.Revision)throw new InvalidDataException("Map revision mismatch. Refresh the server list.");
        return bytes;
    }
    static string Hash(byte[] data)=>Convert.ToHexStringLower(SHA256.HashData(data));
    internal static async Task<DungeonReleaseInfo[]> List(Uri portal,string key,HttpMessageHandler? handler=null)
    {
        var maps=JsonSerializer.Deserialize<DungeonReleaseInfo[]>(await Get(portal,key,null,handler).ConfigureAwait(false),Json)
            ?? throw new InvalidDataException("Missing map list.");
        if(maps.Select(d=>d.Id).Distinct().Count()!=maps.Length || maps.Any(d=>string.IsNullOrWhiteSpace(d.Id)||
            d.Revision.Length!=64||!d.Revision.All(Uri.IsHexDigit)))throw new InvalidDataException("Invalid map list.");
        return maps;
    }
    internal static Task<byte[]> Fetch(Uri portal,string key,DungeonReleaseInfo map,HttpMessageHandler? handler=null)=>Get(portal,key,map,handler);
    internal sealed record Entry(string Category,string Id,JsonElement Record);
    sealed record Package(int FormatVersion,DungeonDefinition Dungeon,DungeonAsset[] Assets,string[]? ArenaSheets=null);
    internal sealed record Source(DungeonDefinition Map,DungeonAsset[] Art,Entry[] Links,Dictionary<string,byte[]> Images);
    internal static Source Read(byte[] bytes,string? expectedId=null)
    {
        if(bytes.Length>Limit)throw new InvalidDataException("Map exceeds 40 MiB.");
        using var archive=new ZipArchive(new MemoryStream(bytes,false));
        if(archive.Entries.Count>2048 || archive.Entries.Sum(e=>e.Length)>Limit ||
            archive.Entries.Select(e=>e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=archive.Entries.Count)
            throw new InvalidDataException("Invalid dungeon archive size or duplicate entries.");
        byte[] Load(string path){
            var entry=archive.GetEntry(path)??throw new InvalidDataException("Missing "+path);
            using var stream=entry.Open();
            var data=new byte[checked((int)entry.Length)];
            stream.ReadExactly(data);
            if(stream.ReadByte()!=-1)throw new InvalidDataException("Invalid entry size.");
            return data;
        }
        var p=JsonSerializer.Deserialize<Package>(Load("dungeon.json"),Json)??throw new InvalidDataException("Missing map.");
        var map=p.Dungeon;
        if(archive.GetEntry("authoring.json")!=null){
            var original=JsonSerializer.Deserialize<DungeonDefinition>(Load("authoring.json"),Json);
            if(original==null || original.Id!=map.Id || original.Width!=map.Width || original.Height!=map.Height || original.Arena!=null)
                throw new InvalidDataException("Mismatched editor map source.");
            map=original;
        }
        if(p.FormatVersion is <1 or >10 || string.IsNullOrWhiteSpace(map.Id) || expectedId!=null && map.Id!=expectedId ||
            map.Width is <1 or >1024 || map.Height is <1 or >1024 || map.MetersPerTile<=0)
            throw new InvalidDataException("Unsupported map format, dimensions or identity.");
        using var linked=JsonDocument.Parse(Load("linked-content.json"));
        var links=linked.RootElement.GetProperty("definitions").Deserialize<Entry[]>(Json)??[];
        // Runtime exports bake portraits and gather markers into atlases. Restore authored bindings.
        if(archive.GetEntry("authoring.json")==null)foreach(var obj in map.Objects)
            if(obj.AssetId is string id && (obj.Kind==DungeonObjectKind.Harvest && id.StartsWith("harvest_",StringComparison.Ordinal) ||
               obj.Display!=null && (id.StartsWith("rescue_npc_",StringComparison.Ordinal)||id.StartsWith("rescue_item_",StringComparison.Ordinal)))){
                obj.AssetId=null; obj.SpriteIndex=0;
            }
        var art=new List<DungeonAsset>();
        var images=new Dictionary<string,byte[]>();
        foreach(var id in DungeonFiles.UsedArt(map).Union(p.ArenaSheets??[])){
            var a=p.Assets.SingleOrDefault(s=>s.Id==id)??throw new InvalidDataException("Missing artwork "+id);
            var ext=Path.GetExtension(a.File).ToLowerInvariant();
            if(ext is not (".png" or ".jpg" or ".jpeg") || Path.GetFileName(a.File)!=a.File ||
                a.TileWidth<1||a.TileHeight<1||a.Columns<1||a.Rows<1||(long)a.Columns*a.Rows>4096)
                throw new InvalidDataException("Invalid map artwork.");
            var data=Load("assets/"+a.File);
            var sha=Hash(data);
            if(!sha.Equals(a.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Artwork hash mismatch for "+a.Name);
            using var input=new MemoryStream(data,false);
            var image=BitmapDecoder.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
            if((long)a.TileWidth*a.Columns!=image.PixelWidth || (long)a.TileHeight*a.Rows!=image.PixelHeight)
                throw new InvalidDataException("Artwork dimensions changed for "+a.Name);
            // Only content-addressed paths are written, never a path supplied by an archive.
            var file=sha+ext;
            art.Add(a with {File=file});images[file]=data;
        }
        return new(map,art.ToArray(),links,images);
    }
    internal static (DungeonProject Project,ContentSnapshot Working,int Added) Merge(DungeonProject local,
        ContentSnapshot current,IReadOnlyList<Source> sources,string directory,bool replace,bool completeCatalogue=false)
    {
        var next=new DungeonProject {Workspace=local.Workspace};
        next.Prefabs.AddRange(local.Prefabs);next.Dungeons.AddRange(local.Dungeons);next.Assets.AddRange(local.Assets);
        var data=ContentFiles.Copy(current);
        var seen=new HashSet<string>();
        int added=0;
        void Include<T>(ICollection<T> list,Entry e) where T:ContentRecord {
            if(list.Any(d=>d.Id==e.Id))return;
            var record=e.Record.Deserialize<T>(Json);
            if(record==null || record.Id!=e.Id)throw new InvalidDataException("Invalid linked record "+e.Id);
            list.Add(record);added++;
        }
        foreach(var source in sources){
            var map=source.Map;
            if(!seen.Add(map.Id))throw new InvalidDataException("Duplicate selection for "+map.Name);
            int index=next.Dungeons.FindIndex(d=>d.Id==map.Id);
            if(index<0)next.Dungeons.Add(map);
            else if(replace)next.Dungeons[index]=map;
            else throw new InvalidOperationException("Already in draft: "+map.Name);
            foreach(var a in source.Art){
                var prior=next.Assets.FirstOrDefault(x=>x.Id==a.Id);
                if(prior==null)next.Assets.Add(a);
                else if(!prior.Sha256.Equals(a.Sha256,StringComparison.OrdinalIgnoreCase)||prior.TileWidth!=a.TileWidth||
                    prior.TileHeight!=a.TileHeight||prior.Columns!=a.Columns||prior.Rows!=a.Rows)
                    throw new InvalidDataException("Existing artwork conflicts with "+a.Name);
            }
            foreach(var e in source.Links)switch(e.Category){
                case "enemy": Include(data.Enemies,e);break;
                case "npc": Include(data.Npcs,e);break;
                case "quest": Include(data.Quests,e);break;
                case "item": Include(data.Items,e);break;
                case "story_dialogue": Include(data.StoryDialogues,e);break;
            }
        }
        if(!completeCatalogue) foreach(var source in sources)
            foreach(var route in source.Map.Objects)
                if(route.Passage?.ToMap is {Length:>0} target && next.Dungeons.All(m=>m.Id!=target))
                    throw new InvalidDataException($"Select the linked map {target} together with {source.Map.Name}.");
        Directory.CreateDirectory(directory);
        foreach(var (name,bytes) in sources.SelectMany(s=>s.Images)){
            var file=Path.Combine(directory,name);
            if(!File.Exists(file))ContentFiles.WriteAtomic(file,tmp=>File.WriteAllBytes(tmp,bytes));
            else if(Hash(File.ReadAllBytes(file))!=Hash(bytes))throw new InvalidDataException("Existing artwork file is damaged. "+name);
        }
        return (next,data,added);
    }
}