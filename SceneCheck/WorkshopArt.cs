using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
using System.IO.Compression;
using IRLMMO.GameEditor;
using static System.Math;

internal partial class SceneCheck
{
    // Keep the commissioned replacements in the same six slots per source sheet.
    static partial class WorkshopArt
    {
        const int S=64;
        static SolidColorBrush C(string rgb) => new((Color)ColorConverter.ConvertFromString("#"+rgb));
        static LinearGradientBrush Fade(string a,string b,bool horizontal=false) =>
            new(C(a).Color,C(b).Color,new(0,0),horizontal?new(1,0):new(0,1));
        static void Box(DrawingContext d,Brush fill,double x,double y,double w,double h,double r=0,string? ink=null,double line=1.5)
            =>d.DrawRoundedRectangle(fill,ink==null?null:new Pen(C(ink),line),new Rect(x,y,w,h),r,r);
        static void Disc(DrawingContext d, Brush fill,double x,double y,double r,string? ink=null)
            =>d.DrawEllipse(fill,ink==null?null:new Pen(C(ink),1.7),new(x,y),r,r);
        static void Stroke(DrawingContext d,string rgb,double w,params Point[] p){
            var pen=new Pen(C(rgb),w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            var shape=new StreamGeometry();
            using(var g=shape.Open()){g.BeginFigure(p[0],false,false);g.PolyLineTo(p.Skip(1).ToList(),true,true);}
            d.DrawGeometry(null,pen,shape);
        }
        static BitmapSource Render(int w,int h,Action<DrawingContext> draw){
            var v=new DrawingVisual();
            using(var d=v.RenderOpen())draw(d);
            var b=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            b.Render(v);b.Freeze();return b;
        }
        internal static void Png(BitmapSource b,string path){
            var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(b));
            using var f=File.Create(path);e.Save(f);
        }
        static void Stud(DrawingContext d,double x,double y,int r=4){
            Disc(d,Fade("FFE978","BA5B0D"),x,y,r,"562214");Disc(d,C("FFFFC0"),x-1,y-1,r/3.0);
        }
        static void Boards(DrawingContext d,int i){
            var r=new Random(i*67+5);
            for(int j=0;j<2;j++){
                d.PushTransform(new TranslateTransform(0,32*j));
                Box(d,Fade("EFA54F","CE773B"),0,0,64,32);
                // A plank can taper in colour without introducing a seam at its ends.
                var wash=new LinearGradientBrush(C("00DF7130").Color,C("00DF7130").Color,0.0);
                wash.GradientStops.Add(new(C((i+j)%3==0?"24FFCB79":"18A54822").Color,.5));
                Box(d,wash,0,2,64,28);
                Box(d,C("8D4629"),0,0,64,1);
                Box(d,C("FFCC7B"),0,1,64,1);
                Box(d,C("B46234"),0,30,64,1);
                Box(d,C("8D4629"),0,31,64,1);
                // Grain fades at the borders, so every variant can neighbor any other.
                double a=r.Next(13,52),b=r.Next(10,21);
                bool knot=i%5==1&&j==i%2;
                for(int k=0;k<7;k++){
                    double phase=r.NextDouble()*PI;
                    var path=Enumerable.Range(0,29).Select(n=>{
                        double x=4+2*n,y=3.5+k*4,dist=(x-a)/11;
                        double bend=knot?Sign(y-b)*3.0*Exp(-dist*dist-Pow((y-b)/8,2)):0;
                        return new Point(x,y+.95*Sin(x*.092+phase)+bend);
                    }).ToArray();
                    Stroke(d,k%2==0?"2FFFDB8B":"25944127",1.4,path);
                }
                if(knot){
                    d.DrawEllipse(C("70984122"),new Pen(C("54FFCE80"),1),new(a,b),6,2.8);
                    d.DrawEllipse(C("AA742E1B"),null,new(a,b),2.6,1);
                }
                if(i%3==j){
                    var x=r.Next(14,48);Box(d,C("984725"),x,0,1.75,32);Box(d,C("FFC26A"),x+2,2,1,28);
                    Disc(d,C("89532F"),x+5,6,1.35);Disc(d,C("89532F"),x-3,26,1.35);
                }
                d.Pop();
            }
        }
        static void Stone(DrawingContext d,int x,int y,int w){
            Box(d,Fade("BA9280","74505A"),x+1,y+1,w-2,21,4,"41232C");
            Box(d,C("9BFFE6BE"),x+4,y+2,w-9,2,1);
            Stroke(d,"69623A3D",2,new Point(x+w-4,y+7),new Point(x+w-5,y+17),new Point(x+6,y+19));
        }
        static void Beam(DrawingContext d,double x,double y,double w,double h){
            Box(d,Fade("CB7131","7A321B",h>w),x,y,w,h,3,"50201A",2.5);
            if(h>w){
                for(int j=0;j<4;j++)Stroke(d,j==0?"EE9B51":"806C2A17",2,
                    Enumerable.Range(0,21).Select(t=>new Point(x+4+j*(w-9)/3+Sin(t*.5+j),y+3+(h-6)*t/20)).ToArray());
            }else{
                for(int j=0;j<3;j++) Stroke(d,j==0?"FFA758":"806A2719",2,
                    Enumerable.Range(0,21).Select(t=>new Point(x+3+(w-6)*t/20,y+4+j*(h-9)/2+Sin(t*.5+j))).ToArray());
            }
        }
        static void Wall(DrawingContext d,int frame){
            bool post=frame is 18 or 19 or 20;
            Box(d,C("3B1C1E"),0,0,64,64);
            if(frame==20){
                Beam(d,2,-5,60,74);Beam(d,13,-6,38,76);
                Box(d,Fade("FFC061","924012"),4,25,56,12,2,"502215");Stud(d,32,31);
            }else if(post){
                Beam(d,4,-6,56,74);
                if(frame==18){
                    Beam(d,2,2,60,34);Box(d,Fade("FFCE66","BA570D"),9,40,46,8,1,"502312");
                    Stud(d,31,20,7);
                }else{
                    Box(d,Fade("FFCE66","BA570D"),7,12,50,8,1,"502312");
                    Stone(d,0,20,64);Stone(d,0,42,64);
                }
            }else if(frame==16){
                Beam(d,-6,-1,76,31);
                Box(d,Fade("71301B","C06F3B"),0,31,64,33);
                for(int x=0;x<64;x+=16) Box(d,C("8C4229"),x,32,2,32);
                Box(d,Fade("FFD877","B65212"),0,26,64,5);
            }else{
                Box(d,Fade("C06F3B","B55A2D"),0,0,64,18);
                for(int x=0;x<64;x+=16)Box(d,C("8C4229"),x,0,2,18);
                Beam(d,-7,7,78,12);Stone(d,0,19,32);Stone(d,32,19,32);Stone(d,0,41,64);
            }
        }
        // A rounded union of the center cell with its normalized neighbors. The
        // edge sample at 63 exactly shares the adjacent cell's sample at 0.
        static BitmapSource Ice(int mask,bool corrupted=false){
            var pixels=new byte[S*S*4];
            for(int y=0;y<S;y++)for(int x=0;x<S;x++){
                double u=x/63.0,v=y/63.0,a=u*2*PI,b=v*2*PI;
                var edge=new[]{v,1-u,1-v,u};
                double dist=1;
                for(int k=0;k<4;k++){
                    int next=(k+1)%4;bool p=(mask&(1<<k))==0,q=(mask&(1<<next))==0;
                    double l=edge[k],r=edge[next];
                    if(p)dist=Min(dist,l);
                    if(p&&q&&l<.47&&r<.47)dist=Min(dist,.47-Sqrt(Pow(.47-l,2)+Pow(.47-r,2)));
                    if(!p&&!q&&(mask&(16<<k))==0)dist=Min(dist,Sqrt(l*l+r*r));
                }
                double rim=dist*64+1.6*Sin(a+2*b)+.92*Cos(2*b-a)+.58*Sin(a*3-3*b);
                var glint=Pow(Max(0,Sin(a+b+1.4)),22)*11+Pow(Max(0,Sin(a+b+1.93)),65)*13;
                double variation=3*Cos(a+b)+2*Sin(2*b-a);
                (int red,int green,int blue,int alpha)=rim switch {
                    <3 => (0,0,0,0), <4.4 => (79,93,177,215), <8.4 => (246,252,255,255),
                    <11 => (181,231,255,255), <13 => (100,184,245,255),
                    _ => (81,185,239,246)
                };
                if(corrupted)(red,green,blue,alpha)=rim switch {
                    <3 => (0,0,0,0), <4.4 => (38,18,86,215), <8.4 => (209,180,255,255),
                    <11 => (154,99,234,255), <13 => (104,59,190,255),_ => (65,46,137,246)};
                int off=(y*S+x)*4;
                for(int j=0;j<3;j++)pixels[off+j]=(byte)Clamp(Round((j==0?blue:j==1?green:red)+(rim>=12?variation+glint:0)),0,255);
                pixels[off+3]=(byte)alpha;
            }
            return BitmapSource.Create(S,S,96,96,PixelFormats.Bgra32,null,pixels,S*4);
        }

        static void Belt(DrawingContext d,int row,int phase){
            // Keep the camera facing north. Only the tread and chevrons rotate.
            bool vertical=row>=3;
            int left=row%3==0?2:-16,right=row%3==2?62:80;
            if(vertical){
                // Overhead view. Two equal bevels frame the running surface.
                Box(d,Fade("CFD9E9","586582",true),2,left,60,right-left,9,"261B2A",2);
                Box(d,Fade("667695","A4B5CF",true),4,left+2,56,right-left-4,8);
                Box(d,Fade("202542","424D6A",true),7,left+5,50,right-left-10,6,"171329",2);
                d.PushTransform(new RotateTransform(90,32,32));
            }else{
                // The side plate and roller are visible only along the south face.
                Box(d,Fade("657391","242138"),left,5,right-left,56,10,"321828",2);
                Box(d,Fade("BCC8DF","697590"),left,2,right-left,44,9,"271726",2);
                Box(d,Fade("202542","424D6A"),left+4,6,right-left-8,36,7,"171329",1.6);
                Disc(d,Fade("FFE584","CC650E"),32,53,8,"381C21");
                Disc(d,Fade("813915","FFB132"),32,53,4,"672914");
            }
            int center=vertical?32:24,half=vertical?24:17;
            d.PushClip(new RectangleGeometry(new Rect(left+6,center-half,right-left-12,2*half),5,5));
            for(int j=-1;j<=1;j++){
                int x=phase*Step+j*S;
                Stroke(d,"1C2038",1.5,new(x,center-half),new(x,center+half));
                Stroke(d,"40536D",1,new(x+1.5,center-half),new(x+1.5,center+half));
                Stroke(d,"543724",8,new(x+27,center-8),new(x+36,center+1),new(x+27,center+10));
                Stroke(d,"FFCE45",6,new(x+27,center-9),new(x+36,center),new(x+27,center+9));
            }
            d.Pop();
            if(vertical)d.Pop();
        }
        // Keep the full-size floor props. Belt versions have a narrower footprint
        // and a contact shadow anchored to the deck, above the front trim.
        internal const int Train=86, Parcel=87, VerticalTrain=89;
        // The editor samples every tile on one clock. Keep the original eight
        // tread indices and interleave half steps for the moving lines.
        internal const int Step=4, Tick=50, Steps=S/Step;
        const int HalfSteps=352, Housings=HalfSteps+6*8, Freight=Housings+4*8+2;
        internal static int[] Tread(int row)=>Enumerable.Range(0,Steps)
            .Select(t=>(t%2==0?96:HalfSteps)+row*8+t/2).ToArray();
        internal static int Period(int cargo)=>cargo==Train?2*Steps:3*Steps;
        static int Bank(int cargo)=>Freight+Steps*(cargo switch{
            Train=>0, Parcel=>2, VerticalTrain=>5, _=>throw new ArgumentException("Unknown cargo")});
        internal static DungeonAnimation Moving(int cargo,int cell,int offset,int[] lookup){
            int count=Period(cargo);
            int start=Bank(cargo);
            return new(Tick,Enumerable.Range(0,count)
                .Select(t=>lookup[start+(t+offset-cell*Steps%count+count)%count]).ToArray());
        }
        static void MovingSlice(DrawingContext d,BitmapSource stamp,int cargo,int t){
            bool vertical=cargo==VerticalTrain;
            int spacing=Period(cargo)*Step;
            // One continuous strip, including the portions inside the two machines.
            d.PushClip(new RectangleGeometry(new Rect(0,0,S,S)));
            for(int pos=t*Step-spacing;pos<S+stamp.PixelWidth/2;pos+=spacing){
                int x=vertical?0:pos-stamp.PixelWidth/2,y=vertical?pos-S/2:0;
                d.DrawImage(stamp,new Rect(x,y,stamp.PixelWidth,stamp.PixelHeight));
            }
            d.Pop();
        }
        internal static string MachineName(int side)=>new[]{"Eastbound feeder","Eastbound packer","Southbound feeder","Southbound packer"}[side];
        internal static DungeonSpriteTile[] MachineParts(int side){
            int first=Housings+side*8;
            var drive=new DungeonSpriteTile(new(0,side<2?1:0),first,new(Tick*2,Enumerable.Range(first,8).ToArray()));
            return side<2?[new(new(0,0),Housings+32+side),drive]:[drive];
        }
        // Front casings sit above the cargo in the normal animated prop layer.
        // Only the narrow throat casts shade. The belt and load pass behind it.
        static void Housing(DrawingContext d,int side,int phase){
            bool end=side%2!=0,vertical=side>=2;
            const string ink="381620";
            var enamel=Fade(end?"3FC5A4":"FF6440",end?"065154":"8A1022");
            var brass=Fade("FFF293","CB5C06");
            string shine=end?"93FFDA":"FFB665";
            void Wheel(int x,int y){
                Disc(d,Fade("301521","793319"),x,y,15,ink);
                d.PushTransform(new RotateTransform((end?-1:1)*phase*45.0/8,x,y));
                for(int k=0;k<8;k++){
                    Box(d,C("FFC22B"),x-2.7,y-13,5.4,6,1,"803405",1);
                    d.PushTransform(new RotateTransform(45,x,y));
                }
                for(int k=0;k<8;k++)d.Pop();
                d.Pop();
                Disc(d,brass,x,y,10,"F89B12");
                Disc(d,Fade("813713","EC8723"),x,y,5,"803405");
                Stud(d,x,y,3);
            }
            void Band(int x,int y,int w){
                Box(d,Fade("FCAB29","E97012"),x,y,w,9,2,ink,2);
                d.PushClip(new RectangleGeometry(new Rect(x+1,y+1,w-2,7)));
                for(int i=x;i<x+w+8;i+=13)Stroke(d,"A91C20",6,new(i,y),new(i-7,y+9));
                d.Pop();
                Stroke(d,"FFDD7A",1,new(x+2,y+1),new(x+w-2,y+1));
            }
            if(vertical){
                // The south exit has a lintel. At the north-facing intake
                // the rear edge of the roof hides the incoming train.
                int y=end?19:1;
                Box(d,Fade(end?"00110A20":"DE110A20",end?"DE110A20":"00110A20"),5,end?4:41,54,19);
                Box(d,Fade("774246","391D2B"),1,y,62,44,7,ink,2);
                Box(d,enamel,3,y+2,58,40,6,ink,2);
                Stroke(d,shine,2,new(9,y+5),new(54,y+5));
                Band(4,end?y:y+34,56);
                int mid=end?y+26:y+17;
                Wheel(32,mid);
                foreach(int x in new[]{10,54}){
                    Box(d,brass,x-4,mid-10,8,20,3,ink);
                    Stud(d,x,mid,3);
                }
                return;
            }
            d.PushTransform(new TranslateTransform(0,S));
            if(end){d.PushTransform(new TranslateTransform(S,0));d.PushTransform(new ScaleTransform(-1,1));}
            // Project the roof and sill beyond the face, leaving the cargo
            // channel between them. Match the tread height and front plate.
            Box(d,Fade("EB0D0819","000D0819",true),34,-1,26,46);
            Box(d,Fade("924138","43202B"),0,-17,41,77,5,ink,2);
            Box(d,enamel,1,-16,35,70,6,ink,2);
            Box(d,brass,34,-10,6,57,2,ink);
            Box(d,Fade("99634A","482534"),1,44,57,17,4,ink,2);
            Band(3,44,54);
            Stud(d,9,57,2);Stud(d,49,57,2);
            Box(d,Fade("DB7113","852811"),3,-26,52,21,6,ink,2);
            Box(d,enamel,0,-21,58,20,6,ink,2);
            Stroke(d,shine,2,new(6,-18),new(52,-18));
            Box(d,brass,1,-7,58,6,2,ink);
            Stud(d,7,-12,3);Stud(d,50,-12,3);
            Box(d,Fade("9E3909","FFBD2C",true),12,-38,11,16,3,ink);
            Box(d,brass,9,-40,17,7,2,ink);
            Disc(d,brass,33,-24,12,ink);
            Disc(d,Fade("FFFBD7","FFC671"),33,-24,8,"7F3F21");
            Stroke(d,"9F1920",2,new(33,-23),new(37,-28));
            Stud(d,33,-23,2);
            Wheel(18,21);
            if(end){d.Pop();d.Pop();}
            d.Pop();
        }
        static BitmapSource CargoStamp(BitmapSource art,int tiles,bool vertical){
            var scale=Min((vertical?40.0:38.0)/art.PixelHeight,(vertical?44.0:tiles*S-12.0)/art.PixelWidth);
            var sprite=new TransformedBitmap(art,new ScaleTransform(scale,scale));
            int center=tiles*S/2,baseY=vertical?51:39;
            return Render(tiles*S,S,g=>{
                g.DrawEllipse(C("9D0C0D23"),null,new(center,baseY-1),sprite.PixelWidth*.49,2.9);
                g.DrawImage(sprite,new Rect(center-sprite.PixelWidth/2,baseY-sprite.PixelHeight,sprite.PixelWidth,sprite.PixelHeight));
            });
        }
        static BitmapSource DetailFrame(BitmapSource hall,BitmapSource works)=>
            Render(744,464,d=>{
                Box(d,C("101820"),0,0,744,464);
                void Detail(BitmapSource source,int x,int y,int width,int height,int left,int top){
                    var region=new CroppedBitmap(source,new Int32Rect(18+x,18+y,width,height));
                    d.DrawImage(region,new Rect(left,top,width,height));
                }
                Detail(hall,64,432,544,224,0,0);
                Detail(hall,64,1328,544,224,0,240);
                Detail(works,1280,392,192,464,552,0);
            });
        internal static void BeltProof(string previews,List<DungeonCanvas> views){
            // Capture the actual playtest canvases on their shared elapsed clock.
            var targets=views.Select(v=>new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32)).ToArray();
            BitmapPalette? palette=null;
            var indices=new Dictionary<int,byte>();
            byte Nearest(int rgb){
                if(indices.TryGetValue(rgb,out byte chosen))return chosen;
                int best=int.MaxValue;
                for(int i=0;i<palette!.Colors.Count;i++){
                    var c=palette.Colors[i];
                    int r=((rgb>>16)&255)-c.R,g=((rgb>>8)&255)-c.G,b=(rgb&255)-c.B;
                    int distance=3*r*r+4*g*g+2*b*b;
                    if(distance<best){best=distance;chosen=(byte)i;}
                }
                indices.Add(rgb,chosen);
                return chosen;
            }
            byte[]? previous=null;
            using var output=File.Create(Path.Combine(previews,"06-Conveyor-Motion.gif"));
            for(int t=0;t<6*Steps;t++){
                for(int i=0;i<views.Count;i++){
                    var view=views[i];
                    view.AnimationMilliseconds=t*Tick;
                    view.InvalidateVisual();view.UpdateLayout();
                    targets[i].Clear();targets[i].Render(view);
                }
                var proof=DetailFrame(targets[0],targets[1]);
                if(t==0)Png(proof,Path.Combine(previews,"05-Conveyor-Detail.png"));
                palette??=new BitmapPalette(proof,255);
                // Use a stable color for each input pixel. Error diffusion would
                // make stationary wood grain shimmer as the cargo passes.
                var bytes=new byte[proof.PixelWidth*proof.PixelHeight];
                var rgb=new int[bytes.Length];
                proof.CopyPixels(rgb,proof.PixelWidth*4,0);
                for(int j=0;j<rgb.Length;j++)bytes[j]=Nearest(rgb[j]);
                var delta=(byte[])bytes.Clone();
                if(previous!=null)for(int j=0;j<bytes.Length;j++)if(bytes[j]==previous[j])delta[j]=255;
                previous=bytes;
                var colors=palette.Colors.ToList();
                while(colors.Count<256)colors.Add(Colors.Black);
                var copy=BitmapSource.Create(proof.PixelWidth,proof.PixelHeight,96,96,PixelFormats.Indexed8,new BitmapPalette(colors),delta,proof.PixelWidth);
                // WPF encodes the pixels but drops frame timing. Supply the GIF89a
                // control blocks and leave unchanged pixels transparent on replay.
                var gif=new GifBitmapEncoder();
                gif.Frames.Add(BitmapFrame.Create(copy));
                using var memory=new MemoryStream();
                gif.Save(memory);
                var data=memory.ToArray();
                Check((data[10]&128)==0 && data[13]==0x2c && data[22]==0x87 && data[^1]==0x3b,"Unexpected GIF frame layout");
                if(t==0){
                    output.Write(data,0,13);
                    output.Write([0x21,0xff,11]);output.Write("NETSCAPE2.0"u8);output.Write([3,1,0,0,0]);
                }
                output.Write([0x21,0xf9,4,5,Tick/10,0,255,0]);
                output.Write(data,13,data.Length-14);
            }
            output.WriteByte(0x3b);
        }
        static void Pipe(DrawingContext d,int part){
            // Joined overlay for a wall-mounted steam line, with elbow ends.
            if(part==2)d.PushTransform(new ScaleTransform(-1,1,32,32));
            var p=new List<Point>{new(70,46)};
            if(part==1)p.Add(new(-6,46));
            else{
                for(int k=0;k<=12;k++){
                    double a=k*PI/24;p.Add(new(37-18*Sin(a),64-18*Cos(a)));
                }
            }
            foreach(var (offset,w,ink) in new[]{(0,20,"572018"),(0,16,"AD4E0E"),(-2,12,"E99112"),(-3,7,"FFCD32"),(-4,2,"FFF89E")})
                Stroke(d,ink,w,p.Select(t=>new Point(t.X+offset*Max(0,(37-t.X)/18)*(part==1?0:1),t.Y+offset)).ToArray());
            var brass=Fade("FFED89","BE5208");
            Box(d,brass,part==1?26:43,34,12,24,3,"73290D");
            if(part!=1)Box(d,brass,5,56,28,10,3,"73290D");
            if(part==2)d.Pop();
        }
        static void Inlay(DrawingContext d){
            var pts=new List<Point>();
            for(int k=0;k<12;k++)foreach(var (angle,r) in new[]{(-15,68),(-9,68),(-6,87),(6,87),(9,68),(15,68)}){
                double a=(30*k+angle)*PI/180;
                pts.Add(new(96+r*Cos(a),96+r*Sin(a)));
            }
            var star=Enumerable.Range(0,11).Select(k=>{
                double a=k*PI/5,r=k%2==0?42:19;return new Point(96+r*Sin(a),96-r*Cos(a));}).ToArray();
            foreach(var (color,w) in new[]{("963D1F",8),("FFC648",5),("FFE694",2)}){
                Stroke(d,color,w,pts.ToArray());Stroke(d,color,w,star);
                d.DrawEllipse(null,new Pen(C(color),w),new(96,96),54,54);
            }
            for(int k=0;k<12;k++)Stud(d,96+72*Sin(k*PI/6),96+72*Cos(k*PI/6));
        }
        internal static readonly (string name,int w,int h)[] Props=[
            ("Stamping press",3,3),("Furnace",3,3),("Workshop gate",3,3),("Toy bench",3,2),
            ("Wrapped presents",2,1),("Frozen press",3,3),("Toy engine",1,1),("Brass lantern",1,1),
            ("Workshop seal",3,3),("Power lever",1,1),("Evergreen swag",2,1),("Rimeglass",2,2)];
        internal static int Part(int i,int x=0,int y=0)=>160+64*(i/4)+4*(i%4)+x+16*y;
        static BitmapSource Isolate(BitmapSource image,int slot){
            var cell=new CroppedBitmap(image,new Int32Rect(slot%3*512,slot/3*512,512,512));
            var bytes=new byte[512*512*4];new FormatConvertedBitmap(cell,PixelFormats.Bgra32,null,0).CopyPixels(bytes,2048,0);
            int l=512,t=512,r=-1,b=-1;
            for(int y=0;y<512;y++)for(int x=0;x<512;x++)if(bytes[(y*512+x)*4+3]>90){
                l=Min(l,x);r=Max(r,x);t=Min(t,y);b=Max(b,y);
            }
            Check(r>l&&b>t,"Empty sprite");
            return new CroppedBitmap(cell,new Int32Rect(l,t,r-l+1,b-t+1));
        }
        internal static int[] Build(string path,string dest){
            var sprites=new[]{"Machines","Details"}.SelectMany(name=>{
                var pic=BitmapFrame.Create(new Uri(Path.Combine(path,name+".png")),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                return Enumerable.Range(0,6).Select(i=>Isolate(pic,i));
            }).ToArray();
            var cells=new Dictionary<int,BitmapSource>();
            void Tile(int k,Action<DrawingContext> f)=>cells.Add(k,Render(S,S,f));
            for(int i=0;i<16;i++)Tile(i,d=>Boards(d,i));
            for(int i=16;i<=20;i++)Tile(i,d=>Wall(d,i));
            for(int i=0;i<3;i++)Tile(21+i,d=>Pipe(d,i));
            Tile(24,d=>{Beam(d,-5,-1,74,68);Beam(d,-5,8,74,43);});
            Tile(25,d=>{Box(d,Fade("56251D","8E4124"),0,0,64,64);Stone(d,0,42,64);});
            for(int i=0;i<47;i++)cells.Add(32+i,Ice(TerrainBrush.Masks[i]));
            for(int row=0;row<6;row++){
                var tread=Tread(row);
                for(int t=0;t<Steps;t++)Tile(tread[t],d=>Belt(d,row,t));
            }
            var stamps=new Dictionary<int,BitmapSource>{
                [Train]=CargoStamp(sprites[6],1,false),[Parcel]=CargoStamp(sprites[4],2,false),
                [VerticalTrain]=CargoStamp(sprites[6],1,true)};
            // Many phases contain empty space or the same sprite slice.
            // Share those frames in the atlas, keeping the timelines independent.
            for(int side=0;side<4;side++)
                for(int t=0;t<8;t++){
                    var b=Render(S,side<2?2*S:S,d=>Housing(d,side,t));
                    if(side<2&&t==0)cells.Add(Housings+32+side,new CroppedBitmap(b,new(0,0,S,S)));
                    cells.Add(Housings+side*8+t,new CroppedBitmap(b,new(0,b.PixelHeight-S,S,S)));
                }
            var lookup=new int[Bank(VerticalTrain)+Period(VerticalTrain)];
            var unique=new Dictionary<string,int>();
            var pixels=new byte[S*S*4];
            foreach(var (cargo,stamp) in stamps)
                for(int t=0;t<Period(cargo);t++){
                        var slice=Render(S,S,d=>MovingSlice(d,stamp,cargo,t));
                        slice.CopyPixels(pixels,S*4,0);
                        string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels));
                        if(!unique.TryGetValue(key,out int frame)){
                            frame=Freight+unique.Count;
                            unique.Add(key,frame);cells.Add(frame,slice);
                        }
                        lookup[Bank(cargo)+t]=frame;
                    }
            for(int i=0;i<16;i++)Tile(144+i,d=>{
                for(int j=0;j<4;j++)if((i&(1<<j))!=0){
                    d.PushTransform(new RotateTransform(j*90,32,32));
                    Box(d,Fade(j==0?"82361B23":"50361B23","00351A26"),0,0,64,j==0?26:12);d.Pop();
                }
            });
            Check(cells.Keys.Max()<528,"Motion frames overlap the workshop extension");
            Expand(path,cells);
            var atlas=Render(1024,(cells.Keys.Max()/16+1)*S,d=>{
                void At(int i,BitmapSource b)=>d.DrawImage(b,new Rect(i%16*64,i/16*64,b.PixelWidth,b.PixelHeight));
                foreach(var (i,tile) in cells) At(i,tile);
                foreach(var (index,stamp) in stamps)At(index,stamp);
                var gear=Render(192,192,Inlay);
                for(int i=0;i<9;i++)At(i<3?26+i:77+i,new CroppedBitmap(gear,new Int32Rect(i%3*64,i/3*64,64,64)));
                for(int i=0;i<Props.Length;i++){
                    int w=Props[i].w*64,h=Props[i].h*64;
                    var item=sprites[i];
                    var scaled=new TransformedBitmap(item,new ScaleTransform((w-4.0)/item.PixelWidth,(h-5.0)/item.PixelHeight));
                    var stamp=Render(w,h,g=>{
                        if(i is not (7 or 8 or 10))g.DrawEllipse(C("673C1823"),null,new(w*.51,h*.916),w*.48,h*.082);
                        if(i==2) {
                            for(int x=0;x<3;x++)g.DrawImage(cells[25],new Rect(x*64,0,64,64));
                        }
                        if(i==8)g.PushOpacity(.89);
                        g.DrawImage(scaled,new Rect(2,1,w-4,h-5));
                        if(i==8)g.Pop();
                    });
                    At(Part(i),stamp);
                    if(i==9)At(79,new TransformedBitmap(stamp,new ScaleTransform(-1,1)));
                }
            });
            Png(atlas,dest);
            return lookup;
        }
        internal static DungeonTileFamily[] Families(){
            int[] Seq(int start,int n)=>Enumerable.Range(start,n).ToArray();
            int[][] Pair(int a,int b)=>Enumerable.Range(0,4).Select(_=>new[]{a,b}).ToArray();
            int Index(int mask)=>32+Array.IndexOf(TerrainBrush.Masks,mask);
            int[][] border=[new[]{38,110,76},new[]{55,255,205},new[]{19,155,137}];
            border=border.Select(row=>row.Select(Index).ToArray()).ToArray();
            var list=new List<DungeonTileFamily>{
                new("Terrain","Honey oak",Seq(0,16),Terrain:new(Fills:Seq(0,16),Chance:95)),
                new("Walls","Timber and stone",Seq(16,5),[[18,16,18],[20,17,20],[19,17,19]],SmartWall:true,FrontWall:new([16,17],20,Pair(18,19),Pair(18,19))),
                new("Terrain","Rime ice",Seq(32,47),border,SmartPerimeter:true,PreferredLayer:DungeonLayer.FloorOverlay,
                    Terrain:new(Fills:[32],MaskStart:32,Border:border)),
                new("Shadows","Wall shading",Seq(144,16),PreferredLayer:DungeonLayer.Shadows),
                new("Workshop","Lever on",[79]),
                new("Workshop","Brass steam line",[21,22,23],[[21,22,23]],PreferredLayer:DungeonLayer.Shadows,RepeatAxis:DungeonRepeatAxis.Horizontal),
                new("Workshop","Door header",[24,25]),
                new("Workshop","Inlaid cog",[26,27,28,80,81,82,83,84,85],[[26,27,28],[80,81,82],[83,84,85]],PreferredLayer:DungeonLayer.FloorOverlay)};
            for(int i=0;i<6;i++)list.Add(new("Workshop",new[]{"West end","Eastbound belt","East end","North end","Southbound belt","South end"}[i],Seq(96+i*8,8),BlocksMovement:true,PreferredLayer:DungeonLayer.FloorOverlay));
            list.Add(new("Workshop","Train on eastbound belt",[Train],PreferredLayer:DungeonLayer.Props));
            list.Add(new("Workshop","Train on southbound belt",[VerticalTrain],PreferredLayer:DungeonLayer.Props));
            list.Add(new("Workshop","Presents on eastbound belt",[Parcel,Parcel+1],[[Parcel,Parcel+1]],PreferredLayer:DungeonLayer.Props));
            for(int i=0;i<Props.Length;i++){
                var (name,w,h)=Props[i];
                var pat=Seq(0,h).Select(y=>Seq(Part(i,0,y),w)).ToArray();
                list.Add(new("Workshop",name,pat.SelectMany(row=>row).ToArray(),pat,Placeable:true,BlocksMovement:i is not (6 or 7 or 8 or 10)));
            }
            AddWorkshopFamilies(list);
            return list.ToArray();
        }
    }
}
