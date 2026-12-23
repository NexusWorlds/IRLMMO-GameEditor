using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IRLMMO.Placement;

namespace IRLMMO.GameEditor;

internal partial class FurnitureWorkshop {
    bool bindingRules;
    Point? corner;
    Rect area;
    void InitPositioning(){
        PrecisionMode.ItemsSource=PositionRules.Modes;
        DrawLayer.ItemsSource=PositionRules.Layers;
        foreach(var c in new[]{EnableNudge,EnableRotate,Blocks,Overlap,Attaches,Magnet,Supports})
            c.Click+=(_,_)=>ChangePositioning(c);
        foreach(var c in new[]{PrecisionMode,DrawLayer})c.SelectionChanged+=(_,_)=>ChangePositioning(c);
        foreach(var t in new[]{LimitX,LimitY,FineStep})t.TextChanged+=(_,_)=>ChangePositioning(t);
    }
    bool PrecisionInputs()=>int.TryParse(FineStep.Text,out int s)&&s is >=1 and <=25&&
        int.TryParse(LimitX.Text,out int x)&&x is >=0 and <=100&&int.TryParse(LimitY.Text,out int y)&&y is >=0 and <=100;
    void BindPositioning(DecorPiece p){
        bindingRules=true;
        var r=p.Rules;
        PositionInspector.IsEnabled=!p.Reference;
        EnableNudge.IsChecked=r.Mode!="Fixed";EnableRotate.IsChecked=r.CanRotate;
        PrecisionMode.SelectedItem=r.Mode;DrawLayer.SelectedItem=r.Layer;
        LimitX.Text=r.LimitX.ToString();LimitY.Text=r.LimitY.ToString();FineStep.Text=r.Step.ToString();
        Blocks.IsChecked=r.Collision;Overlap.IsChecked=r.Overlap;Attaches.IsChecked=r.Attach;Magnet.IsChecked=r.Snap;Supports.IsChecked=r.Surface!=null;
        LimitX.IsEnabled=LimitY.IsEnabled=r.Mode=="Limited";FineStep.IsEnabled=r.Mode!="Fixed";
        Magnet.IsEnabled=r.Attach;
        Attaches.IsEnabled=Supports.IsEnabled=DrawLayer.IsEnabled=Blocks.IsEnabled=Overlap.IsEnabled=!p.Wall;
        ShelfBox.Visibility=r.Surface==null?Visibility.Collapsed:Visibility.Visible;
        if(r.Surface is {} shelf){
            double scale=Math.Min(210d/p.Width,142d/p.Depth);
            area=new Rect(106-p.Width*scale/2,72-p.Depth*scale/2,p.Width*scale,p.Depth*scale);
            SurfaceImage.Source=Art(p,0);
            Frame(SurfaceImage,area);
            Frame(SurfaceRect,new Rect(area.Left+shelf.Left*area.Width/1000,area.Top+shelf.Top*area.Height/1000,
                shelf.Width*area.Width/1000,shelf.Height*area.Height/1000));
        }
        PositionHelp.Text=p.Reference?"Duplicate this original to edit its rules.":p.Wall?"Wall pieces stay on their wall. Adjust them with limited offsets.":
            r.Attach?"Drop onto a marked surface. Drag away to detach.":r.Mode=="Free"?"Drag freely within the allowed area.":"Fixed uses the grid. Limited keeps the footprint in place while you nudge.";
        bindingRules=false;
    }
    void ChangePositioning(FrameworkElement changed){
        if(bindingRules||syncing||Active is not {Reference:false} p)return;
        if(!PrecisionInputs()){PositionHelp.Text="Use limits of 0–100 cm and a step of 1–25 cm.";return;}
        var r=p.Rules;
        bool attaches=Attaches.IsChecked==true,supports=Supports.IsChecked==true;
        bool solid=Blocks.IsChecked==true,overlap=Overlap.IsChecked==true;
        var mode=PrecisionMode.SelectedItem as string??r.Mode;
        var layer=DrawLayer.SelectedItem as string??r.Layer;
        if(changed==EnableNudge)mode=EnableNudge.IsChecked==true?"Limited":"Fixed";
        if(changed==Supports&&supports)attaches=false;
        if((changed==Blocks&&solid)||(changed==Overlap&&!overlap)||(changed==DrawLayer&&layer is not ("Surface" or "Elevated")))attaches=false;
        if(p.Wall){solid=false;overlap=true;layer="Wall";attaches=supports=false;if(mode=="Free")mode="Limited";}
        if(attaches){
            supports=false;solid=false;overlap=true;
            if(layer!="Elevated")layer="Surface";
            if(changed==Attaches)mode="Free";
        }
        if(!supports&&r.Surface!=null&&Book.Layout.Any(a=>a.Id==p.Id&&Book.Layout.Any(b=>b.Adjustment.ParentFurnishingId==a.Instance))){
            BindPositioning(p);Status.Text="Remove the attached decorations from this design first.";return;
        }
        p.Positioning=new(mode,EnableRotate.IsChecked==true,int.Parse(LimitX.Text),int.Parse(LimitY.Text),int.Parse(FineStep.Text),
            layer,solid,overlap,attaches,Magnet.IsChecked==true,supports?r.Surface??new Shelf():null);
        p.LayerType=solid?"furniture":"floor_decoration";
        syncing=true;Layer.SelectedItem=p.LayerType;syncing=false;
        if(changed is not TextBox)BindPositioning(p);
        Scene.Reconcile(p);dirty=true;Refresh();
    }
    static void Frame(FrameworkElement element,Rect rect){
        Canvas.SetLeft(element,rect.X);Canvas.SetTop(element,rect.Y);element.Width=rect.Width;element.Height=rect.Height;
    }
    void ShelfDown(object sender,MouseButtonEventArgs e){
        var at=e.GetPosition(SurfaceArea);if(!area.Contains(at))return;
        corner=at;SurfaceArea.CaptureMouse();
    }
    Rect Mark(Point start,Point p)=>new(start,new Point(Math.Clamp(p.X,area.Left,area.Right),Math.Clamp(p.Y,area.Top,area.Bottom)));
    void ShelfMove(object sender,MouseEventArgs e){
        if(corner is {} a&&SurfaceArea.IsMouseCaptured)Frame(SurfaceRect,Mark(a,e.GetPosition(SurfaceArea)));
    }
    void ShelfUp(object sender,MouseButtonEventArgs e){
        if(corner is not {} a||Active is not {Reference:false} p)return;
        var r=Mark(a,e.GetPosition(SurfaceArea));corner=null;SurfaceArea.ReleaseMouseCapture();
        int Unit(double f)=>(int)Math.Round(f*1000);
        int x=Unit((r.X-area.X)/area.Width),y=Unit((r.Y-area.Y)/area.Height);
        var shelf=new Shelf(x,y,Unit((r.Right-area.X)/area.Width)-x,Unit((r.Bottom-area.Y)/area.Height)-y);
        if(shelf.Valid){p.Positioning=p.Rules with{Surface=shelf};dirty=true;Scene.InvalidateVisual();}
        BindPositioning(p);
    }
    void FineMove(object sender,RoutedEventArgs e)=>Fine(((FrameworkElement)sender).Tag?.ToString());
    void FineKey(object sender,KeyEventArgs e){
        var tag=e.Key switch{System.Windows.Input.Key.Left=>"L",System.Windows.Input.Key.Right=>"R",System.Windows.Input.Key.Up=>"U",System.Windows.Input.Key.Down=>"D",_=>null};
        if(tag!=null){Fine(tag);e.Handled=true;}
    }
    void Fine(string? tag){
        if(!Scene.Nudge(tag=="L"?-1:tag=="R"?1:0,tag=="U"?1:tag=="D"?-1:0))
            Status.Text="Limit reached. Drag to reposition or choose Reset.";
        else Status.Text="Fine position updated. Hold an arrow to repeat.";
    }
}
