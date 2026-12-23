using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    internal readonly HashSet<LayoutPart> Others=[];
    internal IEnumerable<LayoutPart> Selection=>Selected==null?[]:Others.Append(Selected);
    internal bool Chosen(LayoutPart p)=>Selected==p || Others.Contains(p);
    internal Instance? ViewOf(LayoutPart p)=>VisibleParts.FirstOrDefault(v=>v.Part==p && v.Index==Index)
        ?? VisibleParts.FirstOrDefault(v=>v.Part==p);
    internal Action<List<LayoutPart>>? Choose;
    internal bool AreaTool,Guides=true;
    internal Action<Point>? Context;
    private Rect? marquee;
    private bool append;
    private LayoutPart? pendingToggle;
    private readonly List<(LayoutPart Item,double X,double Y)> companions=[];
    private double? guideX,guideY;
    internal void Toggle(LayoutPart p)
    {
        var selection=Selection.ToList();
        if(!selection.Remove(p)){
            var descendants=CombatLayout.Walk(p.Children).ToHashSet();
            selection.RemoveAll(item=>descendants.Contains(item) || CombatLayout.Walk(item.Children).Contains(p) || item.Locked);
            if(!p.Locked || selection.Count==0)selection.Add(p);
        }
        Choose?.Invoke(selection);
    }
    internal List<LayoutPart> InArea(Rect rect)
    {
        var boxed=new List<LayoutPart>();
        foreach(var v in VisibleParts)
        {
            if(v.Part.Locked || !rect.Contains(v.Box) || v.Clip is Rect clip && !clip.Contains(v.Box))continue;
            if(!ActiveWindow(v) || Preview.Modal && !IsWindow(v))continue;
            if(boxed.Any(p=>p==v.Part || CombatLayout.Walk(p.Children).Contains(v.Part)))continue;
            boxed.Add(v.Part);
        }
        return boxed;
    }
    private static bool IsWindow(Instance v)
    {
        while(v.Container!=null)v=v.Container;
        return v.Part.When is "Loot" or "BossWin" or "Report" or "Dungeon" or "LootSummary" or "Modal";
    }
    private void FinishArea(Rect rect)
    {
        var result=InArea(rect);
        if(append)foreach(var p in Selection)
        {
            if(!p.Locked && !result.Any(q=>p==q || CombatLayout.Walk(q.Children).Contains(p) || CombatLayout.Walk(p.Children).Contains(q)))result.Add(p);
        }
        Choose?.Invoke(result);
    }
    private void ClearGesture()
    {
        if(moved)foreach(var (part,x,y) in companions){part.X=x;part.Y=y;}
        AreaTool=false;marquee=null;pendingToggle=null;
        companions.Clear();guideX=guideY=null;
    }
    internal Rect SnapToParts(Instance start,Rect rect,int grip)
    {
        guideX=guideY=null;
        var targets=VisibleParts.Where(v=>!Chosen(v.Part) && v.Container==start.Container && v.Index==start.Index &&
            (v.Clip==null || v.Clip.Value.IntersectsWith(v.Box))).Select(v=>v.Box).Append(start.Parent).ToList();
        static double[] Points(double first,double last)=>[first,(first+last)/2,last];
        double Nearest(double[] moving,IEnumerable<double> fixedPoints,out double? guide)
        {
            guide=null;double best=5/Scale,delta=0;
            foreach(double stop in fixedPoints)foreach(double edge in moving)
            {
                if(Math.Abs(stop-edge)>=best)continue;
                guide=stop;delta=stop-edge;best=Math.Abs(delta);
            }
            return delta;
        }
        bool left=grip is 0 or 3 or 7,top=grip is 0 or 1 or 4;
        double dx=Nearest(grip<0?Points(rect.Left,rect.Right):grip is 4 or 6?[]:[left?rect.Left:rect.Right],
            targets.SelectMany(r=>Points(r.Left,r.Right)),out guideX);
        double dy=Nearest(grip<0?Points(rect.Top,rect.Bottom):grip is 5 or 7?[]:[top?rect.Top:rect.Bottom],
            targets.SelectMany(r=>Points(r.Top,r.Bottom)),out guideY);
        if(grip<0)return new(rect.X+dx,rect.Y+dy,rect.Width,rect.Height);
        return DragBounds(start with{Box=rect},new Vector(dx,dy),grip,false);
    }
    private void PaintSelection(DrawingContext dc)
    {
        if(Clean)return;
        var pen=new Pen(Brush("#3DF2F0"),1.4/Scale);
        foreach(var v in VisibleParts.Where(v=>Others.Contains(v.Part)))
        {
            if(v.Clip is Rect clip)dc.PushClip(new RectangleGeometry(clip));
            dc.DrawRectangle(Brush("#183DF2F0"),pen,v.Box);
            if(v.Clip!=null)dc.Pop();
        }
        if(marquee is Rect area)dc.DrawRectangle(Brush("#313DF2F0"),pen,area);
        var line=new Pen(Brush("#FF78C7"),1.2/Scale);
        if(guideX is double x)dc.DrawLine(line,new(x,0),new(x,Height));
        if(guideY is double y)dc.DrawLine(line,new(0,y),new(Width,y));
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if(Clean || IsMouseCaptured)return;
        Focus();var pt=e.GetPosition(this);
        var hit=At(pt);
        if(hit!=null && !Chosen(hit.Part)){Index=hit.Index;Pick?.Invoke(hit.Part);}
        Context?.Invoke(pt);e.Handled=true;
    }
}
