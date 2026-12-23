using System.Windows;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class WorldHudPreview
{
    internal bool NorthLocked;
    internal int Professions=3;
    internal double Heading=>NorthLocked?0:-.72;
    internal bool FilterOpen;
    internal bool Times=true,DraftTimes;
    internal int Channels=255,Draft;
    internal static readonly string[] ChannelNames=["Party","Local / Say","Guild","Tavern","Regional","Global","Tell","System / Status"];
    internal static readonly string[] Colors=["#74B9FF","#F5F7FA","#7ED957","#EDBB7E","#C7A6FF","#D58CFF","#58D6C7","#FFD166"];
    private static readonly (int id,string time,string sender,string body)[] History=[
        (5,"16:28","Nyx","Good luck on your runs today!"),
        (3,"16:31","Oren","Meet by the wanted board."),
        (6,"16:36","Briar","I saved a place for you."),
        (1,"16:39","Fenn","Over here!"),
        (2,"16:42","Briar","Ready to head out?"),
        (0,"16:44","Fenn","On my way!"),
        (4,"16:52","Nyx","Anyone near the tavern?"),
        (2,"16:58","You","Meet you at the board."),
        (7,"17:01","","World chat connected.")
    ];
    internal string ChannelSummary=>Channels switch{
        255=>"All channels",0=>"No channels selected",
        _=>string.Join(" · ",ChannelNames.Where((_,i)=>(Channels & (1<<i))!=0))
    };
    internal (string tag,string body,string color)[] Messages()=>History.Where(m=>(Channels & (1<<m.id))!=0)
        .Select(m=>((Times?m.time+"  ":"")+"["+ChannelNames[m.id]+"]  "+m.sender,m.body,Colors[m.id])).ToArray();

    internal bool FilterAction(string key){
        switch(key){
            case "hud.filter":Draft=Channels;DraftTimes=Times;FilterOpen=true;return true;
            case "hud.showAll":Draft=255;return true;
            case "hud.times":DraftTimes=!DraftTimes;return true;
            case "hud.applyFilter":Channels=Draft;Times=DraftTimes;FilterOpen=false;return true;
            case "hud.cancelFilter":FilterOpen=false;return true;
        }
        int i=RecipePreview.Index(key);
        if(i is <0 or >7)return false;
        if(key.StartsWith("hud.only.")){Draft=1<<i;return true;}
        if(key.StartsWith("hud.channel.")){Draft^=1<<i;return true;}
        return false;
    }

    internal static IEnumerable<(string Key,Rect Box)> FilterBoxes(Rect b){
        double width=Math.Min(362,b.Width-20),x=b.X+(b.Width-width)/2;
        var row=Math.Min(49,(b.Height-12)/11);
        var y=b.Y+(b.Height-11*row)/2;
        yield return ("hud.showAll",new Rect(x+width-90,y,90,row));
        for(int i=0;i<8;i++){
            yield return ("hud.channel."+i,new Rect(x,y+(1+i)*row,width-74,row));
            yield return ("hud.only."+i,new Rect(x+width-72,y+(1+i)*row,72,row));
        }
        yield return ("hud.times",new Rect(x,y+9*row,width,row));
        yield return ("hud.cancelFilter",new Rect(x,y+10*row,width/2-4,row));
        yield return ("hud.applyFilter",new Rect(x+width/2+4,y+10*row,width/2-4,row));
    }
}

internal sealed partial class CombatCanvas
{
    private static void DrawFilters(DrawingContext dc,WorldHudPreview hud,Rect b){
        dc.DrawRoundedRectangle(Brush("#15191B"),null,b,10,10);
        var boxes=WorldHudPreview.FilterBoxes(b).ToArray();
        var top=boxes[0].Box;
        HudText(dc,"Filter chat",new Rect(boxes[^2].Box.X+6,top.Y,top.Width+44,top.Height),Math.Min(19,top.Height*.65),"#FFDF99",true);
        foreach(var (key,box) in boxes){
            bool channel=key.StartsWith("hud.channel.");
            if(channel || key=="hud.times"){
                int i=RecipePreview.Index(key);
                bool selected=channel?(hud.Draft&(1<<i))!=0:hud.DraftTimes;
                string ink=channel?WorldHudPreview.Colors[i]:"#F2EDE2";
                var mark=new Rect(box.Left+7,box.Top+box.Height/2-8,16,16);
                dc.DrawRoundedRectangle(Brush(selected?"#C99F53":"#1E2225"),new Pen(Brush("#D6AF6D"),1),mark,3,3);
                if(selected)HudText(dc,"✓",mark,13,"#101617");
                HudText(dc,channel?WorldHudPreview.ChannelNames[i]:"Show timestamps",new Rect(box.X+35,box.Y,box.Width-35,box.Height),15,ink,true);
            }else{
                var fill=key=="hud.applyFilter"?"#35563C":"#352E24";
                dc.DrawRoundedRectangle(Brush(fill),null,new Rect(box.X,box.Y+2,box.Width,box.Height-4),6,6);
                HudText(dc,key switch{"hud.showAll"=>"Show all","hud.applyFilter"=>"Apply","hud.cancelFilter"=>"Cancel",_=>"Only"},box,14,"#FFDF99");
            }
        }
    }
}