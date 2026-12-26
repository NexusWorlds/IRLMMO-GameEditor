using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    internal static void CheckReleaseRadial(string path)=>RadialMenuDesigner.Load(path);
    private sealed class RadialMenuDesigner
    {
        private const string FileName="RadialMenu.editor.json";
        private readonly MainWindow owner;
        internal readonly DockPanel View=new(){Margin=new(6),Background=WebsiteTheme.Card};
        private readonly StackPanel inspector=new(){Margin=new(10)};
        private readonly StackPanel artwork=new(){Margin=new(10)};
        private readonly TabControl inspectorTabs=new();
        private readonly TextBlock status=new(){Margin=new(8,4,8,5),TextWrapping=TextWrapping.Wrap};
        private readonly RadialPreview preview;
        private readonly ComboBox actionBox=new(){Margin=new(0,3,0,5)};
        private readonly WrapPanel iconGrid=new();
        private JsonObject document;
        private bool refreshing;
        private readonly string savedPath=Path.Combine(AppContext.BaseDirectory,FileName);
        private static readonly (string Key,string Label,double Low,double High,double Default)[] Sizes=[
            ("preferredOuterRadius","Outer radius",100,200,140),("minimumOuterRadius","Compact radius",76,180,108),
            ("innerRadius","Centre opening",40,90,62),("safeMargin","Viewport safety margin",0,30,10),
            ("gapDegrees","Segment gap (degrees)",0,8,2.5),("rimWidth","Bronze rim thickness",.5,4,2),
            ("iconSize","Action icon diameter",14,52,32),("labelSize","Label font size",8,16,11),
            ("labelWidth","Maximum label width",36,110,76),("iconLabelGap","Icon / label spacing",0,10,3)];
        private static readonly (string Key,string Label)[] Colors=[
            ("outer","Panel outer"),("inner","Panel inner"),("alternateOuter","Alternate outer"),("alternateInner","Alternate inner"),
            ("edge","Bronze edge"),("highlight","Bevel / pressed edge"),("shadow","Recess / shadow"),
            ("pressedOuter","Pressed outer"),("pressedInner","Pressed inner"),("disabledOuter","Disabled outer"),
            ("disabledInner","Disabled inner"),("disabledEdge","Disabled edge"),("label","Action text"),("disabledLabel","Disabled text"),("iconPlate","Icon medallion")];
        private static readonly (string Name, RadialSample[] Actions)[] Samples=[
            ("NPC",[new("talk","Talk"),new("inspect","Inspect"),new("close","Close")]),
            ("Nearby player",[new("inspect","Inspect"),new("social","Social"),new("class_support","Class Support"),new("visit_home","Visit Home",false),new("trade","Trade"),new("party_invite","Invite to Party"),new("guild_invite","Invite to Guild",false),new("close","Close")]),
            ("Mercenary",[new("contract","Contract"),new("close","Close")]),
            ("Enemy",[new("engage","Engage"),new("inspect","Inspect"),new("close","Close")]),
            ("Resource",[new("gather","Gather"),new("details","Details"),new("close","Close")]),
            ("Companion",[new("hunter_tend_companion","Tend Companion"),new("hunter_switch_companion","Switch Companion"),new("class_companion_rename","Rename"),new("hunter_revive_companion","Revive Companion",false),new("close","Close")]),
            ("Local player",[new("character","Character"),new("support","Support"),new("admin","Admin"),new("close","Close")]),
            ("Staff actions",[new("tank","Summon Tank"),new("healer","Summon Healer"),new("dps","Summon DPS"),new("support","Summon Support"),new("world_buffs","World Buffs"),new("disable_staff","Disable Admin This Session"),new("dismiss_all","Dismiss All",false),new("back","Back")]),
            ("Class support",[new("priest_mend","Mend"),new("priest_blessing_of_resolve","Blessing of Resolve"),new("priest_revive","Revive",false),new("back","Back")]),
            ("Single action",[new("return_to_life","Return to Life")]),
            ("Crowded stress test",[new("inspect","Inspect"),new("social","Social"),new("visit_home","Visit Home"),new("trade","Trade"),new("party_invite","Invite to Party"),new("guild_invite","Invite to Guild"),new("priest_revive","Offer Revival",false),new("support","Support"),new("contract","Contract"),new("back","Back"),new("world_buffs","World Buffs"),new("close","Close")])
        ];
        internal RadialMenuDesigner(MainWindow owner)
        {
            this.owner=owner;
            var queued=Path.Combine(owner.LayoutFolder,FileName);
            document=Load(File.Exists(queued)?queued:savedPath); staged=document.ToJsonString();
            preview=new RadialPreview(()=>document);
            try { if(owner.avatarDirectory is { } folder)preview.Actor=AvatarPreview.Load(folder).Render(new Appearance()); } catch { }
            preview.Selected+=id=>{actionBox.SelectedItem=id;inspectorTabs.SelectedIndex=1;UpdateStatus();};
            var tools=new WrapPanel{Margin=new(4)};
            var screens=new ComboBox{ItemsSource=UiScreenNames,SelectedIndex=UiScreenNames.Length-1,Width=230,Margin=new(3),Padding=new(5)};
            screens.SelectionChanged+=(_,_)=>{if(screens.SelectedIndex>=0 && screens.SelectedIndex!=UiScreenNames.Length-1){var index=screens.SelectedIndex;screens.SelectedIndex=UiScreenNames.Length-1;owner.SwitchUi(index);}};
            tools.Children.Add(screens);
            tools.Children.Add(Button("Save","Save the current radial layout in the editor.",()=>{Save(savedPath);owner.OfferLayout(savedPath);status.Text="Saved "+savedPath;}));
            tools.Children.Add(Button("Import layout","Import an exported radial theme.",()=>{var dlg=new OpenFileDialog{Filter="Radial menu JSON|*.json"};if(dlg.ShowDialog()==true){document=Load(dlg.FileName);Rebuild();}}));
            tools.Children.Add(Button("Export Android layout","Export the exact JSON asset used by Android.",()=>{var dlg=new SaveFileDialog{FileName=FileName,Filter="Radial menu JSON|*.json"};if(owner.avatarDirectory is { } dir){var ui=Path.Combine(dir,"..","..","ui");if(Directory.Exists(ui))dlg.InitialDirectory=Path.GetFullPath(ui);}if(dlg.ShowDialog()==true){Save(dlg.FileName);owner.OfferLayout(dlg.FileName);status.Text="Saved. Open Release Centre to review the exported radial menu.";}}));
            DockPanel.SetDock(tools,Dock.Top);View.Children.Add(tools);
            DockPanel.SetDock(status,Dock.Bottom);View.Children.Add(status);
            var host=new Grid();host.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});host.ColumnDefinitions.Add(new(){Width=new GridLength(360)});
            inspectorTabs.Items.Add(new TabItem{Header="Ring & materials",Content=new ScrollViewer{Content=inspector,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});inspectorTabs.Items.Add(new TabItem{Header="Action artwork",Content=new ScrollViewer{Content=artwork,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});Grid.SetColumn(inspectorTabs,1);host.Children.Add(inspectorTabs);
            var stage=new DockPanel{Background=new SolidColorBrush(Color.FromRgb(25,37,42)),Margin=new(2)};
            var bar=new WrapPanel{Background=WebsiteTheme.Card,Margin=new(3)};
            var scene=new ComboBox{ItemsSource=Samples.Select(s=>s.Name),SelectedIndex=1,Width=175,Margin=new(4),Padding=new(3)};
            scene.SelectionChanged+=(_,_)=>{if(scene.SelectedIndex>=0){preview.Actions=Samples[scene.SelectedIndex].Actions;preview.InvalidateVisual();}};
            var compact=new CheckBox{Content="Compact ring",Margin=new(5),VerticalAlignment=VerticalAlignment.Center,ToolTip="Preview the exact minimum radius used near viewport edges."};
            compact.Click+=(_,_)=>{preview.Compact=compact.IsChecked==true;preview.InvalidateVisual();};
            var pressed=new CheckBox{Content="Show pressed",Margin=new(5),VerticalAlignment=VerticalAlignment.Center,ToolTip="Preview the currently selected action's pressed state."};
            pressed.Click+=(_,_)=>{preview.ShowPressed=pressed.IsChecked==true;preview.InvalidateVisual();};
            bar.Children.Add(scene);bar.Children.Add(compact);bar.Children.Add(pressed);DockPanel.SetDock(bar,Dock.Top);stage.Children.Add(bar);stage.Children.Add(preview);host.Children.Add(stage);
            View.Children.Add(host);preview.Actions=Samples[1].Actions;
            actionBox.SelectionChanged+=(_,_)=>{if(!refreshing){preview.SelectedId=actionBox.SelectedItem as string;preview.InvalidateVisual();RefreshIcons();}};
            Rebuild();
        }
        private static Button Button(string text,string tooltip,Action run)
        {
            var b=new Button{Content=text,ToolTip=tooltip,Padding=new(8,5,8,5),Margin=new(3)};
            b.Click+=(_,_)=>{try{run();}catch(Exception ex){MessageBox.Show(ex.Message,"Radial menu designer",MessageBoxButton.OK,MessageBoxImage.Warning);}};
            return b;
        }
        internal static JsonObject Load(string path)
        {
            var obj=JsonNode.Parse(File.ReadAllText(path))?.AsObject()??throw new InvalidDataException("Invalid radial menu layout.");
            if(obj["schemaVersion"]?.GetValue<int>()!=1 || obj["actions"] is not JsonObject || obj["images"] is not JsonObject || obj["colors"] is not JsonObject)
                throw new InvalidDataException("Expected radial menu schema version 1 with actions, images and colours.");
            foreach(var s in Sizes)if(obj[s.Key] is null)obj[s.Key]=s.Default;
            if(obj["images"]!.AsObject().Count>128)throw new InvalidDataException("A radial menu supports up to 128 icon images.");
            return obj;
        }
        string staged="";
        public void StageChanges(string folder){
            if(staged==document.ToJsonString())return;
            var path=Path.Combine(folder,FileName);Save(path);owner.StageLayout(path);staged=document.ToJsonString();
        }
        private void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path,document.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
        }
        private static TextBlock Label(string text,bool heading=false)=>new(){Text=text,FontWeight=heading?FontWeights.Bold:FontWeights.Normal,Margin=new(0,heading?10:3,0,3),TextWrapping=TextWrapping.Wrap};
        private void Rebuild()
        {
            refreshing=true;
            inspector.Children.Clear();artwork.Children.Clear();inspector.Children.Add(Label("Ring proportions (dp)",true));
            foreach(var s in Sizes)
            {
                var row=new DockPanel();var value=new TextBlock{Width=48,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
                DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);row.Children.Add(Label(s.Label));inspector.Children.Add(row);
                var slider=new Slider{Minimum=s.Low,Maximum=s.High,Value=Num(document,s.Key,s.Default),TickFrequency=s.Key=="gapDegrees"||s.Key=="rimWidth"?.25:1,IsSnapToTickEnabled=true,Margin=new(0,0,0,5),ToolTip=s.Label};
                value.Text=slider.Value.ToString("0.##",CultureInfo.InvariantCulture);
                slider.ValueChanged+=(_,_)=>{document[s.Key]=slider.Value;value.Text=slider.Value.ToString("0.##",CultureInfo.InvariantCulture);preview.InvalidateVisual();UpdateStatus();};
                inspector.Children.Add(slider);
            }
            inspector.Children.Add(Label("Materials and states",true));
            foreach(var c in Colors)
            {
                var row=new Grid{Margin=new(0,2,0,2)};row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=new GridLength(80)});row.ColumnDefinitions.Add(new(){Width=new GridLength(30)});
                row.Children.Add(Label(c.Label));
                var tb=new TextBox{Text=document["colors"]?[c.Key]?.GetValue<string>()??"#FFFFFF",VerticalContentAlignment=VerticalAlignment.Center,ToolTip="Enter a hexadecimal colour."};Grid.SetColumn(tb,1);row.Children.Add(tb);
                var swatch=new Button{Background=new SolidColorBrush(Col(document,c.Key)),ToolTip="Choose a colour",Margin=new(3,0,0,0)};Grid.SetColumn(swatch,2);row.Children.Add(swatch);
                void Set(string hex){if(hex.Length==7 && hex[0]=='#' && int.TryParse(hex[1..],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out _)){document["colors"]![c.Key]=hex;swatch.Background=new SolidColorBrush(Col(document,c.Key));preview.InvalidateVisual();UpdateStatus();}}
                tb.TextChanged+=(_,_)=>Set(tb.Text);
                swatch.Click+=(_,_)=>{
                    var win=new Window{Title=c.Label,Owner=owner,Width=320,Height=235,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
                    var stack=new StackPanel{Margin=new(12)};var initial=Col(document,c.Key);var r=new Slider{Minimum=0,Maximum=255,Value=initial.R};var g=new Slider{Minimum=0,Maximum=255,Value=initial.G};var b=new Slider{Minimum=0,Maximum=255,Value=initial.B};var sample=new Border{Height=35,Margin=new(0,6,0,4)};
                    void Change(){sample.Background=new SolidColorBrush(Color.FromRgb((byte)r.Value,(byte)g.Value,(byte)b.Value));}
                    foreach(var item in new[]{("Red",r),("Green",g),("Blue",b)}){stack.Children.Add(Label(item.Item1));stack.Children.Add(item.Item2);item.Item2.ValueChanged+=(_,_)=>Change();}
                    stack.Children.Add(sample);stack.Children.Add(Button("Apply","Use this colour",()=>{tb.Text=$"#{(byte)r.Value:X2}{(byte)g.Value:X2}{(byte)b.Value:X2}";win.Close();}));Change();win.Content=stack;win.ShowDialog();
                };
                inspector.Children.Add(row);
            }
            artwork.Children.Add(Label("Action artwork",true));artwork.Children.Add(Label("Click a wedge in the preview or choose any action ID."));
            var keys=document["actions"]!.AsObject().Select(p=>p.Key).Concat(Samples.SelectMany(s=>s.Actions).Select(a=>a.Id)).Distinct().Order().ToArray();
            actionBox.ItemsSource=keys;actionBox.SelectedItem=preview.SelectedId??"inspect";if(actionBox.SelectedIndex<0)actionBox.SelectedIndex=0;
            artwork.Children.Add(actionBox);
            var newId=new TextBox{ToolTip="Optional ID of a future contextual action",Margin=new(0,4,0,3)};
            var idRow=new DockPanel();var addId=Button("Add ID","Register an icon mapping for another action",()=>{
                var id=newId.Text.Trim();if(id.Length==0||id.Length>100)return;
                if(document["actions"]![id] is null)document["actions"]![id]="target";
                preview.SelectedId=id;Rebuild();inspectorTabs.SelectedIndex=1;
            });DockPanel.SetDock(addId,Dock.Right);idRow.Children.Add(addId);idRow.Children.Add(newId);artwork.Children.Add(idRow);
            artwork.Children.Add(Button("Import PNG icon…","Import a transparent graphical action icon. It will be embedded in the exported layout.",()=>{
                if(actionBox.SelectedItem is not string action)return;
                var dlg=new OpenFileDialog{Filter="PNG artwork|*.png"};if(dlg.ShowDialog()!=true)return;
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(dlg.FileName);bitmap.DecodePixelWidth=96;bitmap.EndInit();
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));using var ms=new MemoryStream();enc.Save(ms);
                var key="custom_"+action;if(document["images"]!.AsObject().Count>=128 && document["images"]![key] is null)throw new InvalidOperationException("Icon library is full.");
                document["images"]![key]=Convert.ToBase64String(ms.ToArray());document["actions"]![action]=key;preview.ClearImages();RefreshIcons();preview.InvalidateVisual();
            }));
            artwork.Children.Add(iconGrid);refreshing=false;preview.SelectedId=actionBox.SelectedItem as string;RefreshIcons();preview.ClearImages();preview.InvalidateVisual();UpdateStatus();
        }
        private void RefreshIcons()
        {
            iconGrid.Children.Clear();if(actionBox.SelectedItem is not string id)return;
            string chosen=IconKey(document,id);
            foreach(var key in document["images"]!.AsObject().Select(p=>p.Key).Order())
            {
                var image=preview.Image(key);
                var b=Button("",key.Replace('_',' '),()=>{document["actions"]![id]=key;RefreshIcons();preview.InvalidateVisual();UpdateStatus();});
                b.Width=44;b.Height=44;b.Padding=new(3);b.Margin=new(2);b.Background=new SolidColorBrush(key==chosen?Color.FromRgb(184,132,72):Color.FromRgb(35,53,51));b.Content=new Image{Source=image,Stretch=Stretch.Uniform};iconGrid.Children.Add(b);
            }
        }
        private void UpdateStatus(){var (i,m,o)=Radii(document);status.Text=$"Effective ring: {o:0.#} dp outer, {m:0.#} dp compact, {i:0.#} dp centre. Selected action: {actionBox.SelectedItem}.";}
        private static double Num(JsonObject d,string k,double fallback)=>d[k]?.GetValue<double>() is double n && double.IsFinite(n)?n:fallback;
        private static Color Col(JsonObject d,string key){try{return WebsiteTheme.Radial((Color)ColorConverter.ConvertFromString(d["colors"]?[key]?.GetValue<string>()??"#FFFFFF"));}catch{return System.Windows.Media.Colors.White;}}
        private static (double Inner,double Minimum,double Outer) Radii(JsonObject d){var i=Math.Clamp(Num(d,"innerRadius",62),40,90);var m=Math.Clamp(Num(d,"minimumOuterRadius",108),i+36,180);return(i,m,Math.Clamp(Num(d,"preferredOuterRadius",140),m,200));}
        private static string IconKey(JsonObject d,string id)
        {
            if(d["actions"]?[id]?.GetValue<string>() is string key)return key;
            return id.Contains("reviv")||id.Contains("resurrect")||id.Contains("reanimate")?"plus":id.Contains("mend")||id.Contains("heal")?"heart":id.Contains("bless")||id.Contains("buff")?"star":id.Contains("cancel")||id.Contains("dismiss")?"exit":id.Contains("companion")?"pet":id.Contains("invite")||id.Contains("assist")?"flag":id.Contains("admin")||id.Contains("staff")?"gear":"target";
        }
        private sealed record RadialSample(string Id,string Label,bool Enabled=true);
        private sealed class RadialPreview(Func<JsonObject> source):FrameworkElement
        {
            internal RadialSample[] Actions=[];
            internal bool Compact,ShowPressed;
            internal string? SelectedId;
            internal ImageSource? Actor;
            internal event Action<string>? Selected;
            private readonly Dictionary<string,BitmapSource?> images=[];
            internal void ClearImages()=>images.Clear();
            internal BitmapSource? Image(string key)
            {
                if(images.TryGetValue(key,out var result))return result;
                try{var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=new MemoryStream(Convert.FromBase64String(source()["images"]![key]!.GetValue<string>()));b.EndInit();b.Freeze();return images[key]=b;}catch{return images[key]=null;}
            }
            private Point center;private double scale,inner,outer;
            private static Point Polar(double r,double angle)=>new(r*Math.Cos(angle*Math.PI/180),r*Math.Sin(angle*Math.PI/180));
            private static double Start(int count,int index)=>count==2?(index==0?90:-90):-90-180.0/count+360.0/count*index;
            private static Geometry Sector(double inner,double outer,double start,double sweep)
            {
                if(sweep>=359.999)return new CombinedGeometry(GeometryCombineMode.Exclude,new EllipseGeometry(new Point(),outer,outer),new EllipseGeometry(new Point(),inner,inner));
                var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(Polar(outer,start),true,true);c.ArcTo(Polar(outer,start+sweep),new Size(outer,outer),0,sweep>180,SweepDirection.Clockwise,true,false);c.LineTo(Polar(inner,start+sweep),true,false);c.ArcTo(Polar(inner,start),new Size(inner,inner),0,sweep>180,SweepDirection.Counterclockwise,true,false);}g.Freeze();return g;
            }
            private static SolidColorBrush Brush(JsonObject d,string key)=>new(Col(d,key));
            private static FormattedText Text(string s,double size,Brush brush)=>new(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Arial"),FontStyles.Normal,FontWeights.Bold,FontStretches.Condensed),size,brush,1);
            private static string[] Lines(string label,double font,double width)
            {
                double W(string s)=>Text(s,font,Brushes.White).Width;
                string Ell(string s){if(W(s)<=width)return s;while(s.Length>0&&W(s+".")>width)s=s[..^1];return s.TrimEnd()+".";}
                var words=label.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);if(W(label)<=width)return[label];if(words.Length<=1)return[Ell(label)];
                var split=Enumerable.Range(1,words.Length-1).MinBy(i=>{var w1=W(string.Join(" ",words.Take(i)));var w2=W(string.Join(" ",words.Skip(i)));return Math.Max(0,Math.Max(w1,w2)-width)*10+Math.Abs(w1-w2);});
                return[Ell(string.Join(" ",words.Take(split))),Ell(string.Join(" ",words.Skip(split)))];
            }
            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);var d=source();if(Actions.Length==0||ActualWidth<1||ActualHeight<1)return;
                var radii=Radii(d);inner=radii.Inner;outer=Compact?radii.Minimum:radii.Outer;
                dc.DrawRectangle(new RadialGradientBrush(Color.FromRgb(77,94,70),Color.FromRgb(29,42,37)),null,new Rect(0,0,ActualWidth,ActualHeight));
                center=new Point(ActualWidth/2,ActualHeight/2);scale=Math.Max(.25,Math.Min(1.65,Math.Min((ActualWidth-36)/(2*outer),(ActualHeight-36)/(2*outer))));
                dc.PushTransform(new TranslateTransform(center.X,center.Y));dc.PushTransform(new ScaleTransform(scale,scale));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90,34,41,30)),new Pen(new SolidColorBrush(Color.FromRgb(190,168,91)),1.4),new Point(),inner*.82,inner*.52);
                var actor=Actor??Image("person");if(actor!=null){var size=inner*1.32;var ratio=actor.Width/Math.Max(1,actor.Height);var w=ratio>1?size:size*ratio;var h=ratio>1?size/ratio:size;dc.DrawImage(actor,new Rect(-w/2,-h/2,w,h));}
                var count=Actions.Length;var sweep=360.0/count;var gap=count==1?0:Math.Min(Math.Clamp(Num(d,"gapDegrees",2.5),0,8),sweep*.15);var rim=Math.Clamp(Num(d,"rimWidth",2),.5,4);
                for(int index=0;index<count;index++)
                {
                    var a=Actions[index];var start=Start(count,index);var mid=start+sweep/2;var pressed=ShowPressed&&a.Enabled&&a.Id==SelectedId;
                    var innerCol=Col(d,!a.Enabled?"disabledInner":pressed?"pressedInner":index%2==0?"inner":"alternateInner");var outerCol=Col(d,!a.Enabled?"disabledOuter":pressed?"pressedOuter":index%2==0?"outer":"alternateOuter");
                    var edge=Brush(d,!a.Enabled?"disabledEdge":pressed?"highlight":"edge");var geo=Sector(inner,outer,start+gap/2,sweep-gap);
                    var fill=new RadialGradientBrush{MappingMode=BrushMappingMode.Absolute,Center=new Point(),GradientOrigin=new Point(),RadiusX=outer,RadiusY=outer};fill.GradientStops.Add(new(innerCol,0));fill.GradientStops.Add(new(innerCol,inner/outer));fill.GradientStops.Add(new(outerCol,.94));fill.GradientStops.Add(new(Col(d,"shadow"),1));
                    dc.DrawGeometry(fill,new Pen(Brush(d,"shadow"),rim*1.8),geo);dc.DrawGeometry(null,new Pen(edge,rim),geo);dc.PushClip(geo);
                    var bevel=Brush(d,a.Enabled?"highlight":"disabledEdge");bevel.Opacity=pressed?1:.52;dc.DrawGeometry(null,new Pen(bevel,rim*.42),geo);
                    double c=Math.Cos(mid*Math.PI/180),s=Math.Sin(mid*Math.PI/180),r=(inner+outer)/2,band=outer-inner-2*(rim+2),chord=2*r*Math.Sin(Math.Min(sweep-gap,180)*Math.PI/360);
                    var icon=Math.Min(Math.Clamp(Num(d,"iconSize",32),14,52),Math.Min(band*.53,chord*.52));var font=Math.Min(Math.Clamp(Num(d,"labelSize",11),8,16),Math.Min(band*.23,chord*.21));var width=Math.Min(Math.Clamp(Num(d,"labelWidth",76),36,110),Math.Min(chord*.84,band/Math.Max(.58,Math.Abs(c))));var spacing=Math.Clamp(Num(d,"iconLabelGap",3),0,10);
                    for(int i=0;i<30;i++)
                    {
                        var w=Math.Max(icon,width)/2;var h=(icon+spacing+font*2.2)/2;
                        var nx=Math.Max(0,Math.Abs(r*c)-w);var ny=Math.Max(0,Math.Abs(r*s)-h);
                        bool fit=Math.Sqrt(nx*nx+ny*ny)>=inner+rim+1;
                        foreach(var dx in new[]{-w,w})foreach(var dy in new[]{-h,h}){var x=r*c+dx;var y=r*s+dy;var delta=Math.Abs(((Math.Atan2(y,x)*180/Math.PI-mid+540)%360+360)%360-180);fit&=Math.Sqrt(x*x+y*y)<=outer-rim-1&&(sweep-gap>=359||delta<=(sweep-gap)/2);}
                        if(fit)break;width*=.96;icon*=.97;font*=.98;spacing*=.95;
                    }
                    var lines=Lines(a.Label,font,width);var lineHeight=font*1.1;var x0=r*c;var top=r*s-(icon+spacing+lineHeight*lines.Length)/2;var iconY=top+icon/2;
                    dc.DrawEllipse(Brush(d,"iconPlate"),new Pen(edge,.85),new Point(x0,iconY),icon*.55,icon*.55);
                    var art=Image(IconKey(d,a.Id))??Image("target");if(art!=null){var f=Math.Min(icon/art.Width,icon/art.Height)*.92;var w=art.Width*f;var h=art.Height*f;if(!a.Enabled)dc.PushOpacity(.53);dc.DrawImage(art,new Rect(x0-w/2,iconY-h/2,w,h));if(!a.Enabled)dc.Pop();}
                    for(int i=0;i<lines.Length;i++){var txt=Text(lines[i],font,Brush(d,a.Enabled?"label":"disabledLabel"));double y=top+icon+spacing+lineHeight*i+(lineHeight-txt.Height)/2;dc.DrawText(Text(lines[i],font,Brushes.Black),new Point(x0-txt.Width/2,y+1));dc.DrawText(txt,new Point(x0-txt.Width/2,y));}
                    dc.Pop();
                }
                dc.Pop();dc.Pop();
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonDown(e);if(scale<=0||Actions.Length==0)return;var p=e.GetPosition(this)-center;var r=p.Length/scale;if(r<inner||r>outer)return;var angle=Math.Atan2(p.Y,p.X)*180/Math.PI;var sweep=360.0/Actions.Length;
                for(int i=0;i<Actions.Length;i++){var delta=((angle-Start(Actions.Length,i))%360+360)%360;if(delta<sweep){SelectedId=Actions[i].Id;Selected?.Invoke(SelectedId);InvalidateVisual();e.Handled=true;break;}}
            }
        }
    }
}
