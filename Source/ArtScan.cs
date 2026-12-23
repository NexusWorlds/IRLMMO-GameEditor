using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal record PackGraphic(string Id, string Name, string Category, string Source, string File, string Fingerprint,
    int Width, int Height, string? Entry = null, Int32Rect? Region = null);
internal sealed class ArtScan
{
    public string Stamp { get; set; } = "";
    public List<PackGraphic> Art { get; set; } = [];
    public Dictionary<string, string> SameAs { get; set; } = new();
    public Dictionary<string, string> SourceNames { get; set; } = new();
    public List<string> Warnings { get; set; } = [];
    public int Read { get; set; }
    public int Repeated { get; set; }
    public int Existing { get; set; }
    public int EditorOnly { get; set; }
    public string Summary => $"{Read:N0} images   ·   {Art.Count:N0} new   ·   {Existing:N0} matched   ·   {Repeated:N0} repeats   ·   {Warnings.Count} warnings";
    public static readonly string Cache = Path.Combine(AppContext.BaseDirectory, "cache", "art");
    public static readonly string DefaultPath = @"D:\_Projects\IRLMMO\_art packs";
    private static readonly string[] Extensions = [".png",".webp",".jpg",".jpeg",".bmp",".gif",".tiff"];
    static bool Raster(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
    static bool Useful(string path) => !path.Contains("__MACOSX") && !Path.GetFileName(path).StartsWith("._") &&
        !Path.GetFileNameWithoutExtension(path).EndsWith("_screenshot",StringComparison.OrdinalIgnoreCase);
    static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    static string Key(string name) => Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
    internal static string Classify(string path)
    {
        var p = path.Replace('\\','/').ToLowerInvariant();
        if (p.StartsWith("backgrounds/")) return "Backgrounds";
        if (p.Contains("bagsandboxes")) return "Bags & chests";
        if (p.Contains("rpginventoryiconspackvol1/")){
            if(p.Contains("/weapons/"))return "Weapons";
            if(p.Contains("/armor/"))return "Armour & shields";
            if(p.Contains("book_"))return "Books & scrolls";
            if(p.Contains("bandage"))return "Potions & food";
            if(p.Contains("border"))return "Interface";
            var name=Path.GetFileNameWithoutExtension(p);
            if(name.StartsWith("coins"))return "Currency";
            if(name.StartsWith("key"))return "Keys";
            if(name.StartsWith("net"))return "Tools";
            if(name.StartsWith("scroll"))return "Books & scrolls";
            if(name.Contains("satchel"))return "Bags & chests";
            if(name.StartsWith("mug"))return "Potions & food";
            if(Regex.IsMatch(name,"feather|liquid|magicdust|rune|seed"))return "Crafting materials";
        }
        if (p.Contains("skillicon") || p.Contains("/skills/")) return "Abilities";
        if (p.StartsWith("gui icons/") || p.StartsWith("game icons/")) return "Interface";
        if (p.Contains("resource commodity")) {
            string name=Path.GetFileNameWithoutExtension(p);
            if(Regex.IsMatch(name,"^(axe|cleaver|pitchfork|schyte|scissors|tongs|wedge|wheelbarrow|grinding|needle|trap|bellows|mortar)"))return "Tools";
            if(Regex.IsMatch(name,"^(grape|bandaid|olive|coffee|pear(?!l)|spices|salt|sugar|tea)"))return "Potions & food";
            if(Regex.IsMatch(name,"^(boots|clothing|gloves|soldier)"))return "Armour & shields";
            if(Regex.IsMatch(name,"^(barrel|basket)"))return "Bags & chests";
            if(name.StartsWith("bow"))return "Weapons";
            if(name.StartsWith("coin"))return "Currency";
            if(name.StartsWith("book"))return "Books & scrolls";
            if(name.StartsWith("painting"))return "Furniture";
            var k=IconCatalogue.Category(name);
            if (k is "Tools" or "Potions & food") return k;
            if (Regex.IsMatch(p,@"(hammer|anvil|plough|saw|trowel|pickaxe|shovel|chisel|hoe|rake|scythe|spade|knife|drill)")) return "Tools";
            if (Regex.IsMatch(p,@"(egg|honey|flour|milk|meat|bread|apple|liquor|butter|wine|beer|fish|carrot|wheat|cheese)")) return "Potions & food";
            return "Crafting materials";
        }
        if (p.Contains("weapons_and_armors")) {
            if (Regex.IsMatch(p,@"/(rings|necklace)/|_(nk|rn)_")) return "Jewellery";
            if (Regex.IsMatch(p,@"/(arrows|axes|books?|bows_and_crossbows|knives|maces_and_hammers|staffs)/|sword|axe|bow|staff|wand|dagger|knife|mace|hammer")) return "Weapons";
            return "Armour & shields";
        }
        return IconCatalogue.Category(p);
    }

    private static BitmapSource Decode(Stream stream)
    {
        var source = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
        if ((long)source.PixelWidth*source.PixelHeight>32000000) throw new InvalidDataException("Image exceeds 32 megapixels");
        return source;
    }

    internal static BitmapSource Load(PackGraphic row)
    {
        using var file=File.OpenRead(row.File);
        using var zip=row.Entry==null?null:new ZipArchive(file,ZipArchiveMode.Read);
        using var part=zip?.GetEntry(row.Entry!)?.Open();
        using var buffered=part==null?null:new MemoryStream();
        if(part!=null){part.CopyTo(buffered!);buffered!.Position=0;}
        var image=Decode((Stream?)buffered ?? file);
        if (row.Region is {} crop) image=new CroppedBitmap(image,crop);
        if (Hash(Pixels(image))!=row.Fingerprint) throw new IOException("Artwork changed. Rescan assets before using it.");
        image.Freeze();
        return image;
    }
    private static byte[] Pixels(BitmapSource image)
    {
        var converted=new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
        var bytes=new byte[8+converted.PixelWidth*converted.PixelHeight*4];
        BitConverter.GetBytes(image.PixelWidth).CopyTo(bytes,0);
        BitConverter.GetBytes(image.PixelHeight).CopyTo(bytes,4);
        converted.CopyPixels(bytes,converted.PixelWidth*4,8);
        return bytes;
    }
    internal static void Save(BitmapSource image, string path, int max)
    {
        var ratio=Math.Min(1d,max/(double)Math.Max(image.PixelWidth,image.PixelHeight));
        var frame=ratio<1 ? new TransformedBitmap(image,new ScaleTransform(ratio,ratio)) : image;
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(frame));
        using var output=new MemoryStream(); png.Save(output);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllBytes(temp,output.ToArray());
            if(File.Exists(path)){
                if(!File.ReadAllBytes(path).SequenceEqual(output.ToArray())) throw new IOException($"Existing art differs at {path}");
            } else File.Move(temp,path);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    public static string Thumb(PackGraphic row)=>Path.Combine(Cache,row.Fingerprint+".png");
    // Compare small premultiplied colour grids only across different resolutions.
    // Same-size images must match exactly, so recolours and near-identical frames survive.
    private sealed record Sample(string Id, int W,int H,byte[] Grid);
    private sealed class Matches
    {
        readonly Dictionary<string,string> hashes=new();
        readonly Dictionary<int,List<Sample>> buckets=new();
        public string Add(string id,BitmapSource b,out string hash)
        {
            var pixels=Pixels(b);hash=Hash(pixels);
            if(hashes.TryGetValue(hash,out var previous))return previous;
            int width=b.PixelWidth,height=b.PixelHeight;
            const int n=16;
            var grid=new byte[n*n*4]; var sum=0;
            for(int y=0;y<n;y++) for(int x=0;x<n;x++) {
                int x0=x*width/n,x1=Math.Max(x0+1,(x+1)*width/n);
                int y0=y*height/n,y1=Math.Max(y0+1,(y+1)*height/n);
                for(int c=0;c<4;c++){
                    long v=0;
                    for(int j=y0;j<y1;j++) for(int i=x0;i<x1;i++) v+=pixels[8+(j*width+i)*4+c];
                    var a=(byte)(v/((x1-x0)*(y1-y0)));
                    grid[4*(y*n+x)+c]=a;sum+=a;
                }
            }
            int bucket=sum/(grid.Length*4);
            for(int q=bucket-1;q<=bucket+1;q++) {
                if(!buckets.TryGetValue(q,out var candidates))continue;
                foreach(var other in candidates) {
                    if(other.W==width && other.H==height || Math.Abs(other.W*(double)height/width-other.H)>1.2)continue;
                    int delta=0,max=0;
                    for(int i=0;i<grid.Length;i++) {
                        int d=Math.Abs(grid[i]-other.Grid[i]);delta+=d;max=Math.Max(max,d);
                        if(delta>grid.Length*1.8 || max>18)break;
                    }
                    if(delta<=grid.Length*1.8 && max<=18)return hashes[hash]=other.Id;
                }
            }
            if(!buckets.TryGetValue(bucket,out var list)) buckets[bucket]=list=[];
            list.Add(new(id,width,height,grid));
            return hashes[hash]=id;
        }
    }

    internal static ArtScan Run(string folder, string? android, bool fresh=false, Action<string>? progress=null)
    {
        var result=new ArtScan();
        var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
        var files=Directory.GetFiles(folder,"*",options).Where(Useful).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var locals=android==null?[]:IconCatalogue.DrawableFiles(android).Where(Raster).ToArray();
        var layouts=Directory.GetFiles(AppContext.BaseDirectory,"*.json")
            .Where(p=>p.EndsWith(".layout.json")||p.EndsWith(".editor.json")||p.EndsWith(".component.json")).ToArray();
        string stamp=Hash(Encoding.UTF8.GetBytes("v6\n"+string.Join("\n",files.Concat(locals).Concat(layouts).Select(path=>{
            var f=new FileInfo(path);return path+"|"+f.LastWriteTimeUtc.Ticks+"|"+f.Length;
        }))));
        Directory.CreateDirectory(Cache);
        var index=Path.Combine(Cache,"library.json");
        if(!fresh && File.Exists(index)){
            try{
                var saved=JsonSerializer.Deserialize<ArtScan>(File.ReadAllBytes(index));
                if(saved?.Stamp==stamp && saved.Art.All(a=>File.Exists(Thumb(a))))return saved;
            }catch(JsonException){}
        }
        result.Stamp=stamp;
        var matches=new Matches();
        var editor=new HashSet<string>();
        var seen=new HashSet<string>();
        void Try(string context,Action operation) {
            try{ operation(); }
            catch(Exception ex) when(ex is not OutOfMemoryException) {result.Warnings.Add(context+" - "+ex.Message);}
        }
        progress?.Invoke("Comparing Android and editor graphics…");
        foreach(var path in locals) Try(path,()=>{
            var key=Path.GetFileNameWithoutExtension(path);
            using var f=File.OpenRead(path);
            var found=matches.Add(key,Decode(f),out _);
            if(found!=key) result.SameAs[key]=found;
        });
        foreach(var path in layouts) Try(path,()=>{
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            if(!json.RootElement.TryGetProperty("images",out var images) || images.ValueKind!=JsonValueKind.Object)return;
            foreach(var pair in images.EnumerateObject()){
                if(pair.Value.ValueKind!=JsonValueKind.String || !seen.Add(pair.Value.GetString()!))continue;
                Try(path+" / "+pair.Name,()=>{
                    using var stream=new MemoryStream(pair.Value.GetBytesFromBase64());
                    editor.Add(matches.Add("editor:"+pair.Name,Decode(stream),out _));
                });
            }
        });
        result.EditorOnly=editor.Count;
        var existing=locals.Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var ids=new HashSet<string>();
        void Collect(string file,string? entry,string relative,BitmapSource b,Int32Rect? region=null,int number=0)
        {
            var title=Path.GetFileNameWithoutExtension(relative)+(region==null?"":"_"+number);
            string stem=Key(title); if(stem.Length>45)stem=stem[..45];
            string candidate="pack_"+stem+"_"+Hash(Pixels(b))[..16];
            var id=matches.Add(candidate,b,out var fingerprint);
            result.Read++;
            if(result.Read%100==0)progress?.Invoke($"Comparing artwork  ·  {result.Read:N0} images");
            if(id!=candidate || existing.Contains(candidate) || !ids.Add(candidate)){
                if(ids.Contains(id))result.Repeated++;
                else result.Existing++;
                result.SourceNames.TryAdd(id,relative);
                return;
            }
            var label=IconCatalogue.DisplayName(title);
            if(relative.Contains("weapons_and_armors/",StringComparison.OrdinalIgnoreCase)){
                var parts=relative.Split('/');
                if(parts.Length>=3){
                    var prefix=IconCatalogue.DisplayName(parts[^2] is "black" or "transparent"?parts[^3]:parts[^2]);
                    if(!label.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))label=prefix+" / "+label;
                }
            }
            var art=new PackGraphic(id,label,Classify(relative),relative,file,fingerprint,b.PixelWidth,b.PixelHeight,entry,region);
            if(!File.Exists(Thumb(art))) Save(b,Thumb(art),108);
            result.Art.Add(art);
        }
        void Scan(string file,string? entry,Stream stream) {
            var relative=Path.GetRelativePath(folder,file).Replace('\\','/')+(entry==null?"":"!/"+entry);
            var b=Decode(stream);
            var meta=file+".grid.json";
            var m=Regex.Match(Path.GetFileNameWithoutExtension(relative),@"(?:sheet|atlas|grid)[_ -](\d{1,4})x(\d{1,4})$",RegexOptions.IgnoreCase);
            int width=0,height=0;
            if(entry==null && File.Exists(meta)){
                using var json=JsonDocument.Parse(File.ReadAllBytes(meta));
                width=json.RootElement.GetProperty("cellWidth").GetInt32();
                height=json.RootElement.GetProperty("cellHeight").GetInt32();
            } else if(m.Success) {width=int.Parse(m.Groups[1].Value);height=int.Parse(m.Groups[2].Value);}
            else {Collect(file,entry,relative,b);return;}
            if(width<1 || height<1 || b.PixelWidth%width!=0 || b.PixelHeight%height!=0 || (long)b.PixelWidth/width*b.PixelHeight/height>5000)
                throw new InvalidDataException("Check the sprite grid dimensions");
            int number=0;
            for(int y=0;y<b.PixelHeight;y+=height)for(int x=0;x<b.PixelWidth;x+=width) {
                var rect=new Int32Rect(x,y,width,height);number++;
                var cell=new CroppedBitmap(b,rect);
                if(Pixels(cell).Skip(8).Any(v=>v!=0))Collect(file,entry,relative,cell,rect,number);
            }
        }
        foreach(var path in files.OrderByDescending(p=>p.Contains(@"\512\")).ThenBy(p=>p.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))) Try(path,()=>{
            if(Raster(path)) {using var f=File.OpenRead(path);Scan(path,null,f);}
            else if(path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){
                using var z=ZipFile.OpenRead(path);
                foreach(var entry in z.Entries.Where(x=>Raster(x.FullName)&&Useful(x.FullName))) Try(entry.FullName,()=>{
                    if(entry.Length>64000000)throw new InvalidDataException("Oversized ZIP member");
                    using var input=entry.Open();using var bytes=new MemoryStream();input.CopyTo(bytes);bytes.Position=0;Scan(path,entry.FullName,bytes);
                });
            }
        });
        File.WriteAllBytes(index,JsonSerializer.SerializeToUtf8Bytes(result));
        return result;
    }
}
