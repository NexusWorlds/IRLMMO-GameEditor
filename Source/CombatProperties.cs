using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private List<LayoutPart> Siblings(LayoutPart p)=>Parent(p)?.Children??layout.Nodes;
        private void Add(string kind,string art="",bool child=false)
        {
            var p=kind is "Pet" or "Class pet"?NewPet(kind,child):kind is "Bar" or "Button" or "Buff" or "Debuff"?CombatBindings.Create(kind,child):new LayoutPart{Name=kind=="Text"?"New label":kind=="Panel"?"New window":"New graphic",Kind=kind,
                W=child?48:kind=="Panel"?200:kind=="Text"?124:72,H=child?24:kind=="Panel"?128:kind=="Text"?32:72,
                Ax=50,Ay=50,Text=kind=="Text"?"New label":"",Art=art};
            if(kind=="Panel"){p.Fill="#DA14252D";p.Stroke="#FFDE7A";p.Line=1;p.Radius=10;}
            if(inventory && kind=="Bar"){
                bool xp=character;
                p.Name=xp?"Class experience":"Bag capacity";p.Binding=xp?"sheet.xp":"inventory.fill";p.Children.Clear();p.Ink="#DEAA46";
                if(!xp)p.Children.Add(new(){Name="Slots",Kind="Text",Binding="inventory.used",Text="{value}",Wp=100,Hp=100,Ink="#FFFFFF",Font=12});
            }
            if(inventory && kind=="Button"){
                bool bag=canvas.Preview.State=="Inventory";
                p=new LayoutPart{Name=bag?"Character Sheet":"Close",Kind="Text",Text=bag?"Character Sheet":"Close",
                    Binding=bag?"inventory.sheet":canvas.Preview.Dialog?"ui.back":"sheet.close",Ax=50,Ay=50,W=132,H=44,Fill="#3D3328",Stroke="#9F7B42",Ink="#F4E0B2",Line=1,Radius=10};
            }
            var parent=child?canvas.Selected:null;
            if(!CanInsert(parent,p))return;
            Checkpoint();
            if(guild && kind=="Button"){p.Name="Close";p.Text="×";p.Binding="guild.exit";}
            if(social && kind=="Button"){p.Name="Close";p.Text="×";p.Binding="social.exit";}
            if(npcs && kind=="Button"){p.Name="Close";p.Text="×";p.Binding="npc.exit";}
            if(crafting && kind=="Button"){p.Name=p.Text="Reset";p.Binding="craft.reset";}
            if(quests && kind=="Button"){p.Name=p.Text="Active";p.Binding="quest.tab.0";}
            if(skills && kind=="Button"){p.Name=p.Text="Abilities";p.Binding="skill.tab.1";}
            if(skills && kind=="Bar"){p.Name="Talent points spent";p.Binding="skill.spent";p.Children.Clear();}
            if(inventory && parent==null)p.When=canvas.Preview.State;
            int overlay=layout.Nodes.FindIndex(n=>n.Id==(inventory?"itemShade":"post_dim"));
            if(inventory)overlay=-1;
            if(parent!=null)parent.Children.Add(p);
            else if(overlay>=0 && !canvas.Preview.Modal)layout.Nodes.Insert(overlay,p);
            else
            {
                if(canvas.Preview.Modal)p.When=canvas.Preview.State switch {
                    "Loot roll" or "Roll result"=>"Loot","Boss victory" or "Boss party"=>"BossWin",
                    "Fight Stats"=>"Report","Dungeon complete"=>"Dungeon","Loot results"=>"LootSummary",_=>"Always"};
                layout.Nodes.Add(p);
            }
            canvas.Others.Clear();canvas.Selected=p;Refresh(true);canvas.Focus();
        }
        private LayoutPart NewPet(string kind,bool child)
        {
            bool combat=kind=="Class pet";
            var stock=CombatLayout.Open(baseline);
            var part=CombatLayout.Walk(stock.Nodes).Single(p=>p.Id==(combat?"partyClassPet":"partyCosmetic"));
            FreshIds([part]);
            if(!child){
                foreach(var node in CombatLayout.Walk([part]))node.Binding=node.Binding.Replace("party.","self.");
                part.Wp=part.Hp=0;part.W=combat?84:42;part.H=combat?104:42;part.Ax=part.Ay=50;
            }
            return part;
        }
        private void Graphic(bool catalogue,bool replace,bool child=false)
        {
            ImageSource? source;
            if(catalogue)
            {
                if(owner.GetIconCatalogue()==null)
                {
                    var folder=new OpenFolderDialog{Title="Choose IRLMMO.Android for the item icon catalogue"};
                    if(folder.ShowDialog(owner)!=true)return;
                    if(!owner.SetAndroidDirectory(folder.FolderName))throw new InvalidDataException("Choose the Android project folder.");
                }
                if(owner.PickGraphic("Combat graphic","",IconCatalogue.All) is not {} picked)return;
                source=picked.Value is PackGraphic art?ArtScan.Load(art):(picked.Value as IconAsset)?.Artwork;
            }
            else
            {
                var dlg=new OpenFileDialog{Filter="Graphics|*.png;*.jpg;*.jpeg;*.webp;*.bmp"};
                if(dlg.ShowDialog(owner)!=true)return;
                var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
                image.UriSource=new Uri(dlg.FileName);image.EndInit();source=image;
            }
            if(source is null || source.Width<=0 || source.Height<=0)throw new InvalidDataException("Cannot read the graphic.");
            double scale=Math.Min(2048/Math.Max(source.Width,source.Height),source is DrawingImage?8:1);
            int w=Math.Max(1,(int)(source.Width*scale)),h=Math.Max(1,(int)(source.Height*scale));
            var surface=new DrawingVisual();
            using(var dc=surface.RenderOpen())dc.DrawImage(source,new Rect(0,0,w,h));
            var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(surface);bitmap.Freeze();
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var bytes=new MemoryStream();encoder.Save(bytes);
            var id="graphic_"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.ToArray()));
            if(!layout.Images.ContainsKey(id))
            {
                if(layout.Images.Values.Sum(x=>x.Length)+bytes.Length*1.34>44000000 ||
                    canvas.Art.Values.Sum(x=>x.Width*x.Height)+w*h>32000000)
                    throw new InvalidDataException("Use a smaller image to keep the layout portable.");
                layout.Images[id]=Convert.ToBase64String(bytes.ToArray());canvas.Art[id]=bitmap;
            }
            if(replace && canvas.Selected is {} p){Checkpoint();p.Art=id;Refresh(false);}
            else Add("Image",id,child);
        }
        private void Edit(Action change,bool rebuild=false)
        {Checkpoint();change();Refresh(rebuild);}
        private TextBox Field(string value,string tip,Action<string> update)
        {
            var box=new TextBox{Text=value,ToolTip=tip,Margin=new(2),Padding=new(5,3,5,3)};
            bool done=false;
            void Apply()
            {
                if(done || box.Text==value || !box.IsLoaded)return;
                done=true;update(box.Text);
            }
            box.LostKeyboardFocus+=(_,_)=>Apply();
            box.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){Apply();canvas.Focus();e.Handled=true;}};
            return box;
        }
        private FrameworkElement Number(string name,double value,string tip,Action<double> change,double min=-10000,double max=10000)
        {
            var cell=new StackPanel{Width=101};
            cell.Children.Add(Label(name));
            cell.Children.Add(Field(value.ToString("0.###"),tip,s=>{
                if(double.TryParse(s,out var v) && double.IsFinite(v) && v>=min && v<=max)
                    Edit(()=>change(v));
                else {Properties();status.Text=$"{name} must be between {min} and {max}.";}
            }));
            return cell;
        }
        private Button Colour(string name,string value,Action<string> update,Window? host=null)
        {
            var current=CombatCanvas.Brush(value);
            var button=Btn(name,"Pick a colour and adjust transparency.",()=>{
                var body=new StackPanel{Margin=new(16)};
                var dialog=new Window{Title=name,Owner=host??owner,Content=body,Width=338,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                var swatch=new Border{Background=current,Height=46,CornerRadius=new(5)};
                body.Children.Add(new Border{Background=Brushes.DimGray,Child=swatch});
                var c=current.Color;
                var channels=new List<Slider>();
                var hex=new TextBox{Text=value,Margin=new(3),ToolTip="Hex RGB or ARGB, for example #80FF9933."};
                bool busy=false;
                foreach(var (key,n) in new[]{("Red",c.R),("Green",c.G),("Blue",c.B),("Opacity",c.A)})
                {
                    var slider=new Slider{Minimum=0,Maximum=255,Value=n,TickFrequency=1,IsSnapToTickEnabled=true,ToolTip=key+" from 0 to 255."};
                    body.Children.Add(Label(key));body.Children.Add(slider);channels.Add(slider);
                    slider.ValueChanged+=(_,_)=>{
                        if(busy)return;
                        var col=Color.FromArgb((byte)channels[3].Value,(byte)channels[0].Value,(byte)channels[1].Value,(byte)channels[2].Value);
                        swatch.Background=new SolidColorBrush(col);hex.Text=col.ToString();
                    };
                }
                body.Children.Add(hex);
                hex.TextChanged+=(_,_)=>{
                    if(!System.Text.RegularExpressions.Regex.IsMatch(hex.Text,@"^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))return;
                    busy=true;var color=CombatCanvas.Brush(hex.Text);swatch.Background=color;
                    var col=color.Color;channels[0].Value=col.R;channels[1].Value=col.G;channels[2].Value=col.B;channels[3].Value=col.A;busy=false;
                };
                body.Children.Add(Btn("Apply colour","Use this colour on the selected element.",()=>{
                    if(System.Text.RegularExpressions.Regex.IsMatch(hex.Text,@"^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))dialog.DialogResult=true;
                    else MessageBox.Show(dialog,"Enter #RRGGBB or #AARRGGBB.");
                }));
                if(dialog.ShowDialog()==true){if(host==null)Edit(()=>update(hex.Text));else update(hex.Text);}
            });
            button.Content=Row(new Border{Width=21,Height=15,Background=current,BorderBrush=Brushes.SlateGray,BorderThickness=new(1)},Label(name));
            return button;
        }

        private void Properties()
        {
            fields.Children.Clear();
            void Show(UIElement element)=>fields.Children.Add(element);
            if(canvas.Others.Count>0){SelectionPanel();return;}
            if(canvas.Selected is not {} p)
            {
                Show(Readout("Inspector",17,"#123E4A",true));
                Show(Label("Select a layer in the tree or on the canvas."));
                Show(Label("Design",true));
                Show(Label("Style   ·   Colours and interaction states\nLayout   ·   Size, anchors and devices\nGame   ·   Data, actions and visibility"));
                Show(Label("Shortcuts",true));
                Show(Label("Ctrl+click     Select multiple\nShift+drag    Select an area\nCtrl+G           Group\nCtrl+Z           Undo"));
                Show(Label("Tool windows",true));
                Show(Label("Choose Float in Add element or Options to keep that palette open. Drag the side dividers to resize."));
                return;
            }
            Show(Readout(p.Name,16,"#153D4D",true));
            if(Parent(p) is {} container)
                Show(Btn("↑ "+container.Name,"Select the parent layer or button.",()=>{Solo(container);canvas.Focus();}));


            if(canvas.Current is {Side.Length:>0} row)Show(Label("Shared "+row.Side+" layout   ·   instance "+(row.Index+1)));
            if(canvas.Current==null)Show(Label(p.Binding.Contains(".classPet.")?
                "Enable Class pets and choose Hunter, Necromancer or Warlock. Enable Party pets for other players.":
                p.Binding.Contains(".cosmetic.")?"Choose a non-combat pet above. Enable Party pets for other players.":
                p.Frame(LayoutFrame.Band(canvas.Preview)).Hide?"Hidden by a device rule. Open Layout to show this layer.":"Hidden in this preview. Visibility rule — "+p.When));
            Show(Row(Tick("Locked",p.Locked,"Lock the position and style until unchecked.",v=>Edit(()=>p.Locked=v,true)),
                Tick("Hidden",p.Hidden,"Hide this layer and everything inside it.",v=>Edit(()=>p.Hidden=v,true))));
            if(p.Locked)return;
            if(p.IsGroup)Show(Btn("Ungroup","Restore child layers (Ctrl+Shift+G).",Ungroup));
            var tabs=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=3,Margin=new(1,5,1,4)};
            Show(tabs);
            int gameStart=fields.Children.Count;
            BindingPicker(p);
            MenuPicker(p);
            Show(Label("Show only when"));
            var conditions=CombatData.Conditions.ToArray();
            Show(Options(conditions.Select(k=>k.Value).ToArray(),Array.FindIndex(conditions,k=>k.Key==p.Condition),
                "Combined with the scene and parent visibility rules.",i=>Edit(()=>p.Condition=conditions[i].Key)));
            int styleStart=fields.Children.Count;
            Show(Field(p.Name,"Layer name in the hierarchy.",s=>Edit(()=>p.Name=s,true)));
            if(p.Kind=="Text")
            {
                Show(Label("Text and sample values"));
                var box=Field(p.Text,"Edit the caption. Keep placeholders such as {name} to show live sample data.",s=>Edit(()=>p.Text=s));
                box.TextWrapping=TextWrapping.Wrap;Show(box);
                string[] alignment=["Left","Center","Right"];
                Show(Options(alignment,Array.IndexOf(alignment,p.Align),"Text alignment.",i=>Edit(()=>p.Align=alignment[i])));
                Show(Row(Number("Font size (sp)",p.Font,"Text size before device font scaling.",v=>p.Font=v,1,200),
                    Tick("Bold",p.Bold,"Emphasize the label.",v=>Edit(()=>p.Bold=v))));
            }
            if(p.Kind=="Image")
            {
                Show(Row(Btn("Replace","Choose an image file.",()=>Run(()=>Graphic(false,true))),
                    Btn("Game icon","Choose existing Android art.",()=>Run(()=>Graphic(true,true)))));
                Show(Tick("Flip horizontally",p.FlipX,"Reverse this graphic without moving its frame.",v=>Edit(()=>p.FlipX=v)));
                string[] fit=["Fit","Crop","Stretch"];
                Show(Options(fit,Array.IndexOf(fit,p.Fit),"Fit inside, centre crop, or stretch to fill the frame.",i=>Edit(()=>p.Fit=fit[i])));
            }
            Show(Btn("Interaction states…","Preview and style normal, pressed, disabled, selected and cooldown.",()=>Run(()=>StyleStates(p))));
            Show(Label("Appearance",true));
            PresetPicker(p);
            var palette=Row(Colour("Fill",p.Fill,v=>p.Fill=v),Colour("Border",p.Stroke,v=>p.Stroke=v));
            if(p.Binding=="hud.zoom"){
                palette.Children.Add(Colour("Zoom symbols",p.Ink,v=>p.Ink=v));
                palette.Children.Add(Number("Symbol size (dp)",p.Font,"Size of the plus and minus symbols.",v=>p.Font=v,1,200));
            }
            if(p.Kind is "Text" or "Meter")palette.Children.Add(Colour(p.Kind=="Text"?"Text":"Bar",p.Ink,v=>p.Ink=v));
            if(p.Shade!=null)palette.Children.Add(Colour("Backdrop",p.Shade,v=>p.Shade=v));
            Show(palette);
            if(p.Id=="guideStory")Show(Number("Auto advance (seconds)",p.AutoAdvanceSeconds??5,"Seconds per story page. Zero disables auto advance. Rewards and Leave stay manual.",v=>p.AutoAdvanceSeconds=(int)Math.Round(v),0,60));
            if(p.Id=="dungeonObjective")Show(Label("100 units = 1 map tile. Centre on the target tile. Animation follows the map."));
            if(p.Labels is {} labels){
                Show(Label("Live captions",true));
                foreach(var (key,value) in labels){
                    Show(Label(char.ToUpperInvariant(key[0])+key[1..]));
                    Show(Field(value,"Preserve the words in braces for live values.",v=>Edit(()=>labels[key]=v)));
                }
            }
            Show(Row(Number("Border (dp)",p.Line,"Border thickness. Zero hides the border.",v=>p.Line=v,0,100),
                Number("Radius (dp)",p.Radius,"Round the corners.",v=>p.Radius=v,0,4096)));
            Show(Label("Layer opacity"));
            bool changing=false;
            var slider=new Slider{Minimum=0,Maximum=1,Value=p.Opacity,TickFrequency=.01,ToolTip="Fade this layer and its children."};
            slider.ValueChanged+=(_,_)=>{
                if(!changing){Checkpoint();changing=true;}p.Opacity=slider.Value;canvas.Compose();Status();QueueReview();
            };
            slider.LostMouseCapture+=(_,_)=>changing=false;
            slider.LostKeyboardFocus+=(_,_)=>changing=false;Show(slider);
            int layoutStart=fields.Children.Count;
            ResponsiveTools(p);
            Show(Label("Position and size",true));
            Show(Tick("Lock aspect ratio",p.LockAspect,"Keep the current proportions when resizing with handles or dp fields.",x=>Edit(()=>p.LockAspect=x)));
            if(canvas.Current is {} v)
            {
                var box=v.Box;
                void Size(double w,double h)=>p.Place(v.Parent,CombatCanvas.DragBounds(v,new Vector(w-box.Width,h-box.Height),2,false),true);
                Show(Row(Number("Width (dp)",box.Width,"Resize at this device width, preserving percentage behaviour.",w=>Size(w,box.Height),p.MinW,p.MaxW),
                    Number("Height (dp)",box.Height,"Resize at this device height, preserving percentage behaviour.",h=>Size(box.Width,h),p.MinH,p.MaxH)));
            }
            Show(Row(Number("X offset",p.X,"Horizontal distance from the anchor in dp.",v=>p.X=v),
                Number("Y offset",p.Y,"Vertical distance from the anchor in dp.",v=>p.Y=v)));
            string[] anchors=["Top left","Top","Top right","Left","Centre","Right","Bottom left","Bottom","Bottom right","Custom"];
            int a=Array.FindIndex(anchors,anchor=>{int i=Array.IndexOf(anchors,anchor);return i<9&&p.Ax==i%3*50&&p.Ay==i/3*50;});
            Show(Options(anchors,a<0?9:a,"Anchor to the parent. Keep the current position when changing the anchor.",i=>{
                if(i==9)return;
                Edit(()=>{p.Ax=i%3*50;p.Ay=i/3*50;if(canvas.Current is {} v)p.Place(v.Parent,v.Box,false);});
            }));
            var details=new StackPanel();
            details.Children.Add(Label("Final size = parent percentage + dp. Use 100% and −12 dp for 6 dp on each side with a centre anchor."));
            details.Children.Add(Row(Number("Width %",p.Wp,"Percentage of parent width.",v=>p.Wp=v,0,1000),
                Number("Height %",p.Hp,"Percentage of parent height.",v=>p.Hp=v,0,1000)));
            details.Children.Add(Row(Number("Width ±dp",p.W,"Fixed amount added to proportional width.",v=>p.W=v),
                Number("Height ±dp",p.H,"Fixed amount added to proportional height.",v=>p.H=v)));
            details.Children.Add(Row(Number("Anchor X %",p.Ax,"0 left, 50 centre, 100 right.",v=>p.Ax=v,0,100),
                Number("Anchor Y %",p.Ay,"0 top, 50 centre, 100 bottom.",v=>p.Ay=v,0,100)));
            if(p.Binding=="hud.zoom" || p.MinX.HasValue)
                details.Children.Add(Number("Left limit (dp)",p.MinX??0,"Keep room for the party on narrow phones. Enter zero to remove the limit.",v=>p.MinX=v==0?null:v,0,4096));
            details.Children.Add(Row(Number("Min width",p.MinW,"Smallest width in dp.",v=>p.MinW=v,1,p.MaxW),
                Number("Max width",p.MaxW,"Largest width in dp.",v=>p.MaxW=v,p.MinW,4096)));
            details.Children.Add(Row(Number("Min height",p.MinH,"Smallest height in dp.",v=>p.MinH=v,1,p.MaxH),
                Number("Max height",p.MaxH,"Largest height in dp.",v=>p.MaxH=v,p.MinH,4096)));
            if(p.Kind=="Panel" && p.Flow!="stack")details.Children.Add(Number("Scroll area (dp)",p.ScrollHeight,"Content height. The mouse wheel scrolls content taller than the panel. Zero disables scrolling.",v=>p.ScrollHeight=v,0));
            details.Children.Add(Tick("Respect top inset",p.Safe,"Reserve space above this element for a camera cutout.",v=>Edit(()=>p.Safe=v)));
            Show(new Expander{Header="Responsive sizing",Content=details,IsExpanded=expanded,Margin=new(2,6,0,6)});
            var exp=(Expander)fields.Children[fields.Children.Count-1];
            exp.Expanded+=(_,_)=>expanded=true;exp.Collapsed+=(_,_)=>expanded=false;
            int visibilityStart=fields.Children.Count;
            Show(Label("Visible during"));
            string[] rules=sheetUi?["Always",..SheetCatalog.Views[sheetIndex]]:accountUi?["Always",..AccountPreview.Views]:worldHud?["Always",..WorldHudPreview.Views]:guild?["Always",..GuildPreview.Views]:social?["Always",..SocialPreview.Views]:npcs?["Always",..NpcPreview.Views]:crafting?["Always",..RecipePreview.Views]:quests?["Always",..WindowViews.Quests]:skills?["Always",..WindowViews.Skills]:inventory?["Always",..(character?WindowViews.Character:WindowViews.Inventory)]:CombatPreview.Rules;
            Show(Options(rules,Array.IndexOf(rules,p.When),"Choose when the element appears. First limits it to the first actor.",i=>Edit(()=>p.When=rules[i])));
            int layersStart=fields.Children.Count;
            Show(Label("Layers",true));
            Show(Row(Btn("Backward","Draw earlier among siblings (Ctrl+[).",()=>Execute(Command.Backward)),
                Btn("Forward","Draw later among siblings (Ctrl+]).",()=>Execute(Command.Forward))));
            Show(Row(Btn("Duplicate","Copy this layer and its children (Ctrl+D).",()=>Execute(Command.Duplicate)),
                Btn("Delete","Remove this layer and all children (Del). Undo restores them.",()=>Execute(Command.Delete))));
            Show(Insertion(true));
            string[] tabNames=["Style","Layout","Game"];
            for(int n=0;n<tabNames.Length;n++){
                int index=n;
                var b=Btn(tabNames[n],"Show "+tabNames[n].ToLowerInvariant()+" controls.",()=>{
                    inspectorTab=index;right.ScrollToTop();Properties();
                });
                b.Background=CombatCanvas.Brush(inspectorTab==n?"#11665F":"#E9F1F4");
                b.Foreground=inspectorTab==n?Brushes.White:CombatCanvas.Brush("#173A46");
                b.BorderThickness=new(0);b.Padding=new(4,6,4,6);tabs.Children.Add(b);
            }
            for(int i=gameStart;i<fields.Children.Count;i++){
                int tab=i<styleStart?2:i<layoutStart?0:i<visibilityStart?1:i<layersStart?2:1;
                if(tab!=inspectorTab)fields.Children[i].Visibility=Visibility.Collapsed;
            }
        }
        private int inspectorTab;
        private bool expanded;
    }
}
