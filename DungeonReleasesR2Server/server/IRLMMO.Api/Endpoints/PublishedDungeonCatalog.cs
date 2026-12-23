using System.IO.Compression;
using System.Text;
using System.Text.Json;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Api.Endpoints;

internal sealed record DungeonPackage(string DungeonJson, string LinkedContentJson, IReadOnlyDictionary<string, byte[]> Assets);
internal sealed record PublishedDungeon(TestDungeonLayout Layout, string UnlockQuestId, string Description, DungeonPackage? Package)
{
    public string Id => Layout.Map.Id;
    public string Stage {get; internal set;} = "Published";
    public string Revision {get; init;} = "";
    public bool Private => Stage!="Published";
    public string Label => Private ? $"[{Stage}] {Layout.Map.Name}" : Layout.Map.Name;
    public bool Allows(bool allTesters, bool allUnlocked) => Private ? allTesters :
        Stage=="Published" && (string.IsNullOrEmpty(UnlockQuestId) || allUnlocked);
    public bool CanChange(string? target, bool manager, out string next)
    {
        next="";
        if(!manager || !Private || target?.Split('|') is not [var version,var from,var to] ||
           version!=Revision || from!=Stage || to==from || to is not ("Test" or "Pre-Release" or "Published"))return false;
        next=to;return true;
    }
}

internal static class PublishedDungeonCatalog
{
    internal const int Limit=40*1024*1024;
    internal const string TestId="22b80187df0b45a3be5b26e6b01b8cbf";
    private static IReadOnlyList<PublishedDungeon>? current;
    public static IReadOnlyList<PublishedDungeon> All => current ??= Load();
    internal static PublishedDungeon TestDungeon => All.Single(d=>d.Id==TestId);
    internal static PublishedDungeon[] Replace(IEnumerable<PublishedDungeon> items,PublishedDungeon item) =>
        items.Where(d=>d.Id!=item.Id).Append(item).OrderBy(d=>d.Layout.Map.Name).ToArray();

    internal static void Activate(IReadOnlyList<PublishedDungeon> next)
    {
        WorldObjectiveCatalog.RegisterDungeonQuests(next.Where(d=>!d.Private)
            .SelectMany(d=>d.Layout.Missions.Values).Select(m=>m.Definition));
        current=next;
    }

    internal static PublishedDungeon[] Load()
    {
        var assembly=typeof(PublishedDungeonCatalog).Assembly;
        using var seed=assembly.GetManifestResourceStream("IRLMMO.Api.TestDungeonContent.DungeonSeed.json")
            ?? throw new InvalidDataException("Missing Test Dungeon seed.");
        var initial=Parse(JsonSerializer.Deserialize<byte[]>(seed)!);
        if(initial.Id!=TestId)throw new InvalidDataException("Incorrect Test Dungeon ID.");
        PublishedDungeon[] items=[initial];
        foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith("IRLMMO.Api.PublishedDungeons.",StringComparison.Ordinal)
            && n.EndsWith(".zip",StringComparison.Ordinal)&&!n.EndsWith(".IRLMMOTestDungeon.zip",StringComparison.Ordinal))){
            using var file=assembly.GetManifestResourceStream(name)!;
            using var bytes=new MemoryStream();file.CopyTo(bytes);
            var entry=Parse(bytes.ToArray());
            if(entry.Id==TestId)continue;
            if(string.IsNullOrWhiteSpace(entry.UnlockQuestId))throw new InvalidDataException("Missing published unlock quest.");
            entry.Stage="Published";
            items=Replace(items,entry);
        }
        return items;
    }

    internal static PublishedDungeon Parse(byte[] bytes)
    {
        if(bytes.Length>Limit)throw new InvalidDataException("Dungeon exceeds 40 MiB.");
        using var archive=new ZipArchive(new MemoryStream(bytes,false),ZipArchiveMode.Read);
        if(archive.Entries.Count>2048 || archive.Entries.Sum(e=>e.Length)>Limit ||
           archive.Entries.Select(e=>e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=archive.Entries.Count)
            throw new InvalidDataException("Duplicate paths or oversized package.");
        var map=Read(archive,"dungeon.json");
        var linked=Read(archive,"linked-content.json");
        using var document=JsonDocument.Parse(map);
        var root=document.RootElement;
        var scene=root.GetProperty("dungeon");
        if(root.GetProperty("kind").GetString()!="handcrafted" || root.GetProperty("formatVersion").GetInt32() is <1 or >9 ||
           scene.GetProperty("width").GetInt32() is <1 or >1024 || scene.GetProperty("height").GetInt32() is <1 or >1024)
            throw new InvalidDataException("Unsupported dungeon format or dimensions.");
        var layout=TestDungeonLayout.ReadPackage(map,linked);
        if(string.IsNullOrWhiteSpace(layout.Map.Id)||layout.Map.Id.Length>128||string.IsNullOrWhiteSpace(layout.Map.Name)
            ||layout.Map.MinimumRecommendedLevel<1||layout.Map.MaximumRecommendedLevel<layout.Map.MinimumRecommendedLevel ||
            !layout.CanWalk(layout.Map.Entrance,new TestDungeonRun(layout).Open))
            throw new InvalidDataException("Invalid dungeon identity, levels or entrance.");
        string key=layout.Map.UnlockQuestId?.Trim()??"";
        var art=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        long pixels=0;
        foreach(var asset in root.GetProperty("assets").EnumerateArray()){
            var name=asset.GetProperty("file").GetString();
            if(string.IsNullOrWhiteSpace(name)||name!=Path.GetFileName(name)||name.Contains('\\')||!name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid artwork path.");
            if(!art.TryGetValue(name,out var image)){
                image=Read(archive,"assets/"+name);
                if(image.Length<33||!image.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
                    throw new InvalidDataException("Invalid PNG artwork.");
                art.Add(name,image);
                int w=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(16));
                int h=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(20));
                if(w is <1 or >16384||h is <1 or >16384||(pixels+=(long)w*h)>64000000)
                    throw new InvalidDataException("Dungeon artwork is too large.");
            }
            if(asset.GetProperty("tileWidth").GetInt32()<1||asset.GetProperty("tileHeight").GetInt32()<1||asset.GetProperty("columns").GetInt32()<1)
                throw new InvalidDataException("Invalid artwork grid.");
        }
        var pkg=new DungeonPackage(Encoding.UTF8.GetString(map),Encoding.UTF8.GetString(linked),art);
        _=DungeonPresentation.For(pkg);
        return new PublishedDungeon(layout,key,layout.Map.Description??"",pkg) {
            Stage="Test", Revision=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))
        };
    }

    static byte[] Read(ZipArchive archive,string name)
    {
        var entry=archive.GetEntry(name)??throw new InvalidDataException($"Missing {name}.");
        using var stream=entry.Open();
        var data=new byte[checked((int)entry.Length)];
        stream.ReadExactly(data);
        if(stream.ReadByte()!=-1)throw new InvalidDataException("Incorrect entry size.");
        return data;
    }
}
