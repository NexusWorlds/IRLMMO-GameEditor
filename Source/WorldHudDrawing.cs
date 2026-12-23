using System.Globalization;
using System.Windows;
using System.Windows.Media;
namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    private void DrawHudScene(DrawingContext dc,WorldHudPreview hud){
        var w=Width;var h=Height;var cx=w*.5;var cy=(h-78)*.5;
        if(VisibleParts.FirstOrDefault(v=>v.Part.Binding=="hud.mapFocus")?.Box is Rect guide){
            cx=guide.X+guide.Width/2;
            cy=guide.Bottom-8-19; // The map coordinate is at the center of the ground ring.
        }
        var random=new Random(627);
        if(!hud.Indoor || hud.Scene==5){
            dc.DrawRectangle(Brush("#677D57"),null,new Rect(0,0,w,h));
            for(int i=0;i<220;i++){
                var x=random.NextDouble()*w;var y=random.NextDouble()*h;
                dc.DrawEllipse(Brush(i%2==0?"#156A9A5C":"#13426242"),null,new Point(x,y),45,39);
            }
            void Road(double x1,double y1,double x2,double y2,double width){
                dc.DrawLine(new Pen(Brush("#82704A"),width+4),new(x1,y1),new(x2,y2));
                dc.DrawLine(new Pen(Brush("#BEA172"),width),new(x1,y1),new(x2,y2));
            }
            Road(-10,cy+(cx+10)*160/w,w+10,cy-(w+10-cx)*160/w,23);
            Road(cx-70,-20,cx+70,cy*2+20,18);
            for(int i=0;i<85;i++){
                var x=random.NextDouble()*w;var y=random.NextDouble()*h;
                if(Math.Abs(y-cy+(x-cx)*160/w)<42 || Math.Abs(x-cx-(y-cy)*70/cy)<59)continue;
                var r=random.Next(7,17);
                dc.DrawEllipse(Brush("#5722331D"),null,new(x+3,y+6),r,r*.83);
                dc.DrawEllipse(Brush("#2F5733"),new Pen(Brush("#405936"),1),new(x,y),r,r*.94);
                dc.DrawEllipse(Brush("#50703B"),null,new(x-2,y-4),r*.84,r*.76);
                dc.DrawEllipse(Brush("#758C48"),null,new(x-3,y-r*.6),r*.51,r*.36);
            }
            if(Art.TryGetValue(hud.NearHome?"home":"tavern",out var place))
                dc.DrawImage(place,new Rect(cx+43,cy-127,88,88));
        }else{
            dc.DrawRectangle(Brush("#45372B"),null,new Rect(0,0,w,h));
            for(int y=0;y<h;y+=28)for(int x=y%56==0?-32:0;x<w;x+=64)
                dc.DrawRoundedRectangle(Brush(random.Next(2)==0?"#72553D":"#785C42"),null,new Rect(x,y,62,26),2,2);
            dc.DrawRoundedRectangle(Brush("#633739"),new Pen(Brush("#CD9F66"),4),new Rect(cx-86,cy-88,172,176),4,4);
            dc.DrawRoundedRectangle(null,new Pen(Brush("#AE7148"),2),new Rect(cx-78,cy-80,156,160),4,4);
        }
        dc.DrawRectangle(Brush("#31091012"),null,new Rect(0,0,w,h));
        dc.DrawEllipse(Brush("#701B1C1A"),new Pen(Brush("#FAC869"),2),new(cx,cy+19),23,7);
        if(Art.TryGetValue("hero",out var actor))dc.DrawImage(actor,new Rect(cx-33,cy-38,56,58));
        HudText(dc,hud.SampleName,new Rect(cx-100,cy-63,200,22),13,"#FFF6D9");
    }
    private static void HudText(DrawingContext dc,string value,Rect b,double size,string color,bool left=false){
        var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface("Segoe UI Semibold"),size,Brush(color),1){MaxTextWidth=Math.Max(1,b.Width),MaxLineCount=1,
            Trimming=TextTrimming.CharacterEllipsis,TextAlignment=left?TextAlignment.Left:TextAlignment.Center};
        dc.DrawText(text,new Point(b.X,b.Y+(b.Height-text.Height)/2));
    }
    private void DrawHudControl(DrawingContext dc,WorldHudPreview hud,LayoutPart part,Rect b,string ink){
        var key=part.Binding;
        if(!key.StartsWith("hud.") || b.Width<8 || b.Height<8)return;
        var center=new Point(b.X+b.Width/2,b.Y+b.Height/2);
        var edge=new Pen(Brush("#B38A4B"),1.3);
        void panel(Rect r)=>dc.DrawRoundedRectangle(Brush("#E61E1C18"),edge,r,10,10);
        void label(string t,Rect r,double size=13)=>HudText(dc,t,r,size,"#FFE2A2");
        switch(key){
            case "hud.pet.portrait":
                if(hud.Pet is {} pet && Art.TryGetValue(pet.Art,out var sprite)){
                    var span=Math.Min((b.Width-4)/sprite.Width,(b.Height-4)/sprite.Height);
                    var petRadius=Math.Min(b.Width,b.Height)/2-1;
                    dc.PushClip(new EllipseGeometry(center,petRadius,petRadius));
                    dc.PushOpacity(hud.PetDown?.36:1);
                    dc.DrawImage(sprite,new Rect(center.X-sprite.Width*span/2,center.Y-sprite.Height*span/2,
                        sprite.Width*span,sprite.Height*span));
                    dc.Pop();dc.Pop();
                }
                break;
            case "hud.player.portrait":DrawFace(dc,0,b);break;
            case "hud.player" when part.Children.Count==0:
                // Older saved layouts have a single player panel without individual bindings.
                panel(b);
                DrawFace(dc,0,new Rect(b.X+1,b.Y+1,58,58));
                var rightWidth=Math.Max(1,b.Width-73);
                label(hud.SampleName,new Rect(b.X+63,b.Y+2,rightWidth,16),11);
                label("Warrior · Lv 50  [GRN]",new Rect(b.X+63,b.Y+17,rightWidth,12),9);
                dc.DrawRoundedRectangle(Brush("#532C2B"),null,new Rect(b.X+63,b.Y+31,rightWidth,11),4,4);
                dc.DrawRoundedRectangle(Brush("#498C50"),null,new Rect(b.X+63,b.Y+31,rightWidth*4817/6100,11),4,4);
                label("4,817 / 6,100",new Rect(b.X+63,b.Y+31,rightWidth,11),8);
                dc.DrawRoundedRectangle(Brush("#467AB7"),null,new Rect(b.X+63,b.Y+46,rightWidth,6),3,3);
                break;
            case "hud.party":DrawRoster(dc,hud,b);break;
            case "hud.radar":
                var veil=hud.Scene==12;
                double r=Math.Min(b.Width*.40,Math.Min(69,Math.Max(1,(b.Height-(veil?34:10))/2)));
                var point=veil?new Point(center.X,b.Y+r+4):center;
                dc.DrawEllipse(Brush("#E21E2821"),edge,point,r,r);
                dc.DrawEllipse(null,new Pen(Brush("#77698769"),1),point,r*.6,r*.6);
                Point Polar(double angle,double distance)=>new(point.X+Math.Sin(angle+hud.Heading)*distance,point.Y-Math.Cos(angle+hud.Heading)*distance);
                for(int i=0;i<11;i++)dc.DrawEllipse(Brush(i%3==0?"#D87252":"#E8BE62"),null,Polar(i*2.4,r*(.36+.04*i)),3,3);
                if(!veil && (hud.Professions&1)!=0){
                    var leaf=Polar(-.96,r*.73);
                    dc.DrawEllipse(Brush("#88E68B"),new Pen(Brush("#326449"),1),leaf,3.4,5.5);
                    dc.DrawLine(new Pen(Brush("#326449"),1),leaf,new Point(leaf.X,leaf.Y+6));
                }
                if(!veil && (hud.Professions&2)!=0){
                    var ore=Polar(1.75,r*.71);
                    dc.DrawEllipse(Brush("#C8D3E4"),new Pen(Brush("#526880"),1),ore,5,4);
                    dc.DrawEllipse(Brush("#8195AC"),null,new Point(ore.X+3,ore.Y+2),3,2);
                }
                dc.DrawEllipse(Brush("#D1F2FA"),null,point,4,4);
                var north=Polar(0,r-12);
                label("N",new Rect(north.X-10,north.Y-9,20,18),11);
                if(veil){var caption=new Rect(b.X,b.Bottom-25,b.Width,24);panel(caption);label("Veil guidance",caption,10);}
                break;
            case "hud.radarLock":
                dc.DrawEllipse(Brush("#211D17"),edge,center,16,16);
                var lockInk=Brush("#FFDA92");
                var hoop=new Pen(lockInk,2);
                double dx=hud.NorthLocked?0:7;
                dc.DrawRoundedRectangle(null,hoop,new Rect(center.X-4+dx,center.Y-9,8,11),4,4);
                if(!hud.NorthLocked)dc.DrawRectangle(Brush("#211D17"),null,new Rect(center.X+6,center.Y-5,7,8));
                dc.DrawRoundedRectangle(lockInk,null,new Rect(center.X-7,center.Y-2,14,11),2,2);
                dc.DrawRoundedRectangle(Brush("#241B12"),null,new Rect(center.X-1.5,center.Y,3,6),1.5,1.5);
                break;
            case "hud.zoom":
                // Paint supplies the shared JSON frame. Each half has its own button in Android.
                var size=Math.Min(part.Font,Math.Min(b.Width,b.Height/2));
                var pen=new Pen(Brush(ink),size/10);
                var upper=b.Y+b.Height/4;
                var lower=b.Bottom-b.Height/4;
                dc.DrawLine(pen,new(center.X-size/4,upper),new(center.X+size/4,upper));
                dc.DrawLine(pen,new(center.X,upper-size/4),new(center.X,upper+size/4));
                dc.DrawLine(pen,new(center.X-size/4,lower),new(center.X+size/4,lower));
                break;
            case "hud.mail":
                panel(b);label("✉",b,18);dc.DrawEllipse(Brush("#BD3735"),null,new(b.Right-4,b.Y+8),8,8);
                HudText(dc,"2",new Rect(b.Right-12,b.Y,16,16),10,"#FFFFFF");break;
            case "hud.gold":panel(b);label("3,480  ●",b);break;
            case "hud.chat":case "hud.insideChat":
                DrawChat(dc,hud,b);break;
            case "hud.joystick":
                var radius=Math.Min(b.Width,b.Height)*.45;
                dc.DrawEllipse(Brush("#82201D1A"),edge,center,radius,radius);
                dc.DrawEllipse(Brush("#CC887045"),edge,center,radius*.4,radius*.4);break;
            case "hud.mode":panel(b);label("✥",b,21);break;
            case "hud.enterHome":
                var entry=new Rect(b.Left+5,b.Top+21,Math.Max(1,b.Width-10),Math.Max(1,b.Height-26));
                HudText(dc,"6 m away",new Rect(b.Left+5,b.Top+4,entry.Width,14),11,"#EBE0C2");
                dc.DrawRoundedRectangle(Brush("#915316"),new Pen(Brush("#FFD77A"),1),entry,13,13);
                HudText(dc,"Enter Home",entry,Math.Min(14,entry.Width/6.7),"#FFFFFF");
                break;
            case "hud.recovery":panel(b);label("Call Veilkeeper",b);break;
            case "hud.resource":panel(b);label("Gathering    ·    Brightroot",b);break;
        }
    }
}
