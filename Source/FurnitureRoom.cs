using System.IO;
using System.Text.Json.Nodes;
using IRLMMO.Walls;
using IRLMMO.Placement;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed record SampleRoom(string Name,string Key,Rect Shell,Rect Area,Rect[] Regions,Rect[] Protected,bool Yard=false,bool Hall=false)
{
    public override string ToString()=>Name;
    static Rect Box(int x,int y,int right,int top)=>new(x,y,right-x,top-y);
    internal static List<SampleRoom> All(){
        List<SampleRoom> rooms=[
            new("Starter Cottage","home_shell_starter_cottage_v1",Box(-700,-500,700,500),Box(-530,-245,500,250),
                [Box(-530,-245,180,250),Box(110,-120,280,110),Box(210,-245,500,140)],
                [Box(-260,-250,-100,-110),Box(-530,-80,-410,80),Box(380,-80,500,80)]),
            new("Starter yard","home_yard_starter_v1",Box(-724,-543,724,543),Box(-610,-270,610,320),
                [Box(-635,-290,635,350),Box(-100,-350,50,-280)],
                [Box(-205,265,85,360),Box(-635,-360,635,-285),Box(-175,-360,125,-255),Box(-110,-330,110,330),Box(-555,-285,-415,-115)],true),
            new("Expanded Cottage","home_shell_expanded_cottage_v1",Box(-1448,-1086,1448,1086),Box(-1248,-544,1082,706),
                [Box(-1248,-544,-562,696),Box(-1248,436,-328,696),Box(-408,436,-168,706),Box(-268,-544,218,696),
                 Box(-476,-544,1082,-14),Box(450,-100,900,190),Box(268,96,1082,696)],
                [Box(-90,-710,200,-500),Box(-408,436,-168,706),Box(450,-100,900,190),Box(-1248,-120,-1000,120)]),
            new("Expanded yard","home_yard_expanded_cottage_v1",Box(-1448,-1086,1448,1086),Box(-1278,-734,1282,646),
                [Box(-1308,-764,1312,676),Box(-170,-950,170,-730)],
                [Box(-150,585,150,720),Box(-1360,-990,1360,-750),Box(-190,-970,190,-760),Box(-190,-875,190,690)],true)];
        static Rect Read(JsonNode? r)=>Box((int)r!["minX"]!,(int)r["minY"]!,(int)r["maxX"]!,(int)r["maxY"]!);
        using var stream=typeof(SampleRoom).Assembly.GetManifestResourceStream("FurnitureHall.json")!;
        foreach(var z in JsonNode.Parse(stream)!["zones"]!.AsArray()){
            var g=JsonNode.Parse(z!["geometryJson"]!.ToString())!;
            var floor=g["floor"]!;
            rooms.Add(new("Guild · "+z["displayName"],z["assetKey"]!.ToString(),Read(g["artBounds"]),Read(g["placementBounds"]),
                floor["walkableRegions"]!.AsArray().Select(Read).ToArray(),
                floor["protectedZones"]!.AsArray().Select(n=>Read(n!["bounds"])).ToArray(),z["zoneKey"]!.ToString()=="front_yard",true));
        }
        return rooms;
    }
}

internal sealed class FurnitureRoom:FrameworkElement
{
    internal static readonly Dictionary<string,int[][]> Runs=LoadRuns();
    static Dictionary<string,int[][]> LoadRuns(){
        using var source=typeof(FurnitureRoom).Assembly.GetManifestResourceStream("WallRuns.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,int[][]>>(source)!;
    }
    static readonly Dictionary<string,WallRun[]> walls=Runs.ToDictionary(k=>k.Key,k=>WallRun.Read(k.Value));
    WallRun[] Rails=>Room!=null&&walls.TryGetValue(Room.Key,out var list)?list:[];
    WallRun? Run(DecorPlacement p)=>WallRun.At(Rails,p.X,p.Y,p.Angle);
    Vector Offset(DecorPlacement p,DecorPiece item)=>item.Wall&&Run(p) is {} r?r.Offset(item.LiftCm):new(0,item.LiftCm);
    internal DecorPlacement? SnapWall(DecorPlacement p,Point? target=null,int step=0,DecorPlacement? ignore=null){
        var item=Piece(p.Id)!;
        if(!item.Wall)return p;
        if(Room==null||item.Scope==(Room.Hall?"home":"guild")||item.PlacementEligibility==(Room.Yard?"indoor":"outdoor"))return null;
        var taken=new List<Mount>();
        foreach(var q in Current)
            if(q.Instance!=(ignore??p).Instance&&Piece(q.Id) is {Wall:true} other)
                taken.Add(new(q.X,q.Y,q.Angle,Math.Max(other.Width,other.FootprintWidthCm)));
        var center=target??(new Point(p.X,p.Y)+Offset(p,item));
        var best=WallRun.Snap(item.Rules.CanRotate?Rails:Rails.Where(r=>r.Angle==p.Angle).ToArray(),center,Math.Max(item.Width,item.FootprintWidthCm),item.LiftCm,taken,p.Angle,step);
        return best is {} b?p with{X=b.X,Y=b.Y,Angle=b.Angle}:null;
    }
    // Repair only sample layouts. A full wall leaves the old copy available for pickup.
    internal int Rehang(string? id=null){
        int moved=0;
        foreach(var old in Current.Where(q=>(id==null||q.Id==id)&&Piece(q.Id)?.Wall==true).ToList()){
            if(SnapWall(old) is not {} next||next==old)continue;
            int index=Book.Layout.FindIndex(q=>ReferenceEquals(q,old));
            Book.Layout[index]=next;
            if(ReferenceEquals(Selected,old))Selected=next;
            moved++;
        }
        return moved;
    }
    internal SampleRoom? Room;
    internal BitmapSource? Backdrop;
    internal double Zoom=1;
    internal bool GridLines=true,Guides=true;
    internal Vector Pan;
    internal DecorPlacement? Selected;
    internal FurnitureBook Book=new();
    internal Func<string,DecorPiece?> Piece=_=>null;
    internal Func<DecorPiece,int,BitmapSource?> Source=(_,_)=>null;
    internal Action<DecorPlacement?>? Pick;
    internal Action? Changed;
    internal Action<double>? ZoomBy;
    readonly List<(Rect Box,DecorPlacement Place)> hits=[];
    internal double Scale=>Room==null?1:Math.Max(.001,Math.Min(ActualWidth/Room.Shell.Width,ActualHeight/Room.Shell.Height)*Zoom);
    Point Screen(double x,double y)=>new(ActualWidth/2+Pan.X+(x-Room!.Shell.X-Room.Shell.Width/2)*Scale,
        ActualHeight/2+Pan.Y-(y-Room.Shell.Y-Room.Shell.Height/2)*Scale);
    Rect ScreenRect(Rect b)=>new(Screen(b.Left,b.Bottom),Screen(b.Right,b.Top));
    IEnumerable<DecorPlacement> Current=>Book.Layout.Where(x=>x.Room==Room?.Key&&Piece(x.Id)!=null);
    IEnumerable<Support> Surfaces(){
        foreach(var p in Current){
            var item=Piece(p.Id)!;
            if(item.Rules.Surface is not {} surface||p.Adjustment.Attached||item.Wall)continue;
            double w=item.Width,h=item.Depth;
            int face=item.Facing(p.Angle);
            if(item.SwapAxes&&face%2==1)(w,h)=(h,w);
            else if(face!=0&&item.Art[face]!=""&&Source(item,face) is {} image)w=Math.Min(w*2,h*image.PixelWidth/image.PixelHeight);
            yield return Support.Make(p.Instance,new(p.X,p.Y),new Point(p.X,p.Y+item.LiftCm)+p.Adjustment.Delta,w,h,p.Angle,surface);
        }
    }
    Support? SupportFor(DecorPlacement p)=>p.Adjustment.Attached?Surfaces().FirstOrDefault(s=>s.Id==p.Adjustment.ParentFurnishingId):null;
    internal string ParentName(DecorPlacement p)=>Current.FirstOrDefault(q=>q.Instance==p.Adjustment.ParentFurnishingId) is {} a?Piece(a.Id)!.Name:"missing support";
    internal Point Position(DecorPlacement p)=>SupportFor(p)?.Resolve(p.Adjustment)??new Point(p.X,p.Y)+p.Adjustment.Delta;
    internal DecorPlacement Drag(DecorPlacement p,Point target){
        var r=Piece(p.Id)!.Rules;
        if(r.Attach&&Support.Nearest(Surfaces(),target,r.Snap) is {} s)
            return p with{X=(int)s.Anchor.X,Y=(int)s.Anchor.Y,Adjustment=s.Capture(target)};
        var (a,shift)=r.Drag(target);
        return p with{X=(int)a.X,Y=(int)a.Y,Adjustment=shift};
    }
    internal void Reconcile(DecorPiece item){
        for(int i=0;i<Book.Layout.Count;i++){
            var p=Book.Layout[i];if(p.Id!=item.Id)continue;
            var a=p.Adjustment;
            if(a.Attached&&!item.Rules.Attach||item.Rules.Mode=="Fixed"&&!a.Attached)a=new();
            else if(item.Rules.Mode=="Limited")a=a with{X=Math.Clamp(a.X,-item.Rules.LimitX,item.Rules.LimitX),Y=Math.Clamp(a.Y,-item.Rules.LimitY,item.Rules.LimitY)};
            var next=p with{Adjustment=a};Book.Layout[i]=next;
            if(ReferenceEquals(p,Selected))Selected=next;
        }
    }
    internal bool Nudge(int x,int y){
        if(Selected is not {} p||Piece(p.Id) is not {} spec||spec.Rules.Mode=="Fixed")return false;
        var r=spec.Rules;
        var next=p with{Adjustment=p.Adjustment.StepBy(r,x,y)};
        if(x!=0||y!=0){
            var target=Position(p)+new Vector(x*r.Step,y*r.Step);
            if(SupportFor(p) is {} s)next=p with{Adjustment=s.Capture(target)};
            else if(r.Mode=="Free")next=Drag(p,target);
        }
        if(next==p||Problem(next)!=null)return false;
        Replace(next);return true;
    }
    internal Rect Bounds(DecorPlacement p){
        var item=Piece(p.Id)!;
        double r=p.Angle*Math.PI/180,c=Math.Abs(Math.Cos(r)),s=Math.Abs(Math.Sin(r));
        double x=(c*item.FootprintWidthCm+s*item.FootprintDepthCm)/2,y=(s*item.FootprintWidthCm+c*item.FootprintDepthCm)/2;
        return new Rect(new Point(Math.Floor(p.X-x),Math.Floor(p.Y-y)),new Point(Math.Ceiling(p.X+x),Math.Ceiling(p.Y+y)));
    }
    static bool Overlap(Rect a,Rect b)=>a.Left<b.Right&&a.Right>b.Left&&a.Top<b.Bottom&&a.Bottom>b.Top;
    internal string? Problem(DecorPlacement p){
        var spec=Piece(p.Id)!;
        var room=Room!;
        if(spec.Scope=="guild"&&!room.Hall)return "Guild Hall only";
        if(spec.Scope=="home"&&room.Hall)return "Personal housing only";
        if(spec.PlacementEligibility=="indoor"&&room.Yard)return "Indoor item";
        if(spec.PlacementEligibility=="outdoor"&&!room.Yard)return "Outdoor item";
        if(spec.Wall&&SnapWall(p)!=p)return "Drag to a free wall";
        if(p.Adjustment.Attached)return spec.Rules.Attach&&SupportFor(p)!=null?null:"Missing surface";
        var box=Bounds(p);
        if(!spec.Wall&&p.Adjustment.Delta.LengthSquared>0){
            var visual=box;visual.Offset(p.Adjustment.Delta);
            if(!room.Area.Contains(visual)||!room.Regions.Any(r=>r.Contains(visual))||room.Protected.Any(r=>Overlap(r,visual)))return "Offset outside usable room";
        }
        if(!room.Area.Contains(box)||!room.Regions.Any(r=>r.Contains(box)))return "Outside placement area";
        if(room.Protected.Any(r=>Overlap(r,box)))return "Keep access clear";
        if(!spec.Rules.Overlap)
            foreach(var other in Current.Where(q=>q.Instance!=p.Instance))
                if(Piece(other.Id) is {} o&&!o.Rules.Overlap&&Overlap(box,Bounds(other)))return "Overlaps "+o.Name;
        return null;
    }
    protected override void OnRender(DrawingContext dc){
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(23,40,52)),null,new Rect(RenderSize));
        hits.Clear();
        if(Room==null||ActualWidth<2||ActualHeight<2)return;
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        if(Backdrop!=null)dc.DrawImage(Backdrop,ScreenRect(Room.Shell));
        if(GridLines){
            var minor=new Pen(new SolidColorBrush(Color.FromArgb(65,255,237,200)),1);
            var edge=new Pen(new SolidColorBrush(Color.FromArgb(180,117,225,211)),1);
            foreach(var box in Room.Regions){
                for(double x=Math.Ceiling(box.Left/50)*50;x<box.Right;x+=50)dc.DrawLine(minor,Screen(x,box.Top),Screen(x,box.Bottom));
                for(double y=Math.Ceiling(box.Top/50)*50;y<box.Bottom;y+=50)dc.DrawLine(minor,Screen(box.Left,y),Screen(box.Right,y));
                dc.DrawRectangle(null,edge,ScreenRect(box));
            }
            foreach(var box in Room.Protected)dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(73,241,67,72)),null,ScreenRect(box));
        }
        foreach(var p in Current.OrderBy(p=>p.Adjustment.Attached?5:Piece(p.Id)!.Rules.Order)){
            var spec=Piece(p.Id)!;
            var run=spec.Wall?Run(p):null;
            var offset=Offset(p,spec);
            var pos=Position(p);
            var center=Screen(pos.X+offset.X,pos.Y+offset.Y-spec.LiftCm);
            double w=spec.Width*Scale,h=spec.Depth*Scale;
            int facing=spec.Facing(p.Angle);
            var image=Source(spec,facing);
            if(spec.SwapAxes&&facing%2==1)(w,h)=(h,w);
            else if(facing!=0&&spec.Art[facing]!=""&&image!=null)w=Math.Min(2*w,h*image.PixelWidth/image.PixelHeight);
            var rect=new Rect(center.X-w/2,center.Y-h/2-spec.LiftCm*Scale,w,h);
            var rot=new RotateTransform(spec.Turn(p.Angle),center.X,center.Y);
            dc.PushTransform(rot);
            int light=Array.IndexOf(FurnitureBook.Glows,spec.Glow);
            if(light>0&&spec.EmitsLight){
                double radius=Math.Max(w,h)*.775;
                var color=(Color)ColorConverter.ConvertFromString(FurnitureBook.GlowHex[light]);
                var fade=color;fade.A=0;color.A=spec.GlowAlpha(Environment.TickCount64);
                dc.DrawEllipse(new RadialGradientBrush(color,fade),null,new Point(center.X,center.Y-spec.LiftCm*Scale),radius,radius);
            }
            if(run is {Side:not 0} wall){
                dc.PushTransform(new TranslateTransform(center.X,center.Y-spec.LiftCm*Scale));
                var plane=new MatrixTransform(wall.Plane(spec.Id));
                dc.PushTransform(plane);
                var local=new Rect(-w/2,-h/2,w,h);
                if(image!=null)dc.DrawImage(image,local);
                dc.Pop();dc.Pop();
                rect=plane.TransformBounds(local);
                rect.Offset(center.X,center.Y-spec.LiftCm*Scale);
            }else if(image!=null)dc.DrawImage(image,rect);
            dc.Pop();
            hits.Add((rot.TransformBounds(rect),p));
        }
        if(Guides&&Selected!=null&&Piece(Selected.Id)?.Rules.Attach==true)
            foreach(var surface in Surfaces())dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(50,70,255,199)),new Pen(Brushes.Aquamarine,1.5),ScreenRect(surface.Area));
        if(Guides&&Selected is {} pick&&Piece(pick.Id) is {Wall:true} hanging){
            foreach(var r in Rails){
                var offset=r.Offset(hanging.LiftCm);
                Point End(int v)=>Screen((r.Side==0?v:r.Line)+offset.X,(r.Side==0?r.Line:v)+offset.Y);
                if(r.End-r.Start>=hanging.Width)dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(165,98,252,225)),2),End(r.Start),End(r.End));
            }
        }
        if(Guides)foreach(var p in Current){
            bool selected=ReferenceEquals(p,Selected);
            var bad=Problem(p)!=null;
            if(p.Adjustment.Attached&&hits.Find(h=>h.Place.Instance==p.Instance) is var hit){
                if(selected||bad)dc.DrawRectangle(null,new Pen(bad?Brushes.OrangeRed:Brushes.Aquamarine,2),hit.Box);
            }else if(selected||bad||GridLines)
                dc.DrawRectangle(null,new Pen(bad?Brushes.OrangeRed:selected?Brushes.Aquamarine:Brushes.LightGoldenrodYellow,selected?2.5:1),ScreenRect(Bounds(p)));
        }
        dc.Pop();
    }
    Point down;
    Vector original;
    DecorPlacement? moved;
    bool dragging;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        if(Room==null)return;
        Focus();
        down=e.GetPosition(this);original=Pan;
        moved=hits.LastOrDefault(h=>h.Box.Contains(down)).Place;
        if(moved!=null){Selected=moved;Pick?.Invoke(Selected);}
        dragging=true;
        CaptureMouse();InvalidateVisual();e.Handled=true;
    }
    internal void Replace(DecorPlacement p){
        int i=Book.Layout.FindIndex(x=>ReferenceEquals(x,Selected));
        if(i<0)return;
        Book.Layout[i]=Selected=p;
        for(int j=0;j<Book.Layout.Count;j++){
            var child=Book.Layout[j];
            if(child.Adjustment.ParentFurnishingId==p.Instance)Book.Layout[j]=child with{X=p.X,Y=p.Y};
        }
        Changed?.Invoke();InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(!dragging||e.LeftButton!=MouseButtonState.Pressed)return;
        var delta=e.GetPosition(this)-down;
        if(moved==null){Pan=original+delta;InvalidateVisual();}
        else{
            if(Piece(moved.Id) is {Wall:true} wall){
                var aim=Position(moved)+Offset(moved,wall)+new Vector(delta.X,-delta.Y)/Scale;
                if(SnapWall(moved,aim,ignore:Selected) is {} snapped && snapped!=Selected)Replace(snapped with{Adjustment=new()});
            }else{
                var next=Drag(moved,Position(moved)+new Vector(delta.X,-delta.Y)/Scale);
                if(Piece(moved.Id)?.Rules.Mode!="Free"||Problem(next)==null)Replace(next);
            }
        }
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){dragging=false;ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e){dragging=false;}
    protected override void OnMouseWheel(MouseWheelEventArgs e){ZoomBy?.Invoke(e.Delta>0?.25:-.25);e.Handled=true;}
}
