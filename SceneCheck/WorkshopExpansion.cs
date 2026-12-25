using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRLMMO.GameEditor;
using static System.Math;

internal partial class SceneCheck
{
    static partial class WorkshopArt
    {
        internal static readonly (string category,string name,int w,int h)[] Extra=[
            ("Toy storage","Toy shelves",3,3),("Wrapping","Wrapping bench",3,3),
            ("Wrapping","Ribbon dispenser",2,2),("Toy storage","Unfinished toy crates",2,2),
            ("Mechanical","Copper boiler",3,3),("Mechanical","Control console",2,2),
            ("Abandoned","Damaged press",3,3),("Abandoned","Overturned toy shelves",3,3),
            ("Discoveries","Broken horse and tools",2,2),("Frozen Heart","Heart engine",4,4),
            ("Frozen Heart","Chained gate",3,3),("Frozen Heart","Corrupted gears",3,3),
            ("Mountain","Factory entrance",3,3),("Mountain","Snowy crag",3,3),
            ("Mountain","Danger sign",1,1),("Architecture","Workshop window",2,2),
            ("Discoveries","Journal and sealed letter",1,1),("Mechanical","Brass hopper",2,2)];
        internal static int ExtraCell(int i,int x=0,int y=0)=>(i switch{
            16=>777,17=>778,_=>576+64*(i/4)+4*(i%4)})+y*16+x;
        static readonly string[] floors=["Fresh snow","Foundry flagstones","Midnight iron","Mountain path"];
        static readonly string[] walls=["Snowbank","Abandoned foundry","Heart fortress"];
        static readonly string[] branches=["North to east","East to south","South to west","West to north",
            "Junction east","Junction south","Junction west","Junction north","Cross junction"];
        internal static Dictionary<int,DungeonAnimation> Sequences(){
            var seq=new Dictionary<int,DungeonAnimation>();
            for(int i=0;i<6;i++)seq[96+i*8]=new(Tick,Tread(i));
            for(int i=0;i<4;i++)seq[Housings+i*8]=MachineParts(i).Last().Animation!;
            for(int i=0;i<9;i++)seq[896+8*i]=new(100,Enumerable.Range(896+8*i,8).ToArray());
            for(int i=0;i<2;i++)seq[968+i]=new(Tick,Tread(i==0?1:4).Reverse().ToArray());
            for(int i=0;i<2;i++)seq[976+i*8]=new(100,Enumerable.Range(976+i*8,8).ToArray());
            for(int i=0;i<2;i++)seq[992+i*8]=new(100,Enumerable.Range(992+i*8,8).ToArray());
            for(int i=0;i<4;i++){
                int core=ExtraCell(9,1+i%2,1+i/2);
                seq[core]=new(135,[core,1008+i,1012+i,1016+i,1020+i,1016+i,1012+i,1008+i,core,core]);
            }
            return seq;
        }
        static void Flagstone(DrawingContext d,int kind,int variant){
            var random=new Random(variant*101+kind);
            if(kind==0){
                Box(d,C("D7EEFF"),0,0,64,64);
                for(int i=0;i<5;i++){
                    int x=random.Next(8,55),y=random.Next(7,56);
                    d.DrawEllipse(C(i%2==0?"EEF8FF":"BEDDF4"),null,new(x,y),random.Next(2,7),1.7);
                }
                return;
            }
            bool heart=kind==2;
            Box(d,C(heart?"17162D":"322939"),0,0,64,64);
            string[] tones=kind switch{
                1=>["78676A","816E6B","746572","796B72"],
                2=>["3E3D62","3C3961","3C4266","414368"],
                _=>["899DB5","92A4BB","9AADBD","93A5B8"]};
            for(int i=0;i<(heart?1:2);i++){
                int y=i*32,h=heart?63:31;
                Box(d,Fade(tones[(variant+i)%4],heart?"292943":kind==1?"574751":"6B809C"),1,y+1,62,h-1,4);
                Stroke(d,"49FFFFFF",1.4,new(4,y+4),new(60,y+4));
                Stroke(d,"45201334",1.4,new(4,y+h-3),new(60,y+h-3));
                if(variant%3==0)Stroke(d,"4B291731",1.3,new(13,y+2),new(21,y+12),new(17,y+16),new(23,y+22));
            }
            if(heart){
                foreach(int x in new[]{7,57})foreach(int y in new[]{8,56})Disc(d,Fade("9991B4","51446C"),x,y,2,"252037");
                if(variant==1){
                    Point[] spark=[new(28,2),new(35,18),new(23,28),new(38,33),new(30,48),new(36,62)];
                    Stroke(d,"543E008A",8,spark);Stroke(d,"AC7034FC",3,spark);Stroke(d,"F7A8FF",1,spark);
                }
            }
        }
        static void Drive(DrawingContext d,int phase,bool repaired){
            double y=18+9*(1-Cos(phase*PI/4));
            Box(d,Fade("6E4552","261824"),1,1,62,62,8,"281325",2);
            Box(d,Fade("D6943A","91330E"),6,5,52,54,5,"321322",2);
            Box(d,C("28192C"),11,10,42,44,4);
            Box(d,Fade("FEE293","BA5A0A",true),25,9,14,y-5,2,"6A2F0F");
            Box(d,Fade(repaired?"63FDD4":"FF9837",repaired?"007255":"AD231B"),14,y,36,11,3,"31172A",2);
            Box(d,Fade("FFFDCB","E6821A"),12,y+9,40,5,2,"37192A");
            foreach(int x in new[]{9,55})foreach(int v in new[]{9,55})Stud(d,x,v,3);
        }
        static void Junction(DrawingContext d,int shape,int phase){
            int mask=shape<4?new[]{3,6,12,9}[shape]:shape==8?15:new[]{7,14,13,11}[shape-4];
            Box(d,Fade("B6C1D6","51577A"),2,2,60,60,12,"281A2B",2);
            Box(d,C("2B324F"),7,7,50,50,9,"13172C",2);
            for(int i=0;i<4;i++){
                if((mask&(1<<i))!=0){
                    Box(d,C("2B324F"),7,0,50,24);
                    Box(d,C("828EAC"),2,0,5,14);
                    Box(d,C("828EAC"),57,0,5,14);
                    int input=shape<4?shape:shape==8?0:(shape+3)%4;
                    bool entering=i==input;
                    Stroke(d,"FFD54F",3,new(26,entering?6:11),new(32,entering?11:6),new(38,entering?6:11));
                }
                d.PushTransform(new RotateTransform(90,32,32));
            }
            for(int i=0;i<4;i++)d.Pop();
            d.PushTransform(new RotateTransform(phase*45.0/8,32,32));
            for(int i=0;i<8;i++){
                Box(d,C("FBAF21"),29,13,6,8,1,"692811");
                d.PushTransform(new RotateTransform(45,32,32));
            }
            for(int i=0;i<9;i++)d.Pop();
            Disc(d,Fade("FFED82","D97512"),32,32,14,"722B13");
            Disc(d,C("165B66"),32,32,9,"592518");Stud(d,32,32,5);
        }
        static void Expand(string path,Dictionary<int,BitmapSource> cells){
            void Tile(int i,Action<DrawingContext> paint)=>cells.Add(i,Render(S,S,paint));
            for(int k=0;k<4;k++)for(int n=0;n<8;n++)Tile(528+8*k+n,d=>Flagstone(d,k,n));
            for(int k=0;k<3;k++)for(int n=0;n<5;n++)Tile(560+k*5+n,d=>{
                Wall(d,16+n);
                Box(d,C(k==0?"BE6F99CC":k==1?"97352B43":"C119163A"),0,0,64,64);
                if(n is 0 or 2 or 4){
                    var edge=k==0?"F0FCFF":k==1?"C88642":"9369DF";
                    Box(d,Fade(edge,k==0?"A2D9FD":k==1?"5F3B36":"463375"),0,2,64,k==0?24:9);
                    if(n!=4)for(int j=0;j<3;j++)Stroke(d,k==0?"E4F3FF":k==1?"9D7979":"9789DE",3,
                        new(11+19*j,10),new(11+19*j,17+(j*13+n)%21));
                    if(n!=0)Stud(d,32,32,6);
                }
            });
            int index=0;
            foreach(var source in new[]{"Production","Corruption","Approach"}){
                var sheet=BitmapFrame.Create(new Uri(Path.Combine(path,source+".png")),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Check(sheet.PixelWidth==1536&&sheet.PixelHeight==1024,"Expected six 512px sprite slots");
                for(int j=0;j<6;j++,index++){
                    var sprite=Isolate(sheet,j);
                    var (_,_,w,h)=Extra[index];
                    double scale=Min((w*S-4.0)/sprite.PixelWidth,(h*S-5.0)/sprite.PixelHeight);
                    var fitted=new TransformedBitmap(sprite,new ScaleTransform(scale,scale));
                    var stamp=Render(w*S,h*S,d=>{
                        d.DrawEllipse(C("66341D35"),null,new(w*32,h*61),fitted.PixelWidth*.48,h*3);
                        d.DrawImage(fitted,new Rect((w*S-fitted.PixelWidth)/2,h*S-fitted.PixelHeight-3,fitted.PixelWidth,fitted.PixelHeight));
                    });
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                        cells.Add(ExtraCell(index,x,y),new CroppedBitmap(stamp,new(x*S,y*S,S,S)));
                }
            }
            for(int t=0;t<4;t++){
                var pulse=Render(128,128,d=>{
                    for(int i=0;i<4;i++)d.DrawImage(cells[ExtraCell(9,1+i%2,1+i/2)],new Rect(64*(i%2),64*(i/2),64,64));
                    var light=new RadialGradientBrush(C("FFF4FF").Color,C("00D401FF").Color){Opacity=(t+1)*.17};
                    d.DrawEllipse(light,null,new(64,64),64,64);
                });
                for(int i=0;i<4;i++)cells.Add(1008+t*4+i,new CroppedBitmap(pulse,new(i%2*64,i/2*64,64,64)));
            }
            for(int i=0;i<47;i++)cells.Add(832+i,Ice(TerrainBrush.Masks[i],true));
            foreach(var (trim,angle,violet) in new[]{(892,0,false),(893,90,false),(894,0,true),(895,90,true)})
                Tile(trim,d=>{
                    d.PushTransform(new RotateTransform(angle,32,32));
                    Box(d,C(violet?"A120103F":"91712F20"),25,0,14,64);
                    foreach(int x in new[]{26,38})Box(d,C(violet?"AD81FE":"FFD06A"),x,0,1,64);
                    Point[] diamond=[new(32,20),new(40,32),new(32,44),new(24,32),new(32,20)];
                    Stroke(d,violet?"431767":"792B19",5,diamond);
                    Stroke(d,violet?"D090FA":"FFDC7B",2,diamond);
                    Disc(d,Fade("FFEB96",violet?"C335E5":"D4671F"),32,32,3,"602448");
                    d.Pop();
                });
            for(int style=0;style<4;style++)for(int y=0;y<3;y++)Tile(880+style*3+y,d=>{
                var top=new[]{"CADFF6","E59C4C","948084","6F6C99"}[style];
                var bottom=new[]{"547B9B","994324","473947","32234D"}[style];
                if(y==0){
                    Box(d,Fade(top,bottom),0,37,64,27);
                    Box(d,Fade(style==0?"FFFFFF":"FFDD76",top),0,34,64,9,2,"3C2337");
                    Stud(d,32,50);
                }else{
                    Box(d,Fade(bottom,"241B31"),0,0,64,64);
                    for(int x=0;x<64;x+=16){
                        Box(d,Fade(top,bottom,true),x,0,14,64);
                        Stroke(d,"60FFFFFF",1,new(x+2,0),new(x+2,64));
                    }
                    int v=y==1?19:40;
                    Box(d,Fade(top,bottom),0,v,64,15,0,"321929",2);
                    Stud(d,8,v+7);Stud(d,56,v+7);
                    if(y==2)Box(d,Fade("674859","241A2B"),0,55,64,9);
                }
            });
            for(int i=0;i<9;i++)for(int t=0;t<8;t++)Tile(896+8*i+t,d=>Junction(d,i,t));
            for(int i=0;i<2;i++){
                int row=i==0?1:4;
                cells.Add(968+i,cells[Tread(row)[^1]]);
                Tile(970+i,d=>{Belt(d,row,0);Box(d,C("AC88CEFB"),0,0,64,64);Stroke(d,"E8FFFF",3,new(5,5),new(40,23),new(23,32),new(37,54));});
                Tile(972+i,d=>{Belt(d,row,0);Stroke(d,"391D25",6,new(0,28),new(26,32),new(16,49),new(62,29));});
                Tile(974+i,d=>Belt(d,row,0));
                for(int t=0;t<8;t++){
                    Tile(976+i*8+t,d=>Drive(d,t,i==1));
                    Tile(992+i*8+t,d=>{Belt(d,row,2*t);Stud(d,i==0?8:4,i==0?54:10,3);});
                }
            }
        }
        static void AddWorkshopFamilies(List<DungeonTileFamily> list){
            for(int i=0;i<4;i++){
                var set=Enumerable.Range(528+i*8,8).ToArray();
                list.Add(new("Terrain",floors[i],set,Terrain:new(Fills:set,Chance:85)));
            }
            for(int i=0;i<3;i++){
                int a=560+5*i;
                int[][] posts=Enumerable.Range(0,4).Select(_=>new[]{a+2,a+3}).ToArray();
                list.Add(new("Walls",walls[i],Enumerable.Range(a,5).ToArray(),[[a+2,a,a+2],[a+4,a+1,a+4],[a+3,a+1,a+3]],
                    SmartWall:true,FrontWall:new([a,a+1],a+4,posts,posts)));
            }
            var border=list.Single(f=>f.Name=="Rime ice").Pattern!.Select(r=>r.Select(index=>index+800).ToArray()).ToArray();
            list.Add(new("Terrain","Corrupted ice",Enumerable.Range(832,47).ToArray(),border,SmartPerimeter:true,
                PreferredLayer:DungeonLayer.FloorOverlay,Terrain:new(Fills:[832],MaskStart:832,Border:border)));
            for(int i=0;i<4;i++){
                var set=Enumerable.Range(880+3*i,3).ToArray();
                list.Add(new("Architecture",new[]{"Snow","Timber","Steel","Heart"}[i]+" gate wing",set,
                    set.Select(v=>new[]{v}).ToArray(),Placeable:true,BlocksMovement:true));
            }
            list.Add(new("Architecture","Brass and amethyst aisle trim",[892,893,894,895],PreferredLayer:DungeonLayer.FloorOverlay));
            for(int i=0;i<Extra.Length;i++){
                var (category,name,w,h)=Extra[i];
                var pat=Enumerable.Range(0,h).Select(y=>Enumerable.Range(0,w).Select(x=>ExtraCell(i,x,y)).ToArray()).ToArray();
                list.Add(new(category,name,pat.SelectMany(row=>row).ToArray(),pat,Placeable:true,BlocksMovement:i is not (8 or 15 or 16)));
            }
            for(int i=0;i<4;i++){
                var frames=MachineParts(i).Select(p=>p.Index).ToArray();
                list.Add(new("Machinery",MachineName(i),frames,frames.Select(f=>new[]{f}).ToArray(),Placeable:true));
            }
            void Track(string name,int index)=>list.Add(new("Conveyors",name,[index],[[index]],BlocksMovement:true,PreferredLayer:DungeonLayer.FloorOverlay));
            for(int i=0;i<9;i++)Track(branches[i],896+8*i);
            Track("Westbound",968);Track("Northbound",969);
            for(int i=0;i<2;i++){
                string axis=i==0?"horizontal":"vertical";
                Track("Frozen "+axis,970+i);Track("Damaged "+axis,972+i);Track("Stopped "+axis,974+i);Track("Repaired "+axis,992+i*8);
            }
            foreach(var (name,index) in new[]{("Running piston",976),("Stopped piston",980),("Repaired piston",984)})
                list.Add(new("Machinery",name,[index],[[index]],Placeable:true,BlocksMovement:true));
        }
    }
}
