using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRLMMO.Placement;

namespace IRLMMO.GameEditor;

internal sealed partial class FurnitureBook
{
    public int Edition {get;set;}
    internal static readonly Lazy<FurnitureBook> Originals=new(BuildOriginals);
    readonly List<DecorPiece> additions=[];
    static BitmapSource SpriteSource(string file){
        using var stream=typeof(FurnitureBook).Assembly.GetManifestResourceStream(file)??throw new InvalidOperationException(file);
        return BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
    }
    static BitmapSource Cut(BitmapSource src,int column,int row,int[] xs,int[] ys){
        var tile=new CroppedBitmap(src,new Int32Rect(xs[column],ys[row],xs[column+1]-xs[column],ys[row+1]-ys[row]));
        return Cell(tile,0,1);
    }
    static FurnitureBook BuildOriginals(){
        var book=new FurnitureBook();
        var cottage=SpriteSource("cottageTurns.png");
        var shop=SpriteSource("workshopTurns.png");
        foreach(var (name,key,width,depth) in References){
            var path="home_furniture_"+key+(key is "wardrobe" or "weapons_rack" or "jewelry_stand"?"_v1":"");
            var front=SpriteSource(path+".webp");
            double scale=Math.Min(1,320d/Math.Max(front.PixelWidth,front.PixelHeight));
            var original=new DecorPiece{Reference=true,Id=Prefix+key,Name=name,Collection="Originals",Category=DefaultCategory(key),
                Width=width,Depth=depth,FootprintWidthCm=(int)(width*.68),FootprintDepthCm=(int)(depth*.55),
                LayerType=key=="woven_rug"?"floor_decoration":"furniture",
                Art=[book.Store(Png(scale<1?new TransformedBitmap(front,new ScaleTransform(scale,scale)):front)),"","",""]};
            if(key=="simple_table"){original.FootprintWidthCm=110;original.FootprintDepthCm=90;}
            if(key!="woven_rug"){
                original.Rotation="directional";
                original.SwapAxes=key=="simple_bed";
                var row=key switch{"simple_chair" or "wardrobe"=>0,"simple_table" or "weapons_rack"=>1,_=>2};
                for(int side=1;side<4;side++){
                    int col=key=="weapons_rack"?3-side:side-1;
                    var img=Cell(key.StartsWith("simple_",StringComparison.Ordinal)?cottage:shop,3*row+col);
                    original.Art[side]=book.Store(Png(img));
                }
            }
            book.Pieces.Add(original);
        }
        return book;
    }
    // Existing libraries receive the new items once. Respect edits, removed items and matching user IDs.
    internal int Upgrade(){
        if(Edition>=3)return 0;
        if(Edition==2){Edition=3;return 0;}
        var existing=Pieces.Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
        int count=0;
        var starter=Prototype.Value;
        foreach(var piece in starter.additions){
            if(Edition==1&&!piece.Id.StartsWith(Prefix+"tabletop_",StringComparison.Ordinal))continue;
            if(!existing.Add(piece.Id))continue;
            foreach(var key in piece.Art.Where(k=>k!=""))Images.TryAdd(key,starter.Images[key]);
            Pieces.Add(piece.Copy());count++;
        }
        Edition=3;
        return count;
    }
    void AddCottageCollection(){
        void Add(DecorPiece p){Pieces.Add(p);additions.Add(p);}
        var sheets=new Dictionary<string,BitmapSource>();
        BitmapSource Sheet(string name){
            if(!sheets.TryGetValue(name,out var image))sheets[name]=image=SpriteSource(name+".png");
            return image;
        }
        const string both="indoor_or_outdoor";
        void Solid(string sheet,int row,string id,string title,string category,int width,int fw,int fd,
            string where="indoor",string glow="none",bool reverse=false){
            var group=id.StartsWith("frostlight_",StringComparison.Ordinal)?"Frostlight":id.StartsWith("simple_",StringComparison.Ordinal)?"Simple":"Artisan";
            var piece=new DecorPiece{Id=Prefix+id,Name=title,Collection=group,Category=category,Width=width,
                FootprintWidthCm=fw,FootprintDepthCm=fd,PlacementEligibility=where,Rotation="directional",Glow=glow};
            int[] xs=sheet switch{"artisanA"=>[0,348,620,942,1254],"artisanB"=>[0,372,625,943,1254],_=>[0,313,627,940,1254]};
            int[] ys=sheet switch{"artisanB"=>[0,330,587,850,1254],_=>[0,320,620,942,1254]};
            for(int side=0;side<4;side++){
                var art=Cut(Sheet(sheet),reverse?(4-side)%4:side,row,xs,ys);
                if(side==0)piece.Depth=(int)Math.Round(width*(double)art.PixelHeight/art.PixelWidth);
                piece.Art[side]=Store(Png(art));
            }
            Add(piece);
        }
        Solid("homesteadA",0,"simple_bench","Plank bench","Seating",181,162,54,both);
        Solid("homesteadA",1,"simple_stool","Kitchen stool","Seating",78,65,57,both);
        Solid("homesteadA",2,"simple_trunk","Iron latch trunk","Storage",137,120,72,both);
        Solid("homesteadA",3,"simple_shelves","Pine shelves","Shelves",132,114,54);
        Solid("frostlightFloor",0,"simple_pail","Rope bucket","Decorations",61,49,49,both,reverse:true);
        Solid("homesteadB",1,"simple_barrel","Cooper's barrel","Storage",94,78,78,both);
        Solid("homesteadB",2,"simple_stewpot","Iron stew pot","Decorations",96,70,62,both);
        Solid("homesteadB",3,"simple_bedside","Bedside cupboard","Tables",88,72,60,reverse:true);
        Solid("artisanA",0,"artisan_chair","Mosswood dining chair","Seating",94,72,72,reverse:true);
        Solid("artisanA",1,"artisan_sofa","Mosswood settee","Seating",214,195,96,reverse:true);
        Solid("artisanA",2,"artisan_desk","Scribe's writing desk","Tables",145,130,82,reverse:true);
        Solid("artisanA",3,"artisan_sideboard","Oakleaf sideboard","Storage",165,148,70);
        Solid("artisanB",0,"artisan_mirror","Amber dressing mirror","Decorations",114,98,50);
        Solid("artisanB",1,"artisan_planter","Marigold planter","Plants & trees",136,117,60,both);
        Solid("artisanB",2,"artisan_brazier","Bronze brazier","Lighting",109,88,82,both,"firelight");
        Solid("artisanB",3,"artisan_clock","Pendulum clock","Decorations",105,91,64);
        Solid("frostlightFloor",1,"frostlight_sleigh","Bellrunner sleigh","Decorations",158,135,206,both,reverse:true);
        Solid("frostlightFloor",2,"frostlight_sapling","Starry little fir","Plants & trees",102,68,64,both,"firelight");
        Solid("frostlightFloor",3,"frostlight_stool","Snowflake footstool","Seating",99,82,62);
        void Flat(int i,string id,string title,int width,bool wall=false,string glow="none"){
            var tile=wall?Cut(Sheet("frostlightWall"),i%3,i/3,[0,418,836,1254],[0,440,778,1254]):
                Cut(Sheet("weaverRugs"),i%3,i/3,[0,441,820,1263],[0,410,813,1246]);
            int height=(int)Math.Round(width*(double)tile.PixelHeight/tile.PixelWidth);
            Add(new(){Id=Prefix+(wall?"frostlight_":"rug_")+id,Name=title,Collection=wall?"Frostlight":i<3?"Simple":"Artisan",
                PlacementEligibility=wall?both:"indoor",Category=wall?"Wall decor":"Rugs",Width=width,Depth=height,Rotation=wall?"upright":"rotate",Glow=glow,
                LayerType="floor_decoration",FootprintWidthCm=width,FootprintDepthCm=wall?10:height,
                LiftCm=wall?115:0,Art=[Store(Png(tile)),"","",""]});
        }
        Flat(0,"straw","Braided straw mat",135);
        Flat(1,"gingham","Gingham rag rug",170);
        Flat(2,"rust","Russet oval mat",157);
        Flat(3,"moon","Moonweaver carpet",235);
        Flat(4,"acorn","Acorn hearth rug",163);
        Flat(5,"diamond","Wine diamond rug",224);
        Flat(6,"runner","Crimson hall runner",295);
        Flat(7,"sun","Violet sunburst rug",196);
        Flat(8,"leaves","Four leaves rug",182);
        Flat(0,"bell_wreath","Hollybell wreath",102,true);
        Flat(1,"ice_wreath","Silverpine wreath",102,true);
        Flat(2,"antlers","Winter stag plaque",109,true);
        Flat(3,"lights","Festival lights",205,true,"firelight");
        Flat(4,"garland","Evergreen garland",183,true);
        Flat(5,"icicles","Crystal lights",195,true,"frost");
        Flat(6,"stockings","Hearth stockings",101,true);
        Flat(7,"star","Hanging star lantern",83,true,"firelight");
        Flat(8,"tapestry","Snowflake tapestry",103,true);
        var props=new (string Id,string Name,int Width)[]{
            ("books","Scholar's book stack",44),("tome","Open spellbook",55),("candle","Brass chamberstick",30),
            ("plates","Bluebell plates",36),("apples","Bowl of apples",42),("tankard","Oak tankard",27),
            ("potion","Emerald draught",24),("scroll","Sealed scrolls",42),("vase","Daisy vase",33)};
        for(int i=0;i<props.Length;i++){
            var (key,title,width)=props[i];
            var art=Cell(Sheet("tabletop"),i);
            int height=(int)Math.Round(width*(double)art.PixelHeight/art.PixelWidth);
            Add(new(){Id=Prefix+"tabletop_"+key,Name=title,Collection="Tabletop",Category="Tabletop",Width=width,Depth=height,
                Rotation="upright",LiftCm=height/3,Glow=i==2?"firelight":"none",PlacementEligibility=both,
                LayerType="floor_decoration",FootprintWidthCm=width/2,FootprintDepthCm=10,
                Positioning=new("Free",false,Layer:"Surface",Collision:false,Overlap:true,Attach:true),
                Art=[Store(Png(art)),"","",""]});
        }
    }
}
