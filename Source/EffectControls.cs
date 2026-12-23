using IRLMMO.Visuals;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public sealed class EffectControls : StackPanel
{
    internal readonly ComboBox Kind=new(){Margin=new Thickness(2,4,2,4),Padding=new Thickness(6)};
    internal readonly TextBox Hex=new(){Width=95,Padding=new Thickness(6),Margin=new Thickness(2),MaxLength=7};
    internal readonly CheckBox Behind=new(){Content="Draw behind the character",Margin=new Thickness(4,10,0,6)};
    readonly Border swatch=new(){Width=27,Height=25,Margin=new Thickness(4),BorderBrush=Brushes.Silver,BorderThickness=new Thickness(1)};
    readonly StackPanel settings=new();
    readonly Slider x,y,size,speed,opacity,density;
    internal readonly Slider Rotation,FireLength;
    internal bool Weapon;
    readonly EffectControls? second;
    readonly Slider curve,spread,lifetime;
    readonly CheckBox cycle=new(){Content="Cycle to a second colour",Margin=new Thickness(5)};
    readonly ColourPicker targetPicker=new();
    string targetHex="#FFFFFF";
    readonly CheckBox attack=new(){Content="Only during attacks",Margin=new Thickness(5)};
    readonly CheckBox core=new(){Content="Custom highlight colour",Margin=new Thickness(5)};
    readonly ColourPicker highlight=new();
    string highlightHex="#FFFFFF";
    internal readonly ColourPicker Picker=new();
    readonly Dictionary<Slider,(TextBlock Text,string Title,string Unit)> sliders=new();
    bool loading;
    internal event Action<ActorEffect?>? Edited;
    internal event Action<bool>? Validation;
    internal ActorEffect? Value {get;private set;}
    internal bool Valid=>Kind.SelectedIndex==0 || ReadColor()!=null && second?.Valid!=false;
    internal static readonly Dictionary<string,string> Defaults=new(){
        ["fire"]="#FF591C",["frost"]="#7EEBFF",["lightning"]="#8569FF",["smoke"]="#9DA9BD",
        ["sparkles"]="#FFD759",["glow"]="#66FFD7",["trail"]="#FF7560",["orbit"]="#CFA2FF",["snow"]="#EEFFFF",["hearts"]="#FF466B",["leaves"]="#DE8839",["bats"]="#34264C",["bubbles"]="#67DAFF",
        ["butterflies"]="#FEBB65",["heartorbit"]="#F25582",["swirl"]="#EB2958",["lights"]="#FF324D",["rainbow"]="#FF7759"
    };
    public EffectControls():this(true){}
    internal EffectControls(bool equipment,bool first=true)
    {
        Margin=new Thickness(6);
        Kind.Items.Add("None");
        foreach(var k in ActorEffect.Kinds.Where(k=>equipment || k!="trail"))
            Kind.Items.Add(char.ToUpperInvariant(k[0])+k[1..]);
        Children.Add(Kind);Children.Add(settings);
        var colors=new DockPanel();
        DockPanel.SetDock(Hex,Dock.Right);colors.Children.Add(Hex);
        DockPanel.SetDock(swatch,Dock.Right);colors.Children.Add(swatch);
        colors.Children.Add(new TextBlock{Text="Effect colour",VerticalAlignment=VerticalAlignment.Center});
        settings.Children.Add(colors);
        settings.Children.Add(Picker);
        Picker.Picked+=hex=>Hex.Text=hex;
        var palette=new UniformGrid{Rows=1};
        foreach(string c in new[]{"#FFFFFF","#FF4433","#FF921C","#FFE85C","#66EF92","#61EEFF","#668BFF","#B071FF","#FF69C4","#8292AF"}){
            var b=new Button{Background=Paint(c),Height=23,Padding=new Thickness(0),Margin=new Thickness(2),ToolTip=c};
            b.Click+=(_,_)=>Hex.Text=c;palette.Children.Add(b);
        }
        settings.Children.Add(palette);
        var grid=new UniformGrid{Columns=2,Margin=new Thickness(0,7,0,0)};
        settings.Children.Add(grid);
        Slider Add(string label,int min,int max,string unit="")
        {
            var panel=new StackPanel{Margin=new Thickness(3,4,5,3)};
            var text=new TextBlock{FontSize=13};
            var slider=new Slider{Minimum=min,Maximum=max,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(0,5,0,3)};
            sliders.Add(slider,(text,label,unit));
            slider.ValueChanged+=(_,_)=>Update();
            panel.Children.Add(text);panel.Children.Add(slider);grid.Children.Add(panel);
            return slider;
        }
        x=Add("Across",-140,140);y=Add("Up",-140,140);
        Rotation=Add("Rotation",-180,180,"°");
        Rotation.ToolTip="Clockwise in the original facing. Arrow keys adjust by one degree.";
        FireLength=Add("Fire length",10,200,"%");
        curve=Add("Fire curve",-100,100,"%");
        FireLength.ToolTip="Shorten the burning edge independently of flame height.";
        size=Add("Size",25,250,"%");speed=Add("Speed",25,250,"%");
        opacity=Add("Opacity",5,100,"%");density=Add("Density",1,18);
        spread=Add("Spread",10,300,"%");lifetime=Add("Lifetime",25,400,"%");
        settings.Children.Add(Behind);
        settings.Children.Add(cycle);settings.Children.Add(targetPicker);
        targetPicker.Picked+=hex=>{targetHex=hex;Update();};
        cycle.Click+=(_,_)=>{targetPicker.Visibility=cycle.IsChecked==true?Visibility.Visible:Visibility.Collapsed;Update();};
        if(equipment){settings.Children.Add(attack);attack.Click+=(_,_)=>Update();}
        settings.Children.Add(core);settings.Children.Add(highlight);
        highlight.Picked+=hex=>{highlightHex=hex;Update();};
        core.Click+=(_,_)=>{highlight.Visibility=core.IsChecked==true?Visibility.Visible:Visibility.Collapsed;Update();};
        if(first){
            second=new EffectControls(equipment,false);
            second.Edited+=_=>Update();
            second.Validation+=_=>{if(!loading)Validation?.Invoke(Valid);};
            settings.Children.Add(new Expander{Header="Second effect layer",Content=second,Margin=new Thickness(1,6,0,4)});
        }
        var centre=new Button{Content="Recenter effect",Margin=new Thickness(2),Padding=new Thickness(6)};
        centre.Click+=(_,_)=>Move(0,0);
        var reset=new Button{Content="Reset angle",Margin=new Thickness(2),Padding=new Thickness(6)};
        reset.Click+=(_,_)=>Rotation.Value=0;
        var actions=new UniformGrid{Columns=2};
        actions.Children.Add(centre);actions.Children.Add(reset);settings.Children.Add(actions);
        settings.Children.Add(new TextBlock{Text=equipment?
            "Drag on the animated variation to move the effect. For trails, try Attack1 or Walk.":
            "Drag anywhere on the preview to reposition the effect. Its centre follows the actor.",
            TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray,Margin=new Thickness(3,7,0,0),FontSize=13});
        Kind.SelectionChanged+=(_,_)=>{
            if(loading)return;
            if(Kind.SelectedIndex<=0)Set(null);
            else {
                var name=Kind.SelectedItem!.ToString()!.ToLowerInvariant();
                Set((Value??new ActorEffect(name,Defaults[name],0,0,100,100,95,12,false)) with{Kind=name,Color=Defaults[name]});
            }
            Edited?.Invoke(Value);
        };
        Hex.TextChanged+=(_,_)=>Update();
        Behind.Click+=(_,_)=>Update();
        Set(null);
    }
    string? ReadColor(){
        string c=Hex.Text.Trim().TrimStart('#');
        return c.Length==6 && c.All(Uri.IsHexDigit)?"#"+c.ToUpperInvariant():null;
    }
    static Brush Paint(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    internal void Set(ActorEffect? p)
    {
        if(p!=null && (!Weapon || p.Kind!="fire"))p=p with{FireLength=null};
        loading=true;Value=p;
        spread.Value=p?.Spread??100;lifetime.Value=p?.Lifetime??100;
        cycle.IsChecked=p?.EndColor!=null;
        targetPicker.SetColour(targetHex=p?.EndColor??"#FFFFFF");
        targetPicker.Visibility=cycle.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        if(second!=null){second.Weapon=Weapon;second.Set(p?.Second);}
        attack.IsChecked=p?.AttackOnly==true;
        core.Visibility=p?.Kind is "lightning" or "fire" or "sparkles" or "trail" or "bubbles" or "swirl" or "butterflies"?Visibility.Visible:Visibility.Collapsed;
        core.IsChecked=p?.CoreColor!=null && core.Visibility==Visibility.Visible;
        highlightHex=p?.CoreColor??(p?.Kind=="fire"?"#FFEF98":"#FFFFFF");
        highlight.SetColour(highlightHex);
        highlight.Visibility=core.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        curve.Value=p?.Curve??0;
        ((FrameworkElement)curve.Parent).Visibility=Weapon && p?.Kind=="fire"?Visibility.Visible:Visibility.Collapsed;
        Rotation.Value=p?.Rotation??0;
        FireLength.Value=p?.FireLength??100;
        ((FrameworkElement)FireLength.Parent).Visibility=Weapon && p?.Kind=="fire"?Visibility.Visible:Visibility.Collapsed;
        if(p==null)Kind.SelectedIndex=0;
        // Standalone actors omit weapon trails from the list.
        if(p!=null)Kind.SelectedItem=char.ToUpperInvariant(p.Kind[0])+p.Kind[1..];
        settings.IsEnabled=p!=null;
        settings.Opacity=p==null?.52:1;
        if(p!=null){
            Hex.Text=p.Color;x.Value=p.X;y.Value=p.Y;size.Value=p.Size;speed.Value=p.Speed;
            opacity.Value=p.Opacity;density.Value=p.Density;Behind.IsChecked=p.Behind;
        }
        loading=false;Update(false);
    }
    void Update(bool notify=true)
    {
        if(loading)return;
        foreach(var (slider,label) in sliders)label.Text.Text=$"{label.Title}   {slider.Value:0}{label.Unit}";
        Hex.BorderBrush=Valid?Brushes.SlateGray:Brushes.Firebrick;
        Validation?.Invoke(Valid);
        if(!Valid || Value==null)return;
        var color=ReadColor()!;
        Picker.SetColour(color);
        swatch.Background=Paint(color);
        Value=Value with{EndColor=cycle.IsChecked==true?targetHex:null,
            Spread=spread.Value==100?null:(int)spread.Value,Lifetime=lifetime.Value==100?null:(int)lifetime.Value,CoreColor=core.IsChecked==true?highlightHex:null,AttackOnly=attack.IsChecked==true,
            Second=second?.Value,Curve=Weapon && Value.Kind=="fire"?(int)curve.Value:0,Color=color,X=(int)x.Value,Y=(int)y.Value,Size=(int)size.Value,Speed=(int)speed.Value,
            Rotation=(int)Rotation.Value,FireLength=Weapon && Value.Kind=="fire" && FireLength.Value!=100?(int)FireLength.Value:null,
            Opacity=(int)opacity.Value,Density=(int)density.Value,Behind=Behind.IsChecked==true};
        if(notify)Edited?.Invoke(Value);
    }
    internal void Align(double left,double up,double degrees,double length,double bend){
        if(Value==null)return;
        Set(Value with{X=(int)Math.Clamp(Math.Round(left),-140,140),Y=(int)Math.Clamp(Math.Round(up),-140,140),
            Rotation=(int)Math.Round(Math.IEEERemainder(degrees,360)),FireLength=(int)Math.Clamp(Math.Round(length),10,200),
            Curve=(int)Math.Clamp(Math.Round(bend),-100,100)});
        Edited?.Invoke(Value);
    }
    internal void Move(double horizontal,double vertical)
    {
        loading=true;
        x.Value=Math.Clamp(Math.Round(horizontal),-140,140);
        y.Value=Math.Clamp(Math.Round(vertical),-140,140);
        loading=false;Update();
    }
    internal void DragOn(FrameworkElement stage,Func<double> pixelsPerUnit,Func<bool> mirrored)
    {
        Point start=default;
        int left=0,up=0;
        stage.MouseLeftButtonDown+=(_,e)=>{
            if(Value==null || pixelsPerUnit()<=0)return;
            left=Value.X;up=Value.Y;start=e.GetPosition(stage);stage.CaptureMouse();e.Handled=true;
        };
        stage.MouseMove+=(_,e)=>{
            if(!stage.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed)return;
            double scale=pixelsPerUnit();if(scale<=0)return;
            var delta=e.GetPosition(stage)-start;
            Move(left+(mirrored()?-1:1)*delta.X/scale,up-delta.Y/scale);
        };
        stage.MouseLeftButtonUp+=(_,_)=>{if(stage.IsMouseCaptured)stage.ReleaseMouseCapture();};
    }
}
