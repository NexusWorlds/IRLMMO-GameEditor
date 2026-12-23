using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    internal TextMotion Feedback=new();
    internal bool Authoring;
    internal LayoutPart? SampleLayer;
    internal string SampleState="Normal";
    internal LayerStyle? SampleStyle;
    private string? pressed;
    internal void Press(string? key){pressed=key;Compose();}
    private LayerStyle? StateStyle(LayoutPart p,string state)=>
        p==SampleLayer?SampleStyle:p.States.GetValueOrDefault(state);
    private string ResolveState(LayoutPart p,int row,Instance? parent,bool unavailable)
    {
        if(p==SampleLayer)return SampleState;
        if(Bag!=null && p.Repeat!="")return p.Repeat=="slots" && Preview.MoveSlot==row?"Selected":"Normal";
        if(parent is {State:"Pressed"})return "Pressed";
        if(p.MenuAction!=""){
            if(pressed=="menu:"+p.Id)return "Pressed";
            return OpenMenus.Contains(p.MenuTarget)?"Selected":"Normal";
        }
        if(p.Repeat!=""){
            if(pressed==p.Repeat+":"+row)return "Pressed";
            if(Fight is {} f && !(p.Repeat=="enemy"?f.Foes[row]:f.Team[row]).Alive)return "Disabled";
            return row==(p.Repeat=="party"?Fight?.Ally??-1:Fight?.Target??0)?"Selected":"Normal";
        }
        int slot=CombatBindings.Slot(p.Binding);
        if(slot>=0 && p.Binding=="action."+slot){
            if(SecondsLeft(slot)>0 && Live)return "Cooldown";
            if(unavailable || !Live)return "Disabled";
        }
        if(pressed!=null && pressed==p.Binding)return "Pressed";
        return parent?.State??"Normal";
    }
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private void ResponsiveTools(LayoutPart p)
        {
            string band=LayoutFrame.Band(canvas.Preview);
            bool local=p.Rules.ContainsKey(band);
            fields.Children.Add(Label("Responsive layout",true));
            fields.Children.Add(Label(local?band+" override · position and size":band+" · shared position and size"));
            fields.Children.Add(Btn(local?"Use shared layout":"Customize "+band,
                "Compact below 384 dp, Phone 384–599 dp, Tablet from 600 dp. Landscape takes priority. Changes can be undone.",
                ()=>Edit(()=>{if(local)p.Rules.Remove(band);else p.Rules[band]=p.BaseFrame with{};})));
            if(local)fields.Children.Add(Tick("Hide on "+band,p.Rules[band].Hide,"Hide the entire branch at this size.",b=>Edit(()=>p.Rules[band].Hide=b)));
            if(canvas.Current is {} current)
                fields.Children.Add(Options(["Set sizing rule…","Fixed size","Scale with parent","Stretch horizontally","Stretch vertically","Stretch both ways"],
                    0,"Preserve this placement. Stretch keeps the current margins as the parent changes.",i=>{
                        if(i>0)Edit(()=>p.Frame(band).ResizeRule(current.Box,current.Parent,i));
                    }));
            if(p.Rules.Count>0)fields.Children.Add(Label("Overrides · "+string.Join(", ",p.Rules.Keys)));
        }

        private CombatCanvas Proof()=>new(){Roots=layout.Nodes,Art=canvas.Art,Preview=canvas.Preview,
            Feedback=layout.Feedback,Clean=false,IsHitTestVisible=false};
        private static FrameworkElement SliderRow(string name,double value,double min,double max,double step,Action<double> changed)
        {
            var panel=new DockPanel{Margin=new(2,3,2,4)};
            var readout=Readout("",12,"#11665F",true);readout.Width=52;readout.TextAlignment=TextAlignment.Right;
            var heading=Label(name);heading.Width=93;
            DockAt(panel,heading,Dock.Left);DockAt(panel,readout,Dock.Right);
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=step,IsSnapToTickEnabled=true,Value=value,VerticalAlignment=VerticalAlignment.Center};
            readout.Text=value.ToString("0.##");
            slider.ValueChanged+=(_,_)=>{readout.Text=slider.Value.ToString("0.##");changed(slider.Value);};
            panel.Children.Add(slider);return panel;
        }
        private Window ProofWindow(string title,CombatCanvas proof,out StackPanel settings,out WrapPanel actions)
        {
            var dialog=new Window{Title=title,Owner=owner.IsLoaded?owner:null,Width=Math.Min(870,SystemParameters.WorkArea.Width),
                Height=Math.Min(740,SystemParameters.WorkArea.Height),MinWidth=610,MinHeight=420,
                Background=Brushes.White,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var root=new DockPanel();dialog.Content=root;
            var side=new DockPanel{Width=334,Margin=new(14)};
            DockAt(root,side,Dock.Right);
            actions=Row(Btn("Cancel","Discard changes.",()=>dialog.Close()),Btn("Apply","Save changes to the layout.",()=>dialog.DialogResult=true));
            actions.HorizontalAlignment=HorizontalAlignment.Right;DockAt(side,actions,Dock.Bottom);
            settings=new StackPanel();
            side.Children.Add(new ScrollViewer{Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            root.Children.Add(new Border{Background=CombatCanvas.Brush("#202C3B"),Padding=new(14),
                Child=new Viewbox{Stretch=Stretch.Uniform,Child=proof}});
            return dialog;
        }
        private void StyleStates(LayoutPart part)
        {
            var style=LayerStyle.From(part);
            var states=new Dictionary<string,LayerStyle>(part.States);
            var proof=Proof();proof.SampleLayer=part;
            var window=ProofWindow("Interaction states",proof,out var settings,out var actions);
            settings.Children.Add(Readout(part.Name,18,"#163B48",true));
            string[] modes=["Normal",..LayoutFrame.States];string selected=modes[0];
            var body=new StackPanel();
            var picker=Options(modes,0,"Each state can have a different appearance.",i=>{selected=modes[i];ShowStyle();});
            settings.Children.Add(picker);settings.Children.Add(body);
            void Redraw(){
                proof.SampleState=selected;proof.SampleStyle=states.GetValueOrDefault(selected,style);proof.Compose();
            }
            void Set(LayerStyle s){if(selected=="Normal")style=s;else states[selected]=s;Redraw();}
            void ShowStyle(){
                body.Children.Clear();Redraw();
                var current=proof.SampleStyle!;
                if(proof.ViewOf(part)==null)body.Children.Add(Label("This layer is hidden in the current scene."));
                if(selected!="Normal"){
                    body.Children.Add(Label(states.ContainsKey(selected)?"Custom appearance":"Uses the normal appearance until edited."));
                    body.Children.Add(Btn("Reset to normal","Remove this override.",()=>{states.Remove(selected);ShowStyle();}));
                }
                body.Children.Add(Label("Colours",true));
                void Swatch(string label,string color,Func<LayerStyle,string,LayerStyle> change)=>
                    body.Children.Add(Colour(label,color,v=>{Set(change(proof.SampleStyle!,v));ShowStyle();},window));
                Swatch("Fill",current.Fill,(s,v)=>s with{Fill=v});Swatch("Border",current.Stroke,(s,v)=>s with{Stroke=v});
                if(part.Kind is "Text" or "Meter")Swatch("Text or bar",current.Ink,(s,v)=>s with{Ink=v});
                body.Children.Add(SliderRow("Border",current.Line,0,Math.Max(12,current.Line),.5,n=>Set(proof.SampleStyle! with{Line=n})));
                body.Children.Add(SliderRow("Radius",current.Radius,0,Math.Max(60,current.Radius),1,n=>Set(proof.SampleStyle! with{Radius=n})));
                body.Children.Add(SliderRow("Opacity %",current.Opacity*100,0,100,1,n=>Set(proof.SampleStyle! with{Opacity=n/100})));
                body.Children.Add(Label("Use Preview or Simulate to try a press. Children follow their control’s state. Selected follows targets and open menu buttons."));
                body.Children.Add(Label("Custom states · "+(states.Count==0?"None":string.Join(", ",states.Keys))));
            }
            ShowStyle();
            if(window.ShowDialog()==true)Edit(()=>{style.Apply(part);part.States=states;});
        }
        private void TextSettings()
        {
            if(canvas.Clean){Status("Exit Preview before editing combat text.");return;}
            var proof=Proof();
            proof.Preview=proof.Preview with{State="Fighting",Animate=true};
            var draft=layout.Feedback with{};proof.Feedback=draft;proof.Compose();
            var dialog=ProofWindow("Scrolling combat text",proof,out var settings,out var actions);
            void Controls(){
                settings.Children.Clear();
                settings.Children.Add(Readout("Combat text",19,"#163B48",true));
                settings.Children.Add(Tick("Show scrolling text",draft.Enabled,"Affects animated previews and simulation.",b=>draft.Enabled=b));
                settings.Children.Add(Label("Direction and movement",true));
                settings.Children.Add(Options(TextMotion.Directions,Array.IndexOf(TextMotion.Directions,draft.Direction),"Movement relative to the actor.",i=>draft.Direction=TextMotion.Directions[i]));
                void Range(string name,int initial,int min,int max,Action<int> set)=>settings.Children.Add(SliderRow(name,initial,min,max,1,n=>set((int)n)));
                Range("X offset",draft.X,-400,400,n=>draft.X=n);Range("Y offset",draft.Y,-400,400,n=>draft.Y=n);
                Range("Travel",draft.Travel,0,400,n=>draft.Travel=n);
                settings.Children.Add(SliderRow("Speed ×",draft.Speed,.25,4,.05,n=>draft.Speed=n));
                settings.Children.Add(Label("Type size and colours",true));
                Range("Normal",draft.Size,6,80,n=>draft.Size=n);Range("Critical",draft.CriticalSize,6,100,n=>draft.CriticalSize=n);
                Button Ink(string text,string color,Action<string> set)=>Colour(text,color,v=>{set(v);Controls();},dialog);
                settings.Children.Add(Row(Ink("Damage",draft.Damage,v=>draft.Damage=v),Ink("Incoming",draft.Incoming,v=>draft.Incoming=v),
                    Ink("Critical",draft.Critical,v=>draft.Critical=v),Ink("Healing",draft.Healing,v=>draft.Healing=v),Ink("Shield / dodge",draft.Shield,v=>draft.Shield=v)));
                settings.Children.Add(Label("The sample loops on the stage. In Simulate, numbers start beside the affected actor. The stage clips text that leaves its bounds."));
            }
            actions.Children.Insert(0,Btn("Defaults","Restore the original settings.",()=>{draft=new();proof.Feedback=draft;Controls();}));
            Controls();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
            timer.Tick+=(_,_)=>{proof.Elapsed+=.033;proof.InvalidateVisual();};
            bool applied;
            try{timer.Start();applied=dialog.ShowDialog()==true;}finally{timer.Stop();}
            if(applied)Edit(()=>canvas.Feedback=layout.Feedback=draft);
        }
    }
}
