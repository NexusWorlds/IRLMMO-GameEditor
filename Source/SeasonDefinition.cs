using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed record SeasonLink(string Kind, string Id)
{
    public override string ToString() => $"{Kind}    ·    {Id}";
}

internal sealed class SeasonDefinition
{
    internal static readonly string[] Kinds = ["Quest","NPC","World event","World boss","Dungeon","Minigame","Vendor","Reward item","Achievement","Currency"];
    internal static readonly string[] Keys = new[] { "home_starter","blacksmith","tailor","leatherworking","alchemy",
        "general_goods","furniture","basic_equipment","auction_house","profession_hall" }
        .Concat(Enumerable.Range(1,7).Select(i => $"residence_{i:00}")).Select(x => $"village_building_{x}_v1")
        .Concat(["home_yard_starter_v1","home_yard_expanded_cottage_v1","guild_hall_courtyard_v1"]).ToArray();
    public string Id { get; set; } = "christmas";
    public string Title { get; set; } = "Christmas";
    public string? ServerRevision {get;set;}
    public bool Enabled { get; set; }
    public bool StaffOnly { get; set; } = true;
    public DateTime? StartsUtc { get; set; }
    public DateTime? EndsUtc { get; set; }
    public IRLMMO.Activities.ArenaRules? Arena {get;set;}
    public IRLMMO.Activities.ProjectRules? Project {get;set;}
    public IRLMMO.Activities.GuildProjectRules? GuildProject {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Authoring.FestivalQuest[]? FestivalQuests {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Authoring.FestivalBook? QuestBook {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Authoring.MarketListing[]? MarketOffers {get;set;}
    public int Snow { get; set; } = 60;
    public bool World { get; set; } = true;
    public bool Home { get; set; } = true;
    public bool Guild { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Activities.SeasonMapPlan? MapPlan {get;set;}
    internal IRLMMO.Activities.SeasonMapPlan Plan=>MapPlan??IRLMMO.Activities.SeasonMapPlan.Defaults(Id);
    public List<SeasonLink> Links { get; set; } = [];
    public Dictionary<string,byte[]> Art { get; set; } = [];
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    internal string Status(DateTime now) => !Enabled ? "Disabled" : now < StartsUtc ? "Scheduled" :
        now >= EndsUtc ? "Ended" : StaffOnly ? "Active for staff" : "Active for everyone";

    internal void Validate()
    {
        if (!Regex.IsMatch(Id,@"\A[a-z][a-z0-9_]{0,47}\z") || string.IsNullOrWhiteSpace(Title) || Title.Length > 80)
            throw new InvalidDataException("Enter a title and an ID starting with a lowercase letter. Use up to 48 lowercase letters, numbers or underscores.");
        if (EndsUtc <= StartsUtc || StartsUtc?.Kind is DateTimeKind.Local or DateTimeKind.Unspecified ||
            EndsUtc?.Kind is DateTimeKind.Local or DateTimeKind.Unspecified)
            throw new InvalidDataException("Use UTC dates with the end after the start.");
        if (Snow is <0 or >100 || Links.Distinct().Count() != Links.Count || Links.Any(l => !Kinds.Contains(l.Kind) ||
            !Regex.IsMatch(l.Id,@"\A[A-Za-z0-9_.:-]{1,128}\z"))) throw new InvalidDataException("Check weather settings and activity IDs.");
        if(Id!="frostlight"&&(Arena!=null||Project!=null||GuildProject!=null||Links.Count!=0)&&Enabled)
            throw new InvalidDataException("Only Frostlight has linked gameplay. Start a new seasonal preset for weather and artwork.");
        Plan.Validate(false);
        if(FestivalQuests!=null){
            if(Id!="frostlight")throw new InvalidDataException("Festival quests need the Frostlight preset.");
            IRLMMO.Authoring.FestivalQuest.Validate(FestivalQuests);
        }
        if(MarketOffers!=null){
            if(Id!="frostlight")throw new InvalidDataException("Choose the correct event for these market offers.");
            IRLMMO.Authoring.ShopRules.Validate(MarketOffers);
        }
        if(QuestBook!=null){
            if(Id!="frostlight" || WorkspaceState.Hash(QuestBook.Routes)!=WorkspaceState.Hash(FestivalQuests))
                throw new InvalidDataException("Check the quest list in Seasonal Events.");
            QuestBook.Validate(Links.Where(l=>l.Kind=="Quest").Select(l=>l.Id));
        }
        Arena?.Validate();
        GuildProject?.Validate();
        if(Enabled)Project?.Validate(StartsUtc,EndsUtc);
        long pixels = 0;
        foreach (var (key, bytes) in Art)
        {
            if (!Keys.Contains(key) || bytes.Length > 8388608) throw new InvalidDataException($"Invalid or oversized image for {key}.");
            var image = Read(bytes, true);
            pixels += image.PixelWidth * image.PixelHeight;
        }
        if (pixels > 8000000 || Art.Values.Sum(b => b.Length) > 33550336)
            throw new InvalidDataException("Reduce image dimensions to stay within 8 million pixels and 32 MiB per season.");
    }

    internal static BitmapSource Read(byte[] bytes, bool png = false)
    {
        using var input = new MemoryStream(bytes);
        var decoder = BitmapDecoder.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var image = decoder.Frames[0];
        if (png && (decoder is not PngBitmapDecoder || image.PixelWidth > 2048 || image.PixelHeight > 2048))
            throw new InvalidDataException("Use a PNG up to 2048 pixels on each side.");
        image.Freeze();
        return image;
    }

    // Preserve the silhouette and alpha. Dust the upper contour of buildings, tint grass in yards.
    internal static byte[] Winter(BitmapSource source, bool yard)
    {
        var scale = Math.Min(1, (yard ? 1152d : 480d) / Math.Max(source.PixelWidth,source.PixelHeight));
        if (scale < 1) source = new TransformedBitmap(source,new ScaleTransform(scale,scale));
        var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32,null,0);
        int w=image.PixelWidth, h=image.PixelHeight;
        var p = new byte[4*w*h];
        image.CopyPixels(p,w*4,0);
        for (int x=0;x<w;x++)
        {
            int top = -1;
            for (int y=0;y<h;y++)
            {
                int i=4*(x+w*y);
                if (p[i+3]<90 || p[i]+p[i+1]+p[i+2]<120) continue;
                if (top<0) top=y;
                double strength;
                if (yard)
                    strength = p[i+1] > p[i+2] && p[i+1] > p[i] ? .84 : .12;
                else {
                    double depth=(y-top)/(double)h;
                    double line=.075+.014*Math.Sin(x*.09)+.008*Math.Cos(x*.17);
                    strength=depth<line ? .92 : depth<line+.015 ? .62 : y<h*.42 ? .18 : 0;
                }
                p[i]=(byte)(p[i]*(1-strength)+255*strength);
                p[i+1]=(byte)(p[i+1]*(1-strength)+245*strength);
                p[i+2]=(byte)(p[i+2]*(1-strength)+227*strength);
            }
        }
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,p,w*4)));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    internal static SeasonDefinition Open(string path)
    {
        var doc = JsonSerializer.Deserialize<SeasonDefinition>(File.ReadAllBytes(path),Json) ?? throw new InvalidDataException();
        doc.Validate();
        return doc;
    }
    internal void Save(string path)
    {
        Validate();
        Write(path, JsonSerializer.SerializeToUtf8Bytes(this,Json));
    }
    static void Write(string path, byte[] data)
    {
        var temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllBytes(temp,data); File.Move(temp,path,true); }
        finally { File.Delete(temp); }
    }
    internal string Export(string path,string? baseRevision=null)
    {
        if(Id=="frostlight" && QuestBook==null)SeasonalQuests.Prepare(this);
        Validate();
        static void Add(ZipArchive zip,string name,byte[] bytes)
        {
            var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
            entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
            using var stream=entry.Open();
            stream.Write(bytes);
        }
        using var pack=new MemoryStream();
        using (var zip=new ZipArchive(pack,ZipArchiveMode.Create,true))
        {
            Add(zip,"scene.json",JsonSerializer.SerializeToUtf8Bytes(new { schema=1,Id,Snow,World,Home,Guild },Json));
            foreach(var key in Art.Keys.Order(StringComparer.Ordinal)) Add(zip,"art/"+key+".png",Art[key]);
        }
        var data=pack.ToArray();
        if(data.Length>33554432) throw new InvalidDataException("Reduce the seasonal pack to 32 MiB.");
        var sha256=Convert.ToHexString(SHA256.HashData(data));
        using var delivery=new MemoryStream();
        using(var zip=new ZipArchive(delivery,ZipArchiveMode.Create,true))
        {
            if(Enabled && Arena is {Layout:null})throw new InvalidDataException("Attach a Map Editor arena before publishing this legacy draft.");
            Plan.Validate(Enabled);
            if(Enabled&&Project!=null&&Plan.ProjectMap==null)throw new InvalidDataException("Select a community tree map in Maps & entry.");
            var header=JsonSerializer.SerializeToUtf8Bytes(new { schema=MapPlan==null?1:2,Id,Title,Enabled,StaffOnly,StartsUtc,EndsUtc,Links,MapPlan,Arena,Project,GuildProject,FestivalQuests,QuestBook,MarketOffers,sha256,bytes=data.Length,baseRevision },Json);
            if(header.Length>65536)throw new InvalidDataException("Arena and activity metadata exceed 64 KiB. Reduce layout complexity.");
            Add(zip,"definition.json",header);
            Add(zip,sha256+".irlseason",data);
        }
        Write(path,delivery.ToArray());
        return $"{Title} exported  ·  {Art.Count} images  ·  {data.Length:N0} bytes  ·  {Links.Count} links";
    }
}
