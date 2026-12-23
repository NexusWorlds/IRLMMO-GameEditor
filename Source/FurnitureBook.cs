using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRLMMO.Placement;

namespace IRLMMO.GameEditor;

internal sealed class DecorPiece
{
    public PositionRules? Positioning {get;set;}
    internal PositionRules Rules=>Positioning??PositionRules.Default(Id,LayerType=="floor_decoration",Wall);
    internal bool Wall => Category.Equals("Wall decor",StringComparison.OrdinalIgnoreCase);
    internal void Mount(){
        Rotation="upright"; LayerType="floor_decoration";
        FootprintDepthCm=10; FootprintWidthCm=Width;
        LiftCm=Math.Clamp(LiftCm==0?115:LiftCm,95,135);
    }
    public string Id {get;set;}="";
    public string Name {get;set;}="";
    public string Collection {get;set;}="Custom";
    public string Category {get;set;}="";
    public string Description {get;set;}="";
    public int Width {get;set;}=160;
    public int Depth {get;set;}=155;
    public int FootprintWidthCm {get;set;}=120;
    public int FootprintDepthCm {get;set;}=90;
    public int LiftCm {get;set;}
    public string Scope {get;set;}="both";
    public string PlacementEligibility {get;set;}="indoor";
    public string LayerType {get;set;}="furniture";
    public string Rotation {get;set;}="rotate";
    public bool SwapAxes {get;set;}
    public string Glow {get;set;}="none";
    public int BrightnessPercent {get;set;}=100;
    internal bool EmitsLight=>Glow!="none"&&BrightnessPercent>0;
    internal byte GlowAlpha(long elapsedMs){
        if(!EmitsLight)return 0;
        int pulse=135+(int)(32*Math.Sin(elapsedMs/600d));
        return (byte)Math.Min(255,pulse*BrightnessPercent/100);
    }
    public string[] Art {get;set;}=["","","",""];
    public string VendorId {get;set;}="";
    public string RecipeId {get;set;}="";
    public int PriceGold {get;set;}
    [JsonIgnore] public bool Reference {get;set;}
    [JsonIgnore] public string Label => Reference ? Name+"  ·  original" : Name;
    public DecorPiece Copy(){
        var copy=(DecorPiece)MemberwiseClone();
        copy.Art=Art.ToArray();
        copy.Reference=false;
        return copy;
    }
    internal int Facing(int angle)=>Rotation=="directional"?((angle+45)%360)/90:0;
    internal int Turn(int angle)=>Rotation=="rotate"?-angle:0;
    internal string Image(int facing)=>Art[facing]==""?Art[0]:Art[facing];
}
internal sealed record DecorPlacement(string Id,string Room,int X,int Y,int Angle){
    public string Instance {get;init;}=Guid.NewGuid().ToString("N");
    public Adjustment Adjustment {get;init;}=new();
}
internal sealed partial class FurnitureBook
{
    internal const string Prefix="item.home.furniture.";
    internal static readonly string[] Categories=["Banners","Beds","Decorations","Fountains","Lighting","Plants & trees",
        "Rugs","Seating","Shelves","Statues","Storage","Tables","Wall decor"];
    internal static string DefaultCategory(string key){
        bool Is(string name)=>key==name||key.StartsWith(name+"_",StringComparison.Ordinal);
        if(Is("simple_chair")||Is("hearth_chair")||Is("lion_throne")||Is("velvet_seat"))return "Seating";
        if(Is("simple_table")||Is("oak_nightstand"))return "Tables";
        if(Is("simple_bed"))return "Beds";
        if(Is("spell_library"))return "Shelves";
        if(Is("jade_fern")||Is("frostlight_tree")||Is("frostlight_pine"))return "Plants & trees";
        if(Is("starwell"))return "Fountains";
        if(Is("sun_lamp")||Is("ember_hearth")||Is("mana_spire"))return "Lighting";
        if(Is("guild_lion"))return "Statues";
        if(Is("guild_standard"))return "Banners";
        if(Is("woven_rug"))return "Rugs";
        if(Is("wardrobe")||Is("weapons_rack")||Is("jewelry_stand")||Is("oak_dresser")||Is("ruby_coffer"))return "Storage";
        return "Decorations";
    }
    public List<DecorPiece> Pieces {get;set;}=[];
    public Dictionary<string,byte[]> Images {get;set;}=[];
    public List<DecorPlacement> Layout {get;set;}=[];
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    internal static readonly (string Name,string Key,int Width,int Depth)[] References=[
        ("Simple chair","simple_chair",85,145),("Simple table","simple_table",160,155),("Simple bed","simple_bed",210,135),
        ("Woven rug","woven_rug",210,105),("Wardrobe","wardrobe",150,210),("Weapons rack","weapons_rack",180,240),
        ("Jewelry stand","jewelry_stand",150,150)];
    internal static readonly (string Label,string Hex)[] Colours=[("Ruby","#D72137"),("Azure","#2481E2"),("Emerald","#12AB67"),
        ("Amethyst","#9539CD"),("Rose","#F26098"),("Amber","#F4A31C"),("Jade","#119B9B"),("Midnight","#384577")];
    internal static readonly string[] Modes=["rotate","upright","directional"];
    internal static readonly string[] Scopes=["both","home","guild"];
    internal static readonly string[] Environments=["indoor","outdoor","indoor_or_outdoor"];
    internal static readonly string[] Layers=["furniture","floor_decoration"];
    internal static readonly string[] Glows=["none","firelight","arcane","frost","nature"];
    internal static readonly string[] GlowHex=["#000000","#FFAD33","#C055FF","#61DDFF","#6AF082"];
    internal static BitmapSource Decode(byte[] data){
        if(data.Length is <24 or >3145728 || !data.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
            throw new InvalidDataException("Use a PNG up to 3 MiB.");
        for(int pos=16;pos<=20;pos+=4)
            if(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos,4)) is <1 or >1024)
                throw new InvalidDataException("Each sprite must be at most 1024 × 1024.");
        return SeasonDefinition.Read(data,true);
    }
    internal string Store(byte[] bytes){
        var hash=Convert.ToHexString(SHA256.HashData(bytes));
        Images.TryAdd(hash,bytes);
        return hash;
    }
    internal static byte[] Png(BitmapSource image){
        var enc=new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using var stream=new MemoryStream();
        enc.Save(stream);
        return stream.ToArray();
    }
    // The two original sheets are authored as evenly spaced 3x3 sprite grids.
    static BitmapSource Cell(BitmapSource sheet,int i,int grid=3,int shift=0){
        int w=sheet.PixelWidth/grid,h=sheet.PixelHeight/grid;
        var tile=new CroppedBitmap(sheet,new Int32Rect(i%grid*w,i/grid*h+shift,w,h));
        var src=new FormatConvertedBitmap(tile,PixelFormats.Bgra32,null,0);
        var data=new byte[w*h*4]; src.CopyPixels(data,w*4,0);
        int l=w,r=0,t=h,b=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(data[(y*w+x)*4+3]>=80){
            l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
        }
        var trimmed=new CroppedBitmap(src,new Int32Rect(l,t,r-l+1,b-t+1));
        double scale=Math.Min(1,320d/Math.Max(trimmed.PixelWidth,trimmed.PixelHeight));
        return scale<1?new TransformedBitmap(trimmed,new ScaleTransform(scale,scale)):trimmed;
    }
    internal static byte[] Dye(BitmapSource src,int hue,int tolerance,string hex){
        var target=(Color)ColorConverter.ConvertFromString(hex);
        var image=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
        int w=image.PixelWidth,h=image.PixelHeight;
        var data=new byte[w*h*4];image.CopyPixels(data,w*4,0);
        for(int i=0;i<data.Length;i+=4){
            double r=data[i+2],g=data[i+1],b=data[i],hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b)),d=hi-lo;
            if(d<8||hi<20||data[i+3]==0)continue;
            double degrees=(60*(hi==r?(g-b)/d:hi==g?2+(b-r)/d:4+(r-g)/d)+360)%360;
            double distance=Math.Abs(degrees-hue);
            double mix=Math.Clamp((tolerance-Math.Min(distance,360-distance))/8,0,1)*Math.Clamp((d/hi-.08)*6,0,1);
            byte Shift(double c,double t)=>(byte)Math.Clamp(Math.Round(c+(lo+d*t/255-c)*mix),0,255);
            data[i]=Shift(b,target.B);data[i+1]=Shift(g,target.G);data[i+2]=Shift(r,target.R);
        }
        return Png(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4));
    }
    internal string Unique(string basis){
        string key=basis;
        for(int n=2;Pieces.Any(p=>p.Id==key)||References.Any(r=>Prefix+r.Key==key);n++)key=basis+"_"+n;
        return key;
    }
    // Orthographic diagonal views. Keep the foot on the same pivot and the glass vertical.
    static BitmapSource Lantern(BitmapSource sheet,int side){
        var post=new CroppedBitmap(sheet,new Int32Rect(0,0,627,1254));
        var arm=new CroppedBitmap(sheet,new Int32Rect(627,0,627,600));
        var glass=new CroppedBitmap(sheet,new Int32Rect(627,600,627,654));
        bool near=side is 0 or 3;
        int offset=near?92:-92;
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new MatrixTransform(.266,0,0,.266,128,-6));
            void Post()=>dc.DrawImage(post,new Rect(-311,0,627,1254));
            if(near)Post();
            dc.PushTransform(new ScaleTransform(side<2?1:-1,1));
            dc.PushTransform(new MatrixTransform(1,offset/284d,0,1,0,350));
            dc.DrawImage(arm,new Rect(-138,-320,627,600));
            dc.Pop();
            dc.Pop();
            dc.DrawImage(glass,new Rect((side<2?284:-284)-290,350+74+offset-62,627,654));
            if(!near)Post();
            dc.Pop();
        }
        var output=new RenderTargetBitmap(256,320,96,96,PixelFormats.Pbgra32);
        output.Render(visual);
        return output;
    }
    static readonly Lazy<FurnitureBook> Prototype=new(BuildStarter);
    internal static FurnitureBook Starter(){
        var prototype=Prototype.Value;
        return new FurnitureBook{Edition=3,Pieces=prototype.Pieces.Select(p=>p.Copy()).ToList(),
            Images=prototype.Used().ToDictionary(k=>k,k=>prototype.Images[k])};
    }
    static FurnitureBook BuildStarter(){
        var book=new FurnitureBook();
        var specs=new (string Key,string Name,string Group,int Width,int FootW,int FootD,string Where,string Glow)[]{
            ("hearth_chair","Hearthside armchair","Hearth",136,110,88,"indoor","none"),
            ("oak_nightstand","Oak nightstand","Hearth",92,78,60,"indoor","none"),
            ("spell_library","Spellbook shelf","Arcane",182,164,70,"indoor","none"),
            ("jade_fern","Jade fern","Garden",106,64,60,"indoor_or_outdoor","none"),
            ("lion_throne","Lionheart throne","Royal",222,184,135,"indoor","none"),
            ("starwell","Starwell fountain","Garden",270,245,205,"outdoor","frost"),
            ("ember_hearth","Emberstone hearth","Hearth",220,196,98,"indoor","firelight"),
            ("frostlight_tree","Frostlight tree","Frostlight",212,135,120,"indoor_or_outdoor","none"),
            ("frostlight_snowman","Frostlight snowman","Frostlight",158,112,100,"outdoor","none"),
            ("velvet_seat","Velvet footstool","Royal",105,96,74,"indoor","none"),
            ("oak_dresser","Copperoak dresser","Hearth",168,150,76,"indoor","none"),
            ("sun_lamp","Sunkeeper lantern","Garden",130,79,74,"indoor_or_outdoor","firelight"),
            ("guild_lion","Crowned sentinel","Guild",330,280,220,"indoor_or_outdoor","none"),
            ("guild_standard","Lionguard standard","Guild",238,128,94,"indoor_or_outdoor","none"),
            ("ruby_coffer","Ruby coffer","Royal",155,136,86,"indoor","none"),
            ("frostlight_gifts","Frostlight presents","Frostlight",126,106,83,"indoor_or_outdoor","none"),
            ("frostlight_pine","Snowbound pine","Frostlight",255,165,140,"outdoor","none"),
            ("mana_spire","Runestone spire","Arcane",198,164,132,"indoor_or_outdoor","arcane")};
        foreach(var (file,start) in new[]{("GuildFurnishings.png",0),("RoyalFurnishings.png",9)}){
            using var input=typeof(FurnitureBook).Assembly.GetManifestResourceStream(file)!;
            var sheet=BitmapFrame.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            for(int i=0;i<9;i++){
                var s=specs[start+i];
                var img=Cell(sheet,i);
                book.Pieces.Add(new(){Id=Prefix+s.Key,Name=s.Name,Collection=s.Group,Category=DefaultCategory(s.Key),Width=s.Width,
                    Depth=(int)Math.Round(s.Width*(double)img.PixelHeight/img.PixelWidth),FootprintWidthCm=s.FootW,
                    FootprintDepthCm=s.FootD,Scope=s.Group=="Guild"?"guild":"both",PlacementEligibility=s.Where,
                    Glow=s.Glow,Art=[book.Store(Png(img)),"","",""]});
            }
        }
        using(var parts=typeof(FurnitureBook).Assembly.GetManifestResourceStream("lampParts.png")!){
            var sheet=BitmapFrame.Create(parts,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var lamp=book.Pieces[11];
            lamp.Rotation="directional";
            lamp.Width=180;lamp.Depth=225;
            for(int side=0;side<4;side++)lamp.Art[side]=book.Store(Png(Lantern(sheet,side)));
        }
        foreach(var (file,indices) in new (string,int[])[]{("royalSides",[4,1,2]),("hallSides",[12,13,14]),("homeSides",[-1,10]),
            ("gardenSides",[3,5]),("winterSides",[6,7,8]),("magicSides",[15,16]),("chairSheet",[0]),("stoolSheet",[9]),("crystalSheet",[17])}){
            using var input=typeof(FurnitureBook).Assembly.GetManifestResourceStream(file+".png")!;
            var sheet=BitmapFrame.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            for(int row=0;row<indices.Length;row++){
                int index=indices[row];if(index<0)continue;
                var p=book.Pieces[index];p.Rotation="directional";
                if(indices.Length==1){
                    for(int side=0;side<4;side++){
                        int cell=index==17?(4-side)%4:side;
                        var img=Cell(sheet,cell,2);
                        if(side==0)p.Depth=(int)Math.Round(p.Width*(double)img.PixelHeight/img.PixelWidth);
                        p.Art[side]=book.Store(Png(img));
                    }
                }else for(int side=1;side<=3;side++){
                    int shift=index is 7 or 8?-10:index==10?-12:0;
                    p.Art[side]=book.Store(Png(Cell(sheet,row*3+side-1,3,shift)));
                }
            }
        }
        foreach(var (index,name,factor) in new[]{(4,"High king’s throne",1.65),(5,"Grand starwell",1.85),(7,"Great Frostlight tree",2.25),(17,"Nexus of the guild",1.8)}){
            var p=book.Pieces[index].Copy();p.Id+="_grand";p.Name=name;p.Collection="Guild";p.Scope="guild";
            p.Width=(int)(p.Width*factor);p.Depth=(int)(p.Depth*factor);
            p.FootprintWidthCm=(int)(p.FootprintWidthCm*factor);p.FootprintDepthCm=(int)(p.FootprintDepthCm*factor);
            book.Pieces.Add(p);
        }
        foreach(var (index,hue) in new[]{(0,352),(4,230),(9,295),(13,240)})
            foreach(var (label,hex) in Colours.Where(c=>c.Label!=(index switch{0=>"Ruby",9=>"Amethyst",_=>"Azure"})).Take(4)){
                var copy=book.Pieces[index].Copy(); copy.Id+="_"+label.ToLowerInvariant();copy.Name+=" · "+label;
                for(int i=0;i<4;i++)copy.Art[i]=book.Store(Dye(Decode(book.Images[copy.Art[i]]),hue,38,hex));
                book.Pieces.Add(copy);
            }
        book.AddCottageCollection();
        return book;
    }

    internal void Validate(){
        var ids=new HashSet<string>(References.Select(x=>Prefix+x.Key));
        foreach(var p in Pieces){
            if(!p.Rules.Valid)throw new InvalidDataException("Check positioning settings for "+p.Name);
            if(!Regex.IsMatch(p.Id,@"\Aitem\.home\.furniture\.[a-z][a-z0-9_]{0,74}\z")||!ids.Add(p.Id))
                throw new InvalidDataException("Use a unique furniture ID with lowercase letters, digits and underscores. Check "+p.Id);
            if(string.IsNullOrWhiteSpace(p.Category)||p.Category.Length>50)
                throw new InvalidDataException("Choose a category of up to 50 characters for "+p.Name);
            if(string.IsNullOrWhiteSpace(p.Name)||p.Name.Length>100||string.IsNullOrWhiteSpace(p.Collection)||
               !Modes.Contains(p.Rotation)||!Scopes.Contains(p.Scope)||!Environments.Contains(p.PlacementEligibility)||
               !Layers.Contains(p.LayerType)||!Glows.Contains(p.Glow)||p.BrightnessPercent is <0 or >200||p.PriceGold<0||
               new[]{p.Width,p.Depth,p.FootprintWidthCm,p.FootprintDepthCm}.Any(v=>v is <5 or >1500)||Math.Abs((long)p.LiftCm)>700||
               p.Art.Length!=4||p.Art[0]==""||p.Art.Any(a=>a!=""&&!Images.ContainsKey(a)))
                throw new InvalidDataException("Check name, collection, art and dimensions (5–1500 cm) for "+p.Id);
        }
        foreach(var hash in Used()){
            var bytes=Images[hash];
            if(hash!=Convert.ToHexString(SHA256.HashData(bytes)))throw new InvalidDataException("Invalid sprite checksum.");
            Decode(bytes);
        }
        if(Layout.Any(x=>!ids.Contains(x.Id)||x.Angle<0||x.Angle>=360||x.Angle%15!=0))throw new InvalidDataException("Invalid room sample.");
    }
    IEnumerable<string> Used()=>Pieces.SelectMany(p=>p.Art).Where(k=>k.Length>0).Distinct().Order(StringComparer.Ordinal);
    internal static FurnitureBook Open(string path){
        var book=JsonSerializer.Deserialize<FurnitureBook>(File.ReadAllBytes(path),Json)??throw new InvalidDataException();
        foreach(var piece in book.Pieces)
            if(string.IsNullOrWhiteSpace(piece.Category)&&piece.Id.StartsWith(Prefix,StringComparison.Ordinal))
                piece.Category=DefaultCategory(piece.Id[Prefix.Length..]);
        foreach(var p in book.Pieces.Where(p=>p.Wall)){
            // Earlier versions forced all wall items indoors, even on import.
            if(book.Edition<3&&p.PlacementEligibility=="indoor")p.PlacementEligibility="indoor_or_outdoor";
            p.Mount();
        }
          book.Validate();
        return book;
    }
    internal void Save(string path){
        Validate();
        var doc=new FurnitureBook{Edition=Edition,Pieces=Pieces,Layout=Layout,Images=Used().ToDictionary(k=>k,k=>Images[k])};
        ContentFiles.WriteAtomic(path,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(doc,Json)));
    }
    internal void Export(string path){
        Validate();
        var furnishings=Pieces.Select(p=>new {p.Id,p.Name,p.Description,p.Collection,p.Scope,p.PlacementEligibility,p.LayerType,positioning=p.Rules,p.Width,p.Depth,p.LiftCm,
            p.FootprintWidthCm,p.FootprintDepthCm,p.Rotation,p.VendorId,p.RecipeId,p.PriceGold,iconKey=p.Id});
        ContentFiles.WriteAtomic(path,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(new{schema=1,furnishings},Json)));
    }
    internal Dictionary<string,byte[]> Pack(){
        Validate();
        // Omit the default to preserve the reviewed catalogue for unchanged designs.
        var originals=Originals.Value;
        var entries=Pieces.Concat(originals.Pieces.Where(p=>p.Rotation=="directional")).Select(p=>new {p.Id,p.Width,p.Depth,p.LiftCm,p.Rotation,p.Glow,p.Art,p.Scope,p.LayerType,
            positioning=p.Rules,wall=p.Wall?true:(bool?)null, swapAxes=p.SwapAxes?true:(bool?)null,
            brightnessPercent=p.BrightnessPercent==100?(int?)null:p.BrightnessPercent});
        var hashes=entries.SelectMany(p=>p.Art).Where(h=>h.Length>0).Distinct().Order(StringComparer.Ordinal).ToArray();
        var files=new Dictionary<string,byte[]>();
        for(int page=0;page<16;page++){
            var sprites=hashes.Where(h=>Convert.ToInt32(h[..1],16)==page).ToDictionary(k=>k,k=>Images.TryGetValue(k,out var data)?data:originals.Images[k]);
            var bytes=JsonSerializer.SerializeToUtf8Bytes(sprites,Json);
            if(bytes.Length>8*1024*1024)throw new InvalidDataException($"Sprite page {page} is full. Reduce PNG resolution.");
            files.Add($"page{page}.json",bytes);
        }
        var options=new JsonSerializerOptions(Json){DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull};
        files.Add("catalog.json",JsonSerializer.SerializeToUtf8Bytes(new{schema=1,entries,wallRuns=FurnitureRoom.Runs},options));
        if(files["catalog.json"].Length>1024*1024||files.Values.Sum(b=>b.Length)>80*1024*1024)throw new InvalidDataException("Furniture pack is too large.");
        return files;
    }
    internal void Stage(string folder){
        var files=Pack();
        Directory.CreateDirectory(folder);
        var old=files.Keys.ToDictionary(k=>k,k=>File.Exists(Path.Combine(folder,k))?File.ReadAllBytes(Path.Combine(folder,k)):null);
        var written=new List<string>();
        try{
            foreach(var (file,data) in files){
                if(old[file]?.SequenceEqual(data)==true)continue;
                ContentFiles.WriteAtomic(Path.Combine(folder,file),tmp=>File.WriteAllBytes(tmp,data));
                written.Add(file);
            }
        }catch{
            foreach(string f in written){
                var path=Path.Combine(folder,f);
                if(old[f] is {} bytes)File.WriteAllBytes(path,bytes);else File.Delete(path);
            }
            throw;
        }
    }
}
