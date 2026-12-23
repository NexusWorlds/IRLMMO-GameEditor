using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private Window? comparison;
        private readonly DispatcherTimer reviewTimer=new(){Interval=TimeSpan.FromMilliseconds(350)};
        private LayoutReview? reviewer;
        private readonly List<CombatCanvas> samples=[];
        private ListBox warnings=null!;
        private TextBlock checkTitle=null!;
        private readonly List<(int Device,bool Rotate)> views=[(0,false),(1,false),(4,false),(1,true)];
        private void SetupReview()
        {
            reviewer=new LayoutReview(CombatLayout.Open(baseline));
            reviewTimer.Tick+=(_,_)=>{reviewTimer.Stop();if(canvas.Fight==null && View.IsVisible)Review();};
        }
        private void QueueReview()
        {
            reviewTimer.Stop();if(ready && canvas.Fight==null)reviewTimer.Start();
        }
        private void Review()
        {
            if(!ready || reviewer==null || canvas.Fight!=null)return;
            var current=reviewer.Check(canvas);
            checkStatus.Content=current.Count==0?"✓  Checks clear":$"Review  ·  {current.Count}";
            checkStatus.Foreground=CombatCanvas.Brush(current.Count==0?"#127465":"#974111");
            checkStatus.ToolTip=current.Count==0?"No warnings in this view. Compare other devices.":string.Join("\n",current.Take(5).Select(i=>i.Layer.Name+" · "+i.Category))+"\nClick to compare and inspect.";
            if(comparison==null)return;
            warnings.Items.Clear();
            AddWarnings(current,-1,"Current");
            for(int i=0;i<samples.Count;i++){
                var view=samples[i];var (device,rotated)=views[i];var (w,h)=sizes[device];
                view.Roots=layout.Nodes;view.Art=canvas.Art;view.Feedback=layout.Feedback;
                view.Preview=canvas.Preview with{Width=rotated?h:w,Height=rotated?w:h,Animate=false};
                view.Clean=canvas.Clean;view.Elapsed=canvas.Elapsed;
                view.OpenMenus.Clear();view.OpenMenus.UnionWith(canvas.OpenMenus);
                view.Compose();
                if(view.Width!=canvas.Width || view.Height!=canvas.Height)
                    AddWarnings(reviewer.Check(view),i,$"{view.Width} × {view.Height}");
            }
            checkTitle.Text=warnings.Items.Count==0?"No issues found in these previews":$"Layout review   ·   {warnings.Items.Count} findings";
        }
        private void AddWarnings(List<LayoutIssue> issues,int view,string device)
        {
            foreach(var issue in issues){
                var line=new ListBoxItem{Content=$"{device}    ·    {issue.Category}    ·    {issue.Layer.Name}    —    {issue.Detail}",
                    Tag=(view,issue),ToolTip="Click to inspect this layer in the main editor.",Padding=new(6,4,6,4)};
                warnings.Items.Add(line);
            }
        }
        private void Jump(int index,LayoutIssue? issue)
        {
            if(canvas.Fight!=null)return;
            if(index>=0){
                var d=views[index];landscape=d.Rotate;
                if(devices.SelectedIndex==d.Device)ApplySize();else devices.SelectedIndex=d.Device;
            }
            if(issue!=null && items.ContainsKey(issue.Layer)){
                canvas.Index=issue.Row;Solo(issue.Layer);canvas.Reveal();
                Status(issue.Layer.Name+" · "+issue.Detail);
            }
            owner.Activate();canvas.Focus();
        }
        private void Compare()
        {
            if(canvas.Fight!=null)return;
            if(comparison!=null){Review();comparison.Activate();return;}
            BuildComparison();comparison!.Show();
        }
        private void BuildComparison()
        {
            comparison=new Window{Title="Compare devices   /   Layout review",Owner=owner.IsLoaded?owner:null,ShowInTaskbar=false,
                Width=Math.Min(1220,SystemParameters.WorkArea.Width),Height=Math.Min(840,SystemParameters.WorkArea.Height),
                MinWidth=700,MinHeight=470,Background=Brushes.White,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var root=new DockPanel{Background=Brushes.White};comparison.Content=root;
            DockAt(root,Readout("Device previews",18,"#143C48",true),Dock.Top);
            DockAt(root,Label("Keep this window open while editing. Click a preview to switch devices or a warning to locate the layer."),Dock.Top);
            warnings=new ListBox{Height=142,BorderThickness=new(0),Margin=new(6,0,6,4)};
            warnings.SelectionChanged+=(_,_)=>{
                if(warnings.SelectedItem is ListBoxItem{Tag:ValueTuple<int,LayoutIssue> item}){
                    warnings.SelectedIndex=-1;Jump(item.Item1,item.Item2);
                }
            };
            DockAt(root,warnings,Dock.Bottom);
            checkTitle=Readout("",14,"#153D4D",true);DockAt(root,checkTitle,Dock.Bottom);
            var grid=new UniformGrid{Rows=1,Columns=views.Count,Background=CombatCanvas.Brush("#172533")};root.Children.Add(grid);
            for(int idx=0;idx<views.Count;idx++){
                int i=idx;
                var view=Proof();samples.Add(view);
                var pane=new DockPanel{Margin=new(6),Background=CombatCanvas.Brush("#233546")};
                var header=new DockPanel{Margin=new(4)};
                var rotate=Tool(Btn("Rotate","Rotate this preview.",()=>{
                    var d=views[i];views[i]=(d.Device,!d.Rotate);Review();
                }),"\uE7AD");rotate.Foreground=Brushes.White;DockAt(header,rotate,Dock.Right);
                header.Children.Add(Options(deviceNames[..6],views[i].Device,"Choose a preview device.",d=>{views[i]=(d,views[i].Rotate);Review();}));
                DockAt(pane,header,Dock.Top);
                var footer=Readout("",12,"#A6E7D6",true);footer.HorizontalAlignment=HorizontalAlignment.Center;
                view.SizeChanged+=(_,_)=>footer.Text=$"{view.Width} × {view.Height} dp  ·  {LayoutFrame.Band(view.Preview)}";
                DockAt(pane,footer,Dock.Bottom);
                var frame=new Border{Background=Brushes.Transparent,Padding=new(7),Child=new Viewbox{Child=view,Stretch=Stretch.Uniform},
                    Cursor=System.Windows.Input.Cursors.Hand,ToolTip="Edit at this size"};
                frame.MouseLeftButtonDown+=(_,_)=>Jump(i,null);
                pane.Children.Add(frame);grid.Children.Add(pane);
            }
            comparison.Closed+=(_,_)=>{samples.Clear();comparison=null;warnings=null!;};
            Review();
        }
    }
}
