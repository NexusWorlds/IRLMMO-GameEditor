using System.Windows;
using System.Windows.Media;
namespace IRLMMO.GameEditor;

internal sealed partial class WorldHudPreview
{
    internal int Members,ChatMode,QuestCount=2;
    internal bool Folded;
    internal bool FullChat=>(ChatMode==2 || FilterOpen) && Scene is not (11 or 12);
    internal readonly Dictionary<(double,double,bool),Rect> Windows=[];
    private static readonly (string Name,string[] Details)[] Quests=[
        ("Ritual supplies",["✓ Brightroot  3/3","• Moonleaf  1/4","1 of 2 gathered"]),
        ("A Seat at the Tavern",["Return to Mira Holt"]),
        ("Find the scout",["Bramble · 86 m"]),
        ("Deep in the mines",["Ore · 310 m · outside radar"]),
        ("The last watch",["Open Tasks to claim the reward"])
    ];
    internal string[] Detail(int i)=>QuestCount==0?["Open Tasks to track quests"]:
        i>=0 && i<Quests.Length?Quests[i].Details:[""];

    private double Extra(LayoutPart p,Rect bounds,string band){
        var index=RecipePreview.Index(p.Binding);
        var field=p.Children.FirstOrDefault(f=>f.Binding=="hud.questDetail."+index && !f.Hidden && !f.Frame(band).Hide);
        return (Detail(index).Length-1)*(field?.Frame(band).Bounds(bounds).Height??0);
    }
    internal double? QuestExtent(LayoutPart p,Rect b,string band){
        if(p.Binding!="hud.questList")return null;
        double bottom=0,shift=0;
        foreach(var row in p.Children.Where(c=>Show(c.Binding) && !c.Hidden && !c.Frame(band).Hide)){
            var rect=row.Frame(band).Bounds(b);
            shift+=Extra(row,rect,band);
            bottom=Math.Max(bottom,rect.Bottom-b.Y+shift);
        }
        return bottom+2;
    }
    internal double QuestShift(LayoutPart p,Rect bounds,string band,CombatCanvas.Instance? container){
        if(container?.Part.Binding!="hud.questList" || !p.Binding.StartsWith("hud.quest."))return 0;
        return container.Part.Children.TakeWhile(c=>c!=p).Where(c=>Show(c.Binding) && !c.Hidden && !c.Frame(band).Hide)
            .Sum(c=>Extra(c,c.Frame(band).Bounds(bounds),band));
    }

    internal Rect SavedBounds(CombatCanvas.Instance item,Rect rect,string band){
        var p=item.Part;
        if(p.Binding.StartsWith("hud.questDetail."))rect.Height/=Detail(RecipePreview.Index(p.Binding)).Length;
        if(p.Binding.StartsWith("hud.quest."))rect.Height=Math.Max(1,rect.Height-Extra(p,item.Box,band));
        return rect;
    }

    internal Rect WindowBounds(LayoutPart p,Rect b,Rect parent,string band,CombatCanvas.Instance? container,List<CombatCanvas.Instance> visible,bool preview){
        if(p.Binding=="hud.tracker" && Folded){
            var title=p.Children.FirstOrDefault(c=>c.Binding=="hud.tracking");
            b.Height=title==null?38:Math.Max(1,title.Frame(band).Bounds(b).Bottom-b.Y+1);
        }
        if(p.Binding.StartsWith("hud.quest.") && container!=null){
            b.Height+=Extra(p,b,band);
        }
        if(p.Binding.StartsWith("hud.questDetail."))b.Height*=Detail(RecipePreview.Index(p.Binding)).Length;
        if(p.Binding is not ("hud.chat" or "hud.insideChat"))return b;
        if(FullChat)return new Rect(10,12,Math.Max(1,parent.Width-20),Math.Max(1,parent.Height-24));
        if(preview && Windows.TryGetValue((parent.Width,parent.Height,Indoor),out var saved))b=saved;
        if(ChatMode==1){
            var anchor=visible.FirstOrDefault(v=>v.Part.Binding==(Indoor?"hud.bar":"hud.gold"))?.Box;
            double right=anchor?.Right??parent.Right-12,top=anchor?.Top??parent.Bottom-140;
            return new Rect(Math.Max(0,right-b.Width),Math.Max(0,top-56),b.Width,48);
        }
        return b;
    }
    internal string? ChatAction(Rect b,Point pt){
        if(FilterOpen)return FilterBoxes(b).FirstOrDefault(action=>action.Box.Contains(pt)).Key;
        if(ChatMode==1)return "hud.restore";
        if(FullChat && new Rect(b.Right-154,b.Top+12,78,46).Contains(pt))return "hud.filter";
        double x=pt.X-b.X,y=pt.Y-b.Y;
        if(FullChat)return new Rect(b.Right-62,b.Top+12,50,46).Contains(pt)?"hud.restore":null;
        if(y<=52){
            if(x<=52)return "hud.dock";
            if(x>=b.Width-52)return "hud.expand";
            if(x<=b.Width-98)return "hud.move";
            return "hud.filter";
        }
        if(x>=b.Width-40 && y>=b.Height-40)return "hud.resize";
        return null;
    }
}

internal sealed partial class CombatCanvas
{
    private (Point Point,Rect Box,bool Resize)? chatDrag;
    internal bool StartChatDrag(string key,Point pt){
        if(!Clean || Preview.World is not {ChatMode:0,Menu:0} || key is not ("hud.move" or "hud.resize"))return false;
        var panel=VisibleParts.FirstOrDefault(v=>v.Part.Binding is "hud.chat" or "hud.insideChat");
        if(panel==null)return false;
        chatDrag=(pt,panel.Box,key=="hud.resize");
        return true;
    }
    internal bool MoveChat(Point point){
        if(chatDrag is not {} start || Preview.World is not {} world)return false;
        var change=point-start.Point;
        var b=start.Box;
        if(start.Resize){
            b.Width=Math.Clamp(b.Width+change.X,190,Math.Max(190,Math.Min(420,Width-b.X)));
            b.Height=Math.Clamp(b.Height+change.Y,120,Math.Max(120,Math.Min(420,Height-b.Y)));
        }else{
            b.X=Math.Clamp(b.X+change.X,0,Math.Max(0,Width-b.Width));
            b.Y=Math.Clamp(b.Y+change.Y,0,Math.Max(0,Height-b.Height));
        }
        world.Windows[(Width,Height,world.Indoor)]=b;
        Compose();
        return true;
    }

    private void DrawFace(DrawingContext dc,int index,Rect b){
        var center=new Point(b.X+b.Width/2,b.Y+b.Height/2);
        var crop=new EllipseGeometry(center,b.Width/2-1,b.Height/2-1);
        dc.DrawGeometry(Brush("#1F2A25"),null,crop);
        if(Art.TryGetValue("player"+index,out var sprite)){
            // Head centres in the five bundled combat avatar frames, including the equipment margin.
            (double x,double y,double span)[] focus=[(.679,.29,.58),(.77,.29,.55),(.72,.30,.58),(.77,.30,.54),(.685,.28,.62)];
            var (x,y,span)=focus[index];
            var width=b.Width/span;var height=width*sprite.Height/sprite.Width;
            dc.PushClip(crop);
            dc.DrawImage(sprite,new Rect(center.X-x*width,center.Y-y*height,width,height));
            dc.Pop();
        }
        dc.DrawGeometry(null,new Pen(Brush("#DAAB56"),2),crop);
    }
    private void DrawRoster(DrawingContext dc,WorldHudPreview hud,Rect b){
        (string name,string state,double hp,double mana)[] people=[
            ("● Briar  ★","L50 Priest • In World",.86,.74),
            ("Fenn","L49 Mage • In Combat",.33,.54),
            ("Nyx","L50 Warrior • AI Tank • Following",.98,0),
            ("Oren","L47 Paladin • Offline",.59,.31)
        ];
        dc.PushTransform(new TranslateTransform(b.X,b.Y));
        double scale=Math.Min(b.Width/180,b.Height/200);
        dc.PushTransform(new ScaleTransform(scale,scale));
        for(int i=0;i<hud.Members;i++){
            var (name,state,hp,mana)=people[i];
            dc.PushOpacity(i==3?.58:1);
            dc.DrawRoundedRectangle(Brush("#E2141C22"),new Pen(Brush("#5BA9C7"),1.2),new Rect(22,1,157,46),7,7);
            DrawFace(dc,i+1,new Rect(1,1,46,46));
            HudText(dc,name,new Rect(49,2,126,14),10,i==0?"#8BF0B1":"#DAF2F9",true);
            HudText(dc,state,new Rect(49,15,126,12),7.8,"#B1CAD2",true);
            void Bar(double top,double height,double amount,string fill){
                var rect=new Rect(49,top,126,height);
                dc.DrawRoundedRectangle(Brush("#0C0E0F"),null,rect,2,2);
                rect.Width*=amount;
                dc.DrawRoundedRectangle(Brush(fill),null,rect,2,2);
            }
            Bar(31,8,hp,"#C6312B");
            HudText(dc,$"HP {hp*4800:0}/4800",new Rect(49,31,126,8),6,"#FFFFFF");
            if(mana>0)Bar(40,4,mana,"#458FE9");
            dc.Pop();
            dc.PushTransform(new TranslateTransform(0,50));
        }
        for(int i=0;i<hud.Members+2;i++)dc.Pop();
    }
}