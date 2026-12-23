using IRLMMO.Visuals;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

internal sealed class ActorBook
{
    readonly string assets,desktop;
    readonly Dictionary<string,JsonObject> entries,spine;
    internal readonly string FileName;
    internal IEnumerable<string> Keys(bool pet)=>entries.Where(p=>(p.Value["actorKind"]?.ToString()=="companion")==pet).Select(p=>p.Key).Order();
    internal JsonObject Get(string key)=>entries[key];
    internal string[] Clips(string key)=>Definition(key).Row["animations"]!.AsObject().Select(k=>k.Key).ToArray();
    internal ActorBook(string android){
        assets=Path.Combine(android,"app","src","main","assets");
        desktop=Path.GetFullPath(Path.Combine(android,"..","IRLMMO.Desktop","Client","Content"));
        FileName=Path.Combine(assets,"creatures","creature_visual_catalog.json");
        Dictionary<string,JsonObject> Read(string path)=>MaterialSwap.Expand(JsonNode.Parse(File.ReadAllText(path))!.AsObject())["entries"]!.AsArray()
            .OfType<JsonObject>().ToDictionary(o=>o["visualAssetKey"]!.ToString());
        entries=Read(FileName);
        var baked=Path.Combine(desktop,"creature-spine-frames","index.json");
        spine=File.Exists(baked)?Read(baked):new();
    }
    (JsonObject Row,string Root) Definition(string key){
        var row=Get(key);
        if(row["renderer"]?.ToString()!="spine")return(row,assets);
        if(spine.TryGetValue(row["variantOf"]?.ToString()??key,out var animation))return(animation,desktop);
        throw new IOException("Sync the Desktop preview assets to animate this Spine pet.");
    }
    internal Flipbook Open(string key,string clip,MaterialSwap[]? palette=null){
        var (row,root)=Definition(key);
        var animations=row["animations"]!.AsObject();
        var data=animations[clip]??animations["idle"]??animations.First().Value!;
        var path=Path.GetFullPath(Path.Combine(root,row["assetRoot"]!.ToString(),data["asset"]!.ToString()));
        if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Invalid frame path.");
        using var file=File.OpenRead(path);
        var image=BitmapDecoder.Create(file,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
        image.Freeze();
        return new(image,data.Deserialize<AnimationSheet>(JsonSerializerOptions.Web)!,palette??MaterialSwap.Parse(entries[key]["materials"]));
    }
}

internal sealed class Flipbook
{
    readonly BitmapSource sheet;
    readonly MaterialSwap[] rules;
    readonly int w,h,cols;
    internal readonly int Count,Duration;
    internal Flipbook(BitmapSource image,AnimationSheet data,MaterialSwap[] palette){
        sheet=image;rules=palette;
        w=data.FrameWidth;h=data.FrameHeight;cols=data.Columns;
        Count=data.FrameCount;Duration=Math.Max(1,data.DurationMs);
        if(w<=0 || h<=0 || cols<=0 || Count<=0 || (long)w*cols>sheet.PixelWidth ||
           ((Count-1)/cols+1L)*h>sheet.PixelHeight)throw new InvalidDataException("Invalid animation sheet dimensions.");
    }
    readonly Dictionary<int,BitmapSource> cache=new();
    internal BitmapSource At(long time){
        int n=(int)(time%Duration*Count/Duration);
        if(!cache.TryGetValue(n,out var value)){
            var crop=new CroppedBitmap(sheet,new Int32Rect(n%cols*w,n/cols*h,w,h));crop.Freeze();
            if(cache.Count>=32)cache.Clear();
            cache[n]=value=MaterialSwap.Apply(crop,rules);
        }
        return value;
    }
}

internal sealed class WorkshopActor:FrameworkElement
{
    DispatcherTimer? clock;
    internal Flipbook? Frames;
    internal ActorPainter? Ink;
    internal double Scale=1,Foot=.88;
    internal long Time;
    internal bool Reduced,Off,Mirror;
    internal void ClearPreview(){
        clock?.Stop();Frames=null;Ink=null;Scale=1;Time=0;InvalidateVisual();
    }
    internal void Play(AuditVisual visual,string pose){
        ClearPreview();
        if(visual.Sheet(pose) is not {} sheet)return;
        Frames=new Flipbook(sheet,visual.Animations[pose],visual.Materials??[]);
        Scale=visual.SizePercent*.01;
        Ink=ActorEffect.Read(visual.ActorEffect) is {} fx?new ActorPainter(fx):null;
        if(clock==null){
            clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(42)};
            clock.Tick+=(_,_)=>{Time+=42;InvalidateVisual();};
            IsVisibleChanged+=(_,_)=>clock.IsEnabled=IsVisible && Frames!=null;
            Unloaded+=(_,_)=>clock.Stop();
            Loaded+=(_,_)=>clock.IsEnabled=IsVisible && Frames!=null;
        }
        clock.IsEnabled=IsVisible && IsLoaded;
    }
    protected override void OnRender(DrawingContext dc){
        if(Frames==null || ActualWidth<1 || ActualHeight<1)return;
        var image=Frames.At(Time);
        double fit=Math.Min(ActualWidth/image.PixelWidth,ActualHeight/image.PixelHeight)*Scale;
        double width=image.PixelWidth*fit,height=image.PixelHeight*fit;
        var box=new Rect((ActualWidth-width)/2,(ActualHeight-height)*Foot,width,height);
        if(Mirror)dc.PushTransform(new ScaleTransform(-1,1,ActualWidth/2,0));
        if(!Off)Ink?.Layer(dc,box,Time,true,Reduced);
        dc.DrawImage(image,box);
        if(!Off)Ink?.Layer(dc,box,Time,false,Reduced);
        if(Mirror)dc.Pop();
    }
}

internal sealed class VariationWindow:Window
{
    internal string Saved="";
    internal VariationWindow(string android,string key){
        var book=new ActorBook(android);
        var edit=new CreatureEffectEdit(book.FileName,key);
        var row=book.Get(key);
        var palette=MaterialSwap.Parse(row["materials"]);
        string prefix=key.Split('.')[0]+".custom.";
        Title="New creature variation";Width=975;Height=805;MinWidth=760;MinHeight=600;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new DockPanel();Content=new Border{Padding=new Thickness(16),Background=new SolidColorBrush(Color.FromRgb(240,244,249)),Child=root};
        var right=new StackPanel();
        var scroll=new ScrollViewer{Content=right,Width=360,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        DockPanel.SetDock(scroll,System.Windows.Controls.Dock.Right);root.Children.Add(scroll);
        var left=new DockPanel{Margin=new Thickness(0,0,12,0)};root.Children.Add(left);
        void Dock(FrameworkElement node,Dock side=System.Windows.Controls.Dock.Top){
            node.Margin=new Thickness(0,3,0,3);
            DockPanel.SetDock(node,side);left.Children.Add(node);
        }
        Dock(new TextBlock{Text="Duplicate   /   "+key,FontSize=19,FontWeight=FontWeights.SemiBold});
        var name=new TextBox{Text=row["displayName"]+" variation",MaxLength=64,Padding=new Thickness(6)};
        var id=new TextBox{MaxLength=48,Padding=new Thickness(6)};
        Dock(name);Dock(new TextBlock{Text="Unique visual key   /   "+prefix+" followed by the ID below"});Dock(id);
        var clip=new ComboBox{ItemsSource=book.Clips(key),SelectedItem="idle",Padding=new Thickness(5)};
        if(clip.SelectedIndex<0)clip.SelectedIndex=0;
        Dock(clip);
        var actor=new WorkshopActor{Foot=.5};
        var status=new TextBlock{Text="Creates a new visual and PNG exports. The original stays unchanged.",TextWrapping=TextWrapping.Wrap};
        var size=new Slider{Minimum=50,Maximum=175,Value=row["sizePercent"]?.GetValue<int>()??100,IsSnapToTickEnabled=true};
        var scaleText=new TextBlock();
        Dock(status,System.Windows.Controls.Dock.Bottom);
        var bar=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};Dock(bar,System.Windows.Controls.Dock.Bottom);
        Dock(size,System.Windows.Controls.Dock.Bottom);Dock(scaleText,System.Windows.Controls.Dock.Bottom);
        left.Children.Add(new Border{Background=new SolidColorBrush(Color.FromRgb(21,35,54)),CornerRadius=new CornerRadius(9),Child=actor,ClipToBounds=true});
        void Resize(){actor.Scale=size.Value/180;scaleText.Text=$"Size   {size.Value:0}%";actor.InvalidateVisual();}
        Resize();size.ValueChanged+=(_,_)=>Resize();
        var effects=new EffectControls(false);
        var presets=new GearPresets(GearPresets.Location);
        var library=SeasonalLibrary.ForActors(presets);
        var choices=new ComboBox{ItemsSource=library.Keys,Padding=new Thickness(6)};
        var presetName=new TextBox{ToolTip="Preset name",MaxLength=48,Padding=new Thickness(4)};
        var savePreset=new Button{Content="Save effect preset",Padding=new Thickness(5)};
        foreach(var c in new UIElement[]{new TextBlock{Text="Effect library",FontSize=16},choices,presetName,savePreset,effects})right.Children.Add(c);
        void Changed(ActorEffect? fx){actor.Ink=fx==null?null:new(fx);actor.InvalidateVisual();}
        choices.SelectionChanged+=(_,_)=>{if(choices.SelectedItem is string k){effects.Set(library[k]);Changed(effects.Value);}};
        savePreset.Click+=(_,_)=>{
            try{
                if(!effects.Valid || effects.Value==null)throw new InvalidDataException("Choose an effect first.");
                presets.Change(presetName.Text.Trim(),EquipmentProfile.Plain with{Effect=effects.Value});
                library=SeasonalLibrary.ForActors(presets);choices.ItemsSource=library.Keys;choices.SelectedItem=presetName.Text.Trim();
            }catch(Exception ex){status.Text=ex.Message;}
        };
        effects.Edited+=Changed;effects.Set(edit.Current);Changed(effects.Value);
        effects.DragOn(actor,()=>Math.Min(actor.ActualWidth,actor.ActualHeight)*actor.Scale/200,()=>false);
        void LoadClip(){actor.Frames=book.Open(key,(string)clip.SelectedItem,palette);actor.InvalidateVisual();}
        LoadClip();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(42)};
        clip.SelectionChanged+=(_,_)=>{
            try{LoadClip();actor.Time=0;timer.Start();}
            catch(Exception ex){status.Text=ex.Message;}
        };
        timer.Tick+=(_,_)=>{actor.Time+=42;actor.InvalidateVisual();};
        Loaded+=(_,_)=>timer.Start();Closed+=(_,_)=>timer.Stop();
        Button Add(string text,Action action){
            var b=new Button{Content=text,Padding=new Thickness(4,7,4,7),Margin=new Thickness(2)};
            b.Click+=(_,_)=>{try{action();}catch(Exception ex){status.Text=ex.Message;}};
            bar.Children.Add(b);return b;
        }
        Add("Material colours",()=>{
            var win=new MaterialsWindow(book.Open(key,(string)clip.SelectedItem,[]).At(actor.Time),palette){Owner=this};
            if(win.ShowDialog()==true){palette=win.Result;LoadClip();}
        });
        var pause=Add("Pause / play",()=>timer.IsEnabled=!timer.IsEnabled);
        Add("Save variation",()=>{
            if(!effects.Valid)throw new InvalidDataException("Check the effect colours.");
            var suffix=id.Text.Trim();
            if(!System.Text.RegularExpressions.Regex.IsMatch(suffix,"^[a-z0-9_]{1,48}$"))throw new InvalidDataException("Enter a lowercase ID using letters, digits and underscores.");
            var folder=Path.GetFullPath(Path.Combine(android,"..","IRLMMO.GameEditor","GeneratedArt"));
            var stem=Path.Combine(folder,prefix+suffix);
            if(MessageBox.Show(this,"Add "+prefix+suffix+" to the local catalogue and export a portrait and icon?","Create variation",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            Directory.CreateDirectory(folder);
            var idle=book.Open(key,"idle",palette).At(0);
            var created=new List<string>();
            try{
                foreach(int pixels in new[]{128,256}){
                    var file=stem+(pixels==128?"-icon.png":"-portrait.png");
                    ArtFile.Write(ArtFile.Icon(idle,pixels),file);created.Add(file);
                }
                edit.Duplicate(suffix,name.Text,palette,(int)size.Value,effects.Value);
            }catch{foreach(var file in created)File.Delete(file);throw;}
            Saved="Created "+prefix+suffix+". Art in "+folder+". Sync and rebuild both clients.";
            DialogResult=true;
        });
    }
}
