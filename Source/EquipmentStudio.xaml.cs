using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

public partial class EquipmentStudio : Window
{
    private readonly AvatarPreview art;
    private readonly AvatarLayer layer;
    private readonly string android;
    internal string? PreviewPack;
    private readonly GearPresets presets;
    private readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromMilliseconds(66)};
    private readonly Dictionary<string,EquipmentProfile> options=new(EquipmentProfile.Examples);
    private readonly string? axePreset;
    private bool BuiltIn(string name)=>SeasonalLibrary.All.ContainsKey(name) || name==axePreset || EquipmentProfile.Examples.ContainsKey(name);
    private GearMotion? player;
    private EquipmentProfile draft=EquipmentProfile.Plain;
    private bool loading=true,accent,busy,closed,flipped,paused,failed;
    internal EquipmentProfile? Selection {get;private set;}

    internal EquipmentStudio(string android,AvatarPreview art,AvatarLayer layer,string itemName,EquipmentProfile? profile,string? libraryPath=null,bool previewOnly=false)
    {
        this.android=android; this.art=art; this.layer=layer;
        presets=new(libraryPath??GearPresets.Location);
        InitializeComponent();
        InitHandles();
        Effects.Weapon=GearMotion.Wide(layer);
        if(Effects.Weapon)Zoom.Value=100;
        TintPicker.Picked+=SetColour;
        CycleTint.Click+=(_,_)=>{
            TintTarget.Visibility=CycleTint.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            draft=draft with{TintTo=CycleTint.IsChecked==true?TintTarget.Hex:null};RefreshLook();
        };
        TintTarget.Picked+=hex=>{if(!loading){draft=draft with{TintTo=hex};RefreshLook();}};
        SetZoom();
        Effects.Edited+=effect=>{
            draft=draft with{Effect=effect};
            seekPending=true;
            RefreshLook();
        };
        Effects.Validation+=_=>ValidateInput();
        Effects.DragOn(CustomStage,()=>player==null?0:
            Math.Min(After.ActualWidth/player.FrameWidth,After.ActualHeight/340)*Zoom.Value/100*340/287,()=>flipped);
        if(profile?.Effect!=null)Tabs.SelectedIndex=1;
        if(previewOnly)Confirm.Visibility=Visibility.Collapsed;
        MaxHeight=Math.Max(MinHeight,SystemParameters.WorkArea.Height);
        MaxWidth=Math.Max(MinWidth,SystemParameters.WorkArea.Width);
        Heading.Text=itemName+"   /   "+layer.Name;
        LayerName.Text=layer.Skin;
        var label=layer.Category switch {"top"=>"Sleeves","bottom"=>"Legs","helmet"=>"Rear",_=>""};
        AccentName.Text=label;
        Secondary.Visibility=label==""?Visibility.Collapsed:Visibility.Visible;
        Motion.ItemsSource=new[]{"Idle","Idle2","Walk","Run","Run_Gear","Attack1","Attack2","Attack3","Attack_Magic","Attack_Bow","Attack_Bolt","Hit","Die"};
        Motion.SelectedIndex=0;
        foreach(string hex in new[]{"#FFFFFF","#B3C5D7","#64748B","#FE6060","#FFA052","#FFE070","#76DF9A","#35D5DB","#6ABFFF","#807AFF","#DB81FF","#FF88B6"}) {
            var button=new Button{Background=Paint(hex),Width=21,Height=22,Margin=new Thickness(2),Padding=new Thickness(0),ToolTip=hex};
            button.Click+=(_,_)=>Hex.Text=hex;
            Palette.Children.Add(button);
        }
        Playback.Text="Static preview from the Android atlas";
        Message.Text=previewOnly?"Save a named preset to use on equipment. This preview changes no items.":
            "Apply updates this draft. Save the item afterwards. Inventory artwork and stats stay unchanged.";
        try { foreach(var pair in presets.Load())options.Add(pair.Key,pair.Value); }
        catch(Exception ex){Message.Text=ex.Message;saveAvailable=false;}
        foreach(var (name,effect) in SeasonalLibrary.All)options.TryAdd(name,EquipmentProfile.Plain with{Effect=effect});
        if(layer is {Key:"gearRightStyle",Style:17}){
            axePreset="Axe edge";
            while(options.Keys.Contains(axePreset,StringComparer.OrdinalIgnoreCase))axePreset+=" (sample)";
            options.Add(axePreset,EquipmentProfile.Plain with{
                Effect=new IRLMMO.Visuals.ActorEffect("fire","#FF591C",-20,-21,85,100,95,12,false,12,95)});
        }
        Library.ItemsSource=options.Keys.ToArray();
        loading=false;
        LoadProfile(profile??EquipmentProfile.Plain);
        clock.Tick+=Frame;
        Loaded+=(_,_)=>clock.Start();
        Closed+=(_,_)=>{closed=true;clock.Stop();player?.Dispose();};
    }

    static SolidColorBrush Paint(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
    void LoadProfile(EquipmentProfile value)
    {
        loading=true;
        draft=ElementChoice==null?value:EquipmentProfile.Plain with{Effect=value.Effect};
        if(!Effects.Weapon && draft.Effect?.FireLength!=null)
            draft=draft with{Effect=draft.Effect with{FireLength=null}};
        CycleTint.IsChecked=draft.TintTo!=null;
        TintTarget.SetColour(draft.TintTo??"#FFB254");
        TintTarget.Visibility=draft.TintTo==null?Visibility.Collapsed:Visibility.Visible;
        Effects.Set(draft.Effect);
        draft=draft with{Effect=Effects.Value};
        Strength.Value=value.Strength;Depth.Value=value.Pulse;Period.Value=value.PeriodMs;
        loading=false;
        ShowColour();
    }

    void ShowColour()
    {
        loading=true;
        var hex=accent?draft.Accent:draft.Color;
        var c=Paint(hex).Color;
        TintPicker.SetColour(hex);
        Hex.Text=hex;Red.Value=c.R;Green.Value=c.G;Blue.Value=c.B;
        Channel.Text=(accent?AccentName.Text:"Main")+" colour";
        Primary.FontWeight=accent?FontWeights.Normal:FontWeights.Bold;
        Secondary.FontWeight=accent?FontWeights.Bold:FontWeights.Normal;
        loading=false;
        RefreshLook();
    }
    void ValidateInput()
    {
        var c=Hex.Text.Trim().TrimStart('#');
        Confirm.IsEnabled=Effects.Valid && c.Length==6 && c.All(Uri.IsHexDigit) && (ElementChoice==null || draft.Effect!=null);
        Save.IsEnabled=Confirm.IsEnabled && saveAvailable;
    }
    void RefreshLook()
    {
        ValidateInput();
        Hex.BorderBrush=Brushes.SlateGray;
        MainSwatch.Background=Paint(draft.Color);AccentSwatch.Background=Paint(draft.Accent);
        StrengthLabel.Text=$"Tint strength    {draft.Strength}%";
        DepthLabel.Text=$"Depth    {draft.Pulse}%";
        PeriodLabel.Text=$"Cycle    {draft.PeriodMs/1000d:0.0} seconds";
        Period.IsEnabled=draft.Pulse!=0 || draft.TintTo!=null;
        Summary.Text=draft.Color+(Secondary.Visibility==Visibility.Visible?"   /   "+draft.Accent:"")+$"   ·   {draft.Strength}%";
        if(draft.Effect!=null)Summary.Text+="   ·   "+draft.Effect.Kind;
        CustomStage.Cursor=draft.Effect==null?null:System.Windows.Input.Cursors.SizeAll;
        updateBonus?.Invoke();
        Isolated.Source=art.Isolate(layer.Skin,draft);
        if(player==null)Static();else seekPending=true;
        loading=true;
        bool Matches(EquipmentProfile p)=>ElementChoice==null?p==draft:p.Effect!=null && p.Effect==draft.Effect;
        if(Library.SelectedItem is not string current || !options.TryGetValue(current,out var loaded) || !Matches(loaded))
            Library.SelectedItem=options.FirstOrDefault(k=>Matches(k.Value)).Key;
        Delete.IsEnabled=Library.SelectedItem is string name && !BuiltIn(name);
        loading=false;
    }
    private bool saveAvailable=true;
    void Static()
    {
        var look=AvatarLayer.Wear([layer]);
        Before.Source=art.Render(look);
        After.Source=art.Render(look,layer.Skin,draft);
        Before.LayoutTransform=After.LayoutTransform=new ScaleTransform(flipped?-1:1,1);
    }
    async void Frame(object? sender,EventArgs e)
    {
        if(busy || (paused && !seekPending) || closed || failed || WindowState==WindowState.Minimized)return;
        busy=true;
        try {
            player??=new GearMotion(android,layer,PreviewPack);
            var motion=Motion.SelectedItem as string??"Idle";
            seekPending=false;
            var now=Environment.TickCount64;
            if(!paused){
                movingTime=true;
                TimeBar.Value=(TimeBar.Value+Math.Min(180,now-lastTick)*(Slow.IsChecked==true?.25:1))%6000;
                movingTime=false;
            }
            lastTick=now;
            long ms=(long)TimeBar.Value;
            var before=await player.Frame(motion,flipped,null,ms);
            if(closed || motion!=Motion.SelectedItem as string)return;
            var after=await player.Frame(motion,flipped,draft.For(layer),ms);
            if(closed || motion!=Motion.SelectedItem as string)return;
            DrawHandles();
            Before.LayoutTransform=After.LayoutTransform=Transform.Identity;
            Before.Source=before;After.Source=after;
            Playback.Text=$"{(paused?"Paused":"Playing")}   {ms/1000d:0.000} s   /   {(Guide.IsChecked==true?"Drag the two ends or the gold curve point":"Windows avatar pack")}";
        } catch(Exception ex) {
            if(!closed) {
                failed=true;clock.Stop();player?.Dispose();player=null;
                Motion.IsEnabled=Play.IsEnabled=false;
                Playback.Text="Static Android preview. "+ex.Message;
                Static();
            }
        } finally { busy=false; }
    }
    void SetZoom()
    {
        var factor=Zoom.Value/100;
        Before.RenderTransform=After.RenderTransform=new ScaleTransform(factor,factor);
    }
    void Magnify(object sender,RoutedPropertyChangedEventArgs<double> e){if(!loading)SetZoom();}
    void Backdrop(object sender,RoutedEventArgs e)
    {
        OriginalStage.Background=CustomStage.Background=((CheckBox)sender).IsChecked==true?Paint("#DCE6ED"):Brushes.Transparent;
    }
    void Toggle(object sender,RoutedEventArgs e)
    {
        Pause(!paused);
    }
    void Turn(object sender,RoutedEventArgs e){flipped=!flipped;if(player==null)Static();else seekPending=true;}
    void ChoosePrimary(object sender,RoutedEventArgs e){accent=false;ShowColour();}
    void ChooseSecondary(object sender,RoutedEventArgs e){accent=true;ShowColour();}
    void HexChanged(object sender,TextChangedEventArgs e)
    {
        if(loading)return;
        var hex=Hex.Text.Trim().TrimStart('#').ToUpperInvariant();
        if(hex.Length!=6 || !hex.All(Uri.IsHexDigit)){
            Confirm.IsEnabled=Save.IsEnabled=false;Hex.BorderBrush=Brushes.Firebrick;return;
        }
        SetColour("#"+hex);
    }
    void SetColour(string hex)
    {
        draft=accent?draft with{Accent=hex}:draft with{Color=hex,Accent=draft.Accent==draft.Color?hex:draft.Accent};
        ShowColour();
    }
    void Mix(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(!loading)SetColour($"#{(int)Red.Value:X2}{(int)Green.Value:X2}{(int)Blue.Value:X2}");
    }
    void Adjust(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(loading)return;
        draft=draft with{Strength=(int)Strength.Value,Pulse=(int)Depth.Value,PeriodMs=(int)Period.Value};
        ShowColour();
    }
    void Reset(object sender,RoutedEventArgs e){accent=false;LoadProfile(EquipmentProfile.Plain);}
    void Pick(object sender,SelectionChangedEventArgs e)
    {
        if(loading || Library.SelectedItem is not string name)return;
        if(name==axePreset){
            LoadProfile(draft with{Effect=options[name].Effect});
            Tabs.SelectedIndex=1;
        } else LoadProfile(options[name]);
    }
    void Store(object sender,RoutedEventArgs e)
    {
        try {
            var name=PresetName.Text.Trim();
            if(name.Equals(axePreset,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Choose a different preset name.");
            presets.Change(name,draft);
            options.Add(name,draft);
            Library.ItemsSource=options.Where(p=>ElementChoice==null || p.Value.Effect!=null).Select(p=>p.Key).ToArray();
            Library.SelectedItem=name;
            Delete.IsEnabled=true;
            PresetName.Clear();
            Message.Text="Saved a local copy named "+name+".";
        }catch(Exception ex){Message.Text=ex.Message;}
    }
    void Remove(object sender,RoutedEventArgs e)
    {
        if(Library.SelectedItem is not string name || BuiltIn(name))return;
        if(MessageBox.Show(this,"Remove "+name+" from local presets? Items already using it stay unchanged.","Delete preset",
           MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        try {
            presets.Change(name,null);
            options.Remove(name);
            Library.ItemsSource=options.Where(p=>ElementChoice==null || p.Value.Effect!=null).Select(p=>p.Key).ToArray();
            Delete.IsEnabled=false;
            Message.Text="Removed "+name+". The working colours are still available.";
        }catch(Exception ex){Message.Text=ex.Message;}
    }
    void Accept(object sender,RoutedEventArgs e)
    {
        Selection=draft.Effect==null && draft.TintTo==null && (draft.Strength==0 || draft.Color=="#FFFFFF" &&
            (draft.Accent=="#FFFFFF" || Secondary.Visibility!=Visibility.Visible))?null:draft;
        DialogResult=true;
    }
}
