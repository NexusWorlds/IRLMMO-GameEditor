using System.Windows;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IRLMMO.GameEditor;

internal sealed record LayoutFrame
{
    internal static readonly string[] Bands=["Compact","Phone","Tablet","Landscape"];
    internal static readonly string[] States=["Pressed","Disabled","Selected","Cooldown"];
    internal static string Band(CombatPreview preview)=>preview.Width>preview.Height?"Landscape":
        preview.Width<384?"Compact":preview.Width>=600?"Tablet":"Phone";
    public double X {get;set;}
    public double Y {get;set;}
    public double W {get;set;}
    public double H {get;set;}
    public double Wp {get;set;}
    public double Hp {get;set;}
    public double Ax {get;set;}
    public double Ay {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public double? MinX {get;set;}
    public double MinW {get;set;}=1;
    public double MinH {get;set;}=1;
    public double MaxW {get;set;}=4096;
    public double MaxH {get;set;}=4096;
    public bool Hide {get;set;}
    internal bool Valid=>(MinX==null || Math.Abs(MinX.Value)<=10000) && MinW>=1 && MinH>=1 && MaxW<=4096 && MaxH<=4096 && MaxW>=MinW && MaxH>=MinH &&
        new[]{X,Y,W,H,Wp,Hp,Ax,Ay}.All(x=>Math.Abs(x)<=10000);
    internal Rect Bounds(Rect parent)
    {
        double w=Math.Clamp(W+parent.Width*Wp/100,MinW,MaxW);
        double h=Math.Clamp(H+parent.Height*Hp/100,MinH,MaxH);
        var left=Math.Max(MinX??double.NegativeInfinity,X+(parent.Width-w)*Ax/100);
        return new(parent.X+left,parent.Y+Y+(parent.Height-h)*Ay/100,w,h);
    }
    internal void ResizeRule(Rect bounds,Rect parent,int rule)
    {
        if(rule==0)return;
        Wp=rule switch{2=>100*bounds.Width/parent.Width,3 or 5=>100,_=>0};
        Hp=rule switch{2=>100*bounds.Height/parent.Height,4 or 5=>100,_=>0};
        W=bounds.Width-parent.Width*Wp/100;H=bounds.Height-parent.Height*Hp/100;
        if(rule==2){
            Ax=parent.Width-bounds.Width>0?100*(bounds.Left-parent.Left)/(parent.Width-bounds.Width):50;
            Ay=parent.Height-bounds.Height>0?100*(bounds.Top-parent.Top)/(parent.Height-bounds.Height):50;
            Ax=Math.Clamp(Ax,0,100);Ay=Math.Clamp(Ay,0,100);
        }
        X=bounds.X-parent.X-(parent.Width-bounds.Width)*Ax/100;
        Y=bounds.Y-parent.Y-(parent.Height-bounds.Height)*Ay/100;
    }
}

internal sealed record TextMotion
{
    public bool Enabled {get;set;}=true;
    public int Size {get;set;}=17;
    public int CriticalSize {get;set;}=21;
    public int X {get;set;}
    public int Y {get;set;}
    public int Travel {get;set;}=84;
    public double Speed {get;set;}=1;
    public string Direction {get;set;}="Up";
    public string Damage {get;set;}="#FF7065";
    public string Incoming {get;set;}="#FF9471";
    public string Healing {get;set;}="#75EE9A";
    public string Critical {get;set;}="#FFDC58";
    public string Shield {get;set;}="#73DAFF";
    internal static readonly string[] Directions=["Up","Down","Left","Right","Outward","Inward"];
    internal bool Valid=>Size is >=6 and <=80 && CriticalSize is >=6 and <=100 && Speed is >=.25 and <=4 &&
        X is >=-400 and <=400 && Y is >=-400 and <=400 && Travel is >=0 and <=400 && Directions.Contains(Direction) &&
        new[]{Damage,Incoming,Healing,Critical,Shield}.All(v=>v!=null && Regex.IsMatch(v,@"^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"));
    internal Vector Delta(double t,bool enemy,int lane)
    {
        double d=t*Travel*(1+lane*.06);
        var move=Direction switch{
            "Down"=>new Vector(0,d),"Left"=>new Vector(-d,0),"Right"=>new Vector(d,0),
            "Outward"=>new Vector(enemy?d:-d,0),"Inward"=>new Vector(enemy?-d:d,0),_=>new Vector(0,-d)};
        return move+new Vector(X,Y);
    }
}
