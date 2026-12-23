using System.Windows;
using System.Reflection;
using System.IO;
using IRLMMO.GameEditor;
using System.Windows.Controls;
partial class SceneCheck
{
    static WrapPanel OptionsTray(WrapPanel sim)=>(WrapPanel)sim.Children.OfType<Button>().Single(b=>b.Tag is WrapPanel).Tag;
    static Button AddTool(Grid workspace,string name){
        var row=(WrapPanel)((DockPanel)workspace.Children[0]).Children[1];
        var panel=(WrapPanel)((Button)row.Children[0]).Tag;
        return panel.Children.OfType<Button>().Single(b=>b.Tag as string==name);
    }

    static void CheckWorkspace(DockPanel dock,CombatCanvas canvas,WrapPanel tools,string path)
    {
        var designer=canvas.Pick!.Target!;
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        object? Call(string name,params object[] args)=>designer.GetType().GetMethod(name,flags)!.Invoke(designer,args);
        T Field<T>(string name)=>(T)designer.GetType().GetField(name,flags)!.GetValue(designer)!;
        var dir=Path.GetFullPath("recover-"+Guid.NewGuid().ToString("N"));
        var safety=new LayoutRecovery(dir);
        designer.GetType().GetField("backups",flags)!.SetValue(designer,safety);
        Call("Load",path);
        canvas.Preview=new();canvas.Compose();
        var layer=CombatLayout.Walk(canvas.Roots).Single(p=>p.Id=="slot0");
        var layout=Field<CombatLayout>("layout");
        var before=layer.BaseFrame with{};
        var normal=LayerStyle.From(layer);var active=normal with{Fill="#1D9BCE",Stroke="#FFE692",Line=3};
        layer.States["Pressed"]=active;
        layer.States["Cooldown"]=active with{Fill="#A90000"};
        layer.States["Disabled"]=active with{Opacity=.35};
        var target=CombatLayout.Walk(canvas.Roots).Single(p=>p.Id=="enemyCard");
        target.States["Selected"]=active;
        canvas.Compose();
        Check(canvas.ViewOf(target)!.Style==active && canvas.ViewOf(layer)!.Style==null,"Target and normal");
        canvas.Press("action.0");Check(canvas.ViewOf(layer)!.Style==active,"Pressed appearance");
        canvas.Press(null);canvas.NextReady[0]=4;canvas.Elapsed=1;canvas.Compose();
        Check(canvas.ViewOf(layer)!.Style!.Fill=="#A90000","Cooldown style");
        canvas.ResetAnimation();canvas.GlobalEnd=2;canvas.Compose();
        Check(canvas.ViewOf(layer)!.Style!.Opacity==.35,"Disabled appearance");canvas.ResetAnimation();
        var bar=CombatLayout.Walk(canvas.Roots).Single(p=>p.Id=="partyHp");
        bar.Rules["Compact"]=bar.BaseFrame with{X=19};
        canvas.Preview=new(Width:320,Height:640);canvas.Compose();
        Check(bar.X==19,"Compact placement");
        bar.X+=4;
        var other=new CombatCanvas{Preview=new(Width:800,Height:1280),Roots=canvas.Roots,Art=canvas.Art};
        other.Compose();
        Check(bar.X==23 && other.ViewOf(bar)!.Box.X==other.ViewOf(bar)!.Parent.X+5,"Read-only tablet preview");
        canvas.Preview=new(Width:812,Height:375);canvas.Compose();
        Check(bar.X==5 && LayoutFrame.Band(canvas.Preview)=="Landscape","Landscape placement");
        bar.Rules["Landscape"]=bar.BaseFrame with{Hide=true};
        canvas.Compose();Check(canvas.ViewOf(bar)==null,"Hide override");
        canvas.Preview=new();canvas.Compose();
        var frame=new LayoutFrame();
        frame.ResizeRule(new Rect(15,30,270,40),new Rect(0,0,300,600),3);
        Check(frame.Bounds(new Rect(0,0,450,700))==new Rect(15,30,420,40),"Stretch both margins");
        frame.ResizeRule(new Rect(15,30,270,40),new Rect(0,0,300,600),2);
        Check(frame.Bounds(new Rect(0,0,600,1200))==new Rect(30,60,540,80),"Scale placement");
        var motion=new TextMotion{X=10,Y=-4,Speed=2,Size=24,Direction="Left",Healing="#123456"};
        Check(motion.Delta(.5,false,0)==new Vector(-32,-4),"Text travel and position");
        Call("Checkpoint");layout.Feedback=canvas.Feedback=motion;
        Call("TryBackup");
        var file=safety.Files().Single();
        Check(LayoutRecovery.Label(file)=="Untitled","Recovery name");
        var restored=CombatLayout.Open(file.FullName);
        Check(restored.Feedback==motion && restored.Version==5,"Motion round trip");
        Check(CombatLayout.Walk(restored.Nodes).Single(p=>p.Id=="partyHp").Rules["Compact"].X==23,"Saved breakpoint");
        Check(CombatLayout.Walk(restored.Nodes).Single(p=>p.Id=="slot0").States["Pressed"]==active,"Saved interaction state");
        Call("TryBackup");Check(safety.Files().Length==1,"No duplicated autosave");
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click((Button)tools.Children[3]);Check(canvas.Feedback!=motion,"Undo feedback");
        Click((Button)tools.Children[4]);Check(canvas.Feedback==motion,"Redo feedback");
        Call("RestoreCopy",file.FullName);
        Check(Field<string?>("documentPath")==null && canvas.Feedback==motion,"Recovery requires Save As");
        var review=new LayoutReview(CombatLayout.Open(path));
        canvas.Preview=new();canvas.Compose();
        var original=review.Check(canvas);
        Console.WriteLine("Review findings on example: "+string.Join(", ",original.Select(i=>i.Layer.Name+" "+i.Category).Take(10)));
        Check(!original.Any(i=>i.Category.Contains("binding")),"Stock bindings");
        var bad=new LayoutPart{Name="Broken",Binding="unknown",W=12,H=6,Kind="Text",Text="Text too long"};
        var button=CombatBindings.Create("Button",false);button.W=21;
        var overlap=CombatBindings.Create("Button",false);
        var empty=new LayoutPart{Kind="Meter",W=10,H=40,X=-1};
        canvas.Roots.AddRange([bad,button,overlap,empty]);canvas.Compose();
        var issues=review.Check(canvas);
        foreach(var name in new[]{"Overlapping controls","Unknown binding","Small control","Clipped text","Missing binding","Outside screen"})
            Check(issues.Any(i=>i.Category==name),"Detect "+name);
        canvas.Roots.RemoveRange(canvas.Roots.Count-4,4);canvas.Compose();
        Call("BuildComparison");
        var window=Field<Window>("comparison");
        Check(Field<List<CombatCanvas>>("samples").Count==4,"Four previews");
        Shot((FrameworkElement)window.Content,1190,790,"compare.png");
        window.Close();
        Call("Load",path);canvas.Preview=new();canvas.Compose();
        var selected=CombatLayout.Walk(canvas.Roots).Single(p=>p.Id=="partyHp");
        canvas.Pick!(selected);
        var fields=Field<StackPanel>("fields");
        var tabs=fields.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().First();
        Click((Button)tabs.Children[1]);
        Click(fields.Children.OfType<Button>().Single(b=>b.Content as string=="Customize Phone"));
        Check(selected.Rules.ContainsKey("Phone"),"Device rule button");
        var inspector=Field<ScrollViewer>("right");
        dock.UpdateLayout();
        dock.Measure(new Size(940,665));dock.Arrange(new Rect(0,0,940,665));dock.UpdateLayout();
        dock.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
        Shot(dock,940,665,"workspace.png");
        Check(inspector.ExtentHeight>=fields.ActualHeight && inspector.ComputedVerticalScrollBarVisibility==Visibility.Visible,"All inspector controls reachable");
        Shot(OptionsTray((WrapPanel)dock.Children[1]),250,354,"options.png");
        var shelf=(WrapPanel)((Button)Field<WrapPanel>("insertTools").Children[0]).Tag;
        Shot(shelf,266,195,"insertion.png");
        foreach(var tray in new[]{shelf,OptionsTray((WrapPanel)dock.Children[1])}){
            var home=(DockPanel)tray.Parent;
            for(int n=0;n<2;n++){
                Click((Button)home.Children[0]);
                var floating=Field<List<Window>>("palettes").Single();
                Check(tray.Parent==floating.Content,"Detached palette");
                if(tray==shelf){
                    Call("PreviewMode",true);Check(!shelf.IsEnabled,"Detached palette honours preview");
                    Call("PreviewMode",false);Check(shelf.IsEnabled,"Detached palette re-enabled");
                }
                floating.Close();
                Check(tray.Parent==home && Field<List<Window>>("palettes").Count==0,"Palette returned to flyout");
            }
        }
        Call("Load",path);canvas.Preview=new();canvas.Compose();
        Call("Review");Shot(dock,820,610,"compact-ui.png");
        var old=CombatLayout.Open(path);old.Version=4;old.Upgrade(restored);
        Check(old.Version==5 && old.Nodes.Count==restored.Nodes.Count,"Upgrade v4 once");
        var small=new CombatLayout{Format=old.Format,Version=5,Screen=old.Screen,Nodes=[new LayoutPart()],Images=[]};
        for(int i=0;i<10;i++)safety.Write(small,"Test layout.json");
        Check(safety.Files().Length==8 && safety.Files().All(f=>LayoutRecovery.Label(f)=="Test layout"),"Retention");
        Console.WriteLine("Workspace, validation, four devices, states, scrolling text, undo, autosave and recovery passed.");
    }
}
