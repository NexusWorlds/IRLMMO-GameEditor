using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRLMMO.GameEditor;

public partial class EquipmentStudio
{
    bool movingTime,seekPending;
    long lastTick=Environment.TickCount64;
    int dragHandle=-1;
    Point[] handles=[];
    void Pause(bool value){
        paused=value;Play.Content=value?"Play":"Pause";lastTick=Environment.TickCount64;seekPending=true;
    }
    void Seek(object sender,RoutedPropertyChangedEventArgs<double> e){if(!loading && !movingTime)Pause(true);}
    void Previous(object sender,RoutedEventArgs e){Pause(true);TimeBar.Value=Math.Max(0,TimeBar.Value-1000d/30);}
    void Forward(object sender,RoutedEventArgs e){Pause(true);TimeBar.Value=Math.Min(6000,TimeBar.Value+1000d/30);}
    void Sandbox(object sender,RoutedEventArgs e){
        bool previous=paused;Pause(true);
        try{new LookSandbox(android,art,layer,draft,PreviewPack){Owner=this}.ShowDialog();}
        catch(Exception ex){Message.Text=ex.Message;}
        finally{Pause(previous);}
    }
    void InitHandles(){
        Motion.SelectionChanged+=(_,_)=>{
            movingTime=true;
            TimeBar.Value=0;
            movingTime=false;
            Pause(false);
        };
        Guide.Click+=(_,_)=>{if(Guide.IsChecked==true)Pause(true);DrawHandles();};
        CustomStage.SizeChanged+=(_,_)=>DrawHandles();
        Zoom.ValueChanged+=(_,_)=>DrawHandles();
        CustomStage.PreviewMouseLeftButtonDown+=(_,e)=>{
            for(int i=0;i<handles.Length;i++){
                if((e.GetPosition(Guides)-handles[i]).Length>12)continue;
                Pause(true);dragHandle=i;CustomStage.CaptureMouse();e.Handled=true;return;
            }
        };
        CustomStage.PreviewMouseMove+=(_,e)=>{
            if(dragHandle<0 || !CustomStage.IsMouseCaptured || handles.Length!=3 || player==null || draft.Effect==null)return;
            e.Handled=true;
            var p=e.GetPosition(Guides);
            var anchor=player.Anchor;
            double k=ScaleFactor();
            if(k<=0)return;
            var delta=p-Origin();
            var world=new Vector((flipped?-1:1)*delta.X/k,-delta.Y/k);
            var baseLine=new Vector(anchor[2],anchor[3]);
            if(baseLine.Length<.1)return;
            var fx=draft.Effect;
            var mid=baseLine*.43+new Vector(fx.X,fx.Y);
            double radians=-fx.Rotation*Math.PI/180;
            var v=new Vector(baseLine.X*Math.Cos(radians)-baseLine.Y*Math.Sin(radians),baseLine.X*Math.Sin(radians)+baseLine.Y*Math.Cos(radians));
            int sign=dragHandle==0?-1:1;
            if(dragHandle==2){
                var normal=new Vector(-v.Y,v.X);
                Effects.Align(fx.X,fx.Y,fx.Rotation,fx.FireLength??100,Vector.Multiply(world-mid,normal)*100/normal.LengthSquared);
            }else{
                var fixedEnd=mid-v*(sign*.75*(fx.FireLength??100)/100);
                var distance=(world-fixedEnd)*sign;
                var move=(world+fixedEnd)*.5-baseLine*.43;
                if(distance.Length>1)Effects.Align(move.X,move.Y,-Vector.AngleBetween(baseLine,distance),distance.Length*100/(baseLine.Length*1.5),fx.Curve);
            }
            DrawHandles();
        };
        CustomStage.PreviewMouseLeftButtonUp+=(_,e)=>{if(dragHandle>=0){dragHandle=-1;CustomStage.ReleaseMouseCapture();e.Handled=true;}};
        CustomStage.LostMouseCapture+=(_,_)=>dragHandle=-1;
    }
    double ScaleFactor()=>player==null?0:Math.Min(After.ActualWidth/player.FrameWidth,After.ActualHeight/340)*Zoom.Value/100*340/287;
    Point Origin(){
        var a=player!.Anchor;var k=ScaleFactor();
        return new Point(Guides.ActualWidth/2+(flipped?-1:1)*a[0]*k,Guides.ActualHeight/2+(115.5-a[1])*k);
    }
    void DrawHandles(){
        Guides.Children.Clear();handles=[];
        bool visible=Effects.Weapon && draft.Effect?.Kind=="fire";
        Guide.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        if(!visible || Guide.IsChecked!=true || player==null || ScaleFactor()<=0)return;
        var a=player.Anchor;var fx=draft.Effect!;
        Vector v=new(a[2],a[3]);
        if(v.Length<.1)return;
        var mid=.43*v+new Vector(fx.X,fx.Y);
        Matrix m=Matrix.Identity;m.Rotate(-fx.Rotation);
        var axis=m.Transform(v);
        var half=axis*(.75*(fx.FireLength??100)/100);
        var bend=new Vector(-axis.Y,axis.X)*(fx.Curve*.01);
        Point Project(Vector q)=>Origin()+new Vector((flipped?-1:1)*q.X,-q.Y)*ScaleFactor();
        handles=[Project(mid-half),Project(mid+half),Project(mid+bend)];
        var path=new Polyline{Stroke=Brushes.White,StrokeThickness=1.6,StrokeDashArray=new DoubleCollection{3,2}};
        for(int j=-20;j<=20;j++){var t=j/20d;path.Points.Add(Project(mid+half*t+bend*(1-t*t)));}
        Guides.Children.Add(path);
        for(int i=0;i<3;i++){
            var dot=new Ellipse{Width=15,Height=15,Fill=i==2?Brushes.Gold:Brushes.Turquoise,Stroke=Brushes.MidnightBlue,StrokeThickness=2};
            Canvas.SetLeft(dot,handles[i].X-7.5);Canvas.SetTop(dot,handles[i].Y-7.5);Guides.Children.Add(dot);
        }
    }
}
