using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

internal partial class FurnitureWorkshop:UserControl
{
    readonly string? android;
    readonly string folder;
    string draft;
    readonly Dictionary<string,BitmapSource> sources=new();
    readonly List<DecorPiece> originals=[];
    readonly DispatcherTimer pulse=new(){Interval=TimeSpan.FromMilliseconds(125)};
    readonly string[] directions=["Front","Right","Back","Left"];
    readonly string[] diagonals=["Front right · 45°","Back right · 135°","Back left · 225°","Front left · 315°"];
    readonly Dictionary<string,BitmapSource> dyed=[];
    internal FurnitureBook Book=>Scene.Book;
    internal DecorPiece? Active;
    bool syncing,dirty;
    record Row(DecorPiece Piece,BitmapSource? Thumb){
        public string Name=>Piece.Name;
        public string Size=>$"{Piece.Width} × {Piece.Depth} cm";
    }
    internal FurnitureWorkshop(string? android,string drafts,ContentSnapshot snapshot){
        InitializeComponent();
        InitPositioning();
        this.android=android;
        syncing=true;
        LocationFilter.ItemsSource=new[]{"All locations","Current room type","Home interior","Home yard","Guild interior","Guild yard","Guild only"};
        FeatureFilter.ItemsSource=new[]{"All designs","Lights with glow","Placed in this room","Four views","Floor decorations","Originals","Editable designs"};
        LocationFilter.SelectedIndex=FeatureFilter.SelectedIndex=0;
        syncing=false;
        folder=Path.Combine(drafts,"Furniture");
        draft=Path.Combine(folder,"Library.furniture.json");
        Mode.ItemsSource=FurnitureBook.Modes;
        Glow.ItemsSource=FurnitureBook.Glows;
        Scope.ItemsSource=FurnitureBook.Scopes;
        Where.ItemsSource=FurnitureBook.Environments;
        Layer.ItemsSource=FurnitureBook.Layers;
        Angle.ItemsSource=directions;
        Vendor.ItemsSource=snapshot.Npcs.Select(n=>n.Id).Order().ToArray();
        Recipe.ItemsSource=snapshot.Recipes.Select(r=>r.Id).Order().ToArray();
        Scene.Source=Art;
        Scene.Piece=id=>Book.Pieces.Concat(originals).FirstOrDefault(p=>p.Id==id);
        Scene.ZoomBy=delta=>Zoom.Value+=delta;
        Scene.Changed=()=>{dirty=true;Report();};
        Scene.Pick=place=>{
            if(place==null)return;
            var piece=Scene.Piece(place.Id);
            if(piece!=null)Select(piece,place);
        };
        Scene.GridLines=false;
        Rooms.ItemsSource=SampleRoom.All();
        Rooms.SelectedIndex=0;
        for(int i=0;i<4;i++){
            int side=i;
            var btn=new Button{Content=new Image{Height=38},Padding=new Thickness(2),ToolTip=directions[i]};
            btn.Click+=(_,_)=>{if(Active?.Wall!=true)Angle.SelectedIndex=side;};
            FacingButtons.Children.Add(btn);
        }
        Angle.SelectionChanged+=(_,_)=>{
            if(syncing||Active==null)return;
            if(Active.Rules.CanRotate&&Active.Rotation=="directional"&&Scene.Selected is {} p) Scene.Replace(p with{Angle=90*Angle.SelectedIndex});
            Refresh();
        };
        foreach(var (label,hex) in FurnitureBook.Colours){
            var swatch=new Button{Width=20,Height=22,Background=(Brush)new BrushConverter().ConvertFromString(hex)!,ToolTip=label};
            swatch.Click+=(_,_)=>{Picker.SetColour(hex);Preview.IsChecked=true;UpdateDye();};
            Swatches.Children.Add(swatch);
        }
        Picker.SetColour("#12AB67");
        Picker.Picked+=_=>{Preview.IsChecked=true;UpdateDye();};
        Hue.ValueChanged+=(_,_)=>UpdateDye();Range.ValueChanged+=(_,_)=>UpdateDye();
        Preview.Click+=(_,_)=>UpdateDye();
        foreach(var field in new[]{PieceName,Collection,Wide,Tall,FootW,FootD,Lift,Key,Cost,Description})
            field.TextChanged+=(_,_)=>UpdatePiece(field);
        foreach(var combo in new[]{Mode,Scope,Where,Layer})
            combo.SelectionChanged+=(_,_)=>UpdatePiece(null);
        Glow.SelectionChanged+=(_,_)=>ChangeLight();
        Brightness.ValueChanged+=(_,_)=>ChangeLight();
        foreach(var combo in new[]{Vendor,Recipe})combo.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>UpdatePiece(null)));
        Category.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,args)=>{
            if(syncing||Active is not {Reference:false} p||args.OriginalSource is not TextBox input)return;
            p.Category=input.Text.Trim();dirty=true;
            if(p.Wall){
                p.PlacementEligibility="indoor_or_outdoor";p.Mount();syncing=true;
                Angle.SelectedIndex=0;
                Mode.SelectedItem=p.Rotation;Layer.SelectedItem=p.LayerType;Where.SelectedItem=p.PlacementEligibility;
                FootW.Text=p.Width.ToString();FootD.Text="10";Lift.Text=p.LiftCm.ToString();syncing=false;
                p.Positioning=null;
                Scene.Rehang(p.Id);
            }
            else if(p.Positioning?.Layer=="Wall")p.Positioning=null;
            BindPositioning(p);
            Refresh();
            Status.Text="Unsaved category. Save draft to keep it.";
            RefreshFilters();
        }));
        pulse.Tick+=(_,_)=>{
            if(!IsVisible)return;
            if(Active is {EmitsLight:true})LightPreview.Opacity=Active.GlowAlpha(Environment.TickCount64)/255d;
            if(Book.Layout.Any(x=>x.Room==Scene.Room?.Key&&Scene.Piece(x.Id)?.EmitsLight==true))Scene.InvalidateVisual();
        };
        Loaded+=(_,_)=>pulse.Start();Unloaded+=(_,_)=>pulse.Stop();
        originals.AddRange(FurnitureBook.Originals.Value.Pieces);
        Run(()=>{
            if(File.Exists(draft))LoadBook(FurnitureBook.Open(draft));
            else {
                var book=FurnitureBook.Starter();
                string room=Scene.Room!.Key;
                foreach(var (key,x,y) in new[]{("simple_table",0,0),("simple_chair",-125,0),("hearth_chair",125,0),
                    ("spell_library",-315,145),("jade_fern",110,160),("ember_hearth",-125,165),
                    ("sun_lamp",320,5),("velvet_seat",-320,-45)})
                    if(book.Pieces.Concat(originals).Any(p=>p.Id==FurnitureBook.Prefix+key))
                        book.Layout.Add(new(FurnitureBook.Prefix+key,room,x,y,0));
                LoadBook(book);
            }
        });
    }
    string Asset(string key)=>Path.Combine(android??"","app","src","main","res","drawable-nodpi",key+(key.StartsWith("guild_")?".png":".webp"));
    void Run(Action action){try{action();}catch(Exception e){Status.Text=e.Message;}}
    void LoadBook(FurnitureBook book){
        int added=book.Upgrade();
        Scene.Book=book;sources.Clear();dyed.Clear();Active=null;Scene.Selected=null;
        int rehung=Scene.Rehang();
        ResetFilters(this,new RoutedEventArgs());
        Select(book.Pieces.FirstOrDefault()??originals.FirstOrDefault());
        dirty=false;Status.Text="Local furniture draft  ·  Changes in the sample room never affect a player’s property.";
        if(added>0)Status.Text=$"Added {added} designs to this preview. Save draft to keep the expanded library.";
        if(rehung>0){dirty=true;Status.Text=$"Snapped {rehung} sample decorations to walls. Save draft to keep the new positions.";}
    }
    BitmapSource Art(DecorPiece piece,int side){
        var key=piece.Image(side);
        if(!sources.TryGetValue(key,out var image))
            sources[key]=image=FurnitureBook.Decode((piece.Reference?FurnitureBook.Originals.Value:Book).Images[key]);
        if(piece!=Active||Preview.IsChecked!=true||piece.Reference)return image;
        if(!dyed.TryGetValue(key,out var change))
            dyed[key]=change=FurnitureBook.Decode(FurnitureBook.Dye(image,(int)Hue.Value,(int)Range.Value,Picker.Hex));
        return change;
    }
    internal void Select(DecorPiece? p,DecorPlacement? place=null){
        RefreshFilters();
        var target=Library.Items.OfType<Row>().FirstOrDefault(r=>r.Piece==p);
        syncing=true;Library.SelectedItem=target;if(target!=null)Library.ScrollIntoView(target);syncing=false;
        Bind(p,place);
    }
    void ResetFilters(object sender,RoutedEventArgs e){
        syncing=true;
        Search.Clear();
        LocationFilter.SelectedIndex=FeatureFilter.SelectedIndex=0;
        TypeFilter.SelectedIndex=Group.SelectedIndex=-1;
        syncing=false;
        RefreshFilters();
    }
    void RefreshFilters(){
        if(syncing)return;
        syncing=true;
        var all=Book.Pieces.Concat(originals).ToList();
        static void Populate(ComboBox box,string title,IEnumerable<string> names){
            var previous=box.SelectedItem as string;
            var values=new[]{title}.Concat(names.Where(s=>!string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)).ToArray();
            if(!box.Items.Cast<string>().SequenceEqual(values))box.ItemsSource=values;
            box.SelectedIndex=Math.Max(0,Array.FindIndex(values,v=>v.Equals(previous,StringComparison.OrdinalIgnoreCase)));
        }
        Populate(TypeFilter,"All categories",all.Select(p=>p.Category));
        Populate(Group,"All collections",all.Select(p=>p.Collection));
        syncing=false;
        Filter(this,new RoutedEventArgs());
    }
    bool Matches(DecorPiece p){
        if(TypeFilter.SelectedIndex>0&&!p.Category.Equals((string)TypeFilter.SelectedItem,StringComparison.OrdinalIgnoreCase))return false;
        if(Group.SelectedIndex>0&&!p.Collection.Equals((string)Group.SelectedItem,StringComparison.OrdinalIgnoreCase))return false;
        if(!(p.Name+" "+p.Collection+" "+p.Category+" "+p.Id).Contains(Search.Text.Trim(),StringComparison.OrdinalIgnoreCase))return false;
        int location=LocationFilter.SelectedIndex;
        if(location==6&&p.Scope!="guild")return false;
        if(location is >=1 and <=5){
            bool guild=location==1?Scene.Room?.Hall==true:location>=4;
            bool yard=location==1?Scene.Room?.Yard==true:location is 3 or 5;
            if(p.Scope==(guild?"home":"guild")||p.PlacementEligibility==(yard?"indoor":"outdoor"))return false;
        }
        return FeatureFilter.SelectedIndex switch{
            1=>p.EmitsLight,
            2=>Book.Layout.Any(x=>x.Room==Scene.Room?.Key&&x.Id==p.Id),
            3=>p.Rotation=="directional"&&p.Art.All(a=>a!=""),
            4=>p.LayerType=="floor_decoration",
            5=>p.Reference,
            6=>!p.Reference,
            _=>true
        };
    }
    void Filter(object sender,RoutedEventArgs e){
        if(syncing||Scene==null)return;
        syncing=true;
        var rows=Book.Pieces.Concat(originals).Where(Matches).Select(p=>new Row(p,Art(p,0))).ToList();
        Library.ItemsSource=rows;
        Library.SelectedItem=rows.FirstOrDefault(r=>r.Piece==Active);
        Count.Text=rows.Count==0?"No matches":$"{rows.Count} of {Book.Pieces.Count+originals.Count} designs";
        syncing=false;
    }
    void Choose(object sender,SelectionChangedEventArgs e){
        if(!syncing&&Library.SelectedItem is Row row)Bind(row.Piece);
    }
    void AddRow(object sender,MouseButtonEventArgs e){
        if(e.OriginalSource is DependencyObject source&&ItemsControl.ContainerFromElement(Library,source) is ListBoxItem {Content:Row row}&&row.Piece==Active)
            Add(sender,e);
    }
    void Bind(DecorPiece? p,DecorPlacement? place=null){
        syncing=true;Active=p;Preview.IsChecked=false;dyed.Clear();
        Scene.Selected=place??Book.Layout.FirstOrDefault(x=>x.Id==p?.Id&&x.Room==Scene.Room?.Key);
        Tabs.IsEnabled=p!=null;
        Design.IsEnabled=Rules.IsEnabled=Dyes.IsEnabled=Lighting.IsEnabled=p is {Reference:false};
        if(p!=null){
            Category.ItemsSource=FurnitureBook.Categories.Concat(Book.Pieces.Select(x=>x.Category))
                .Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            Category.Text=p.Category;
            PieceName.Text=p.Name;Key.Text=p.Id[FurnitureBook.Prefix.Length..];Collection.Text=p.Collection;Description.Text=p.Description;
            Wide.Text=p.Width.ToString();Tall.Text=p.Depth.ToString();FootW.Text=p.FootprintWidthCm.ToString();
            FootD.Text=p.FootprintDepthCm.ToString();Lift.Text=p.LiftCm.ToString();
            Mode.SelectedItem=p.Rotation;Glow.SelectedItem=p.Glow;Layer.SelectedItem=p.LayerType;
            Brightness.Value=p.BrightnessPercent;
            Scope.SelectedItem=p.Scope;Where.SelectedItem=p.PlacementEligibility;
            Cost.Text=p.PriceGold.ToString();Recipe.Text=p.RecipeId;Vendor.Text=p.VendorId;
            Angle.SelectedIndex=p.Facing(Scene.Selected?.Angle??0);
            BindPositioning(p);
        }
        syncing=false;ShowLight();UpdateDye();
    }
    void PresetLight(object sender,RoutedEventArgs e)=>Brightness.Value=int.Parse((string)((Button)sender).Tag);
    void ChangeLight(){
        if(syncing||Active is not {Reference:false} p||Glow.SelectedItem is not string glow)return;
        p.Glow=glow;p.BrightnessPercent=(int)Brightness.Value;
        dirty=true;ShowLight();Scene.InvalidateVisual();
        if(FeatureFilter.SelectedIndex==1)Filter(this,new RoutedEventArgs());
        Status.Text="Unsaved lighting changes. Save draft to keep them, then stage client art for the game.";
    }
    void ShowLight(){
        int index=Array.IndexOf(FurnitureBook.Glows,Active?.Glow);
        Strength.IsEnabled=index>0;
        BrightnessValue.Text=index>0?Active!.BrightnessPercent+"%":"Off";
        LightPreview.Fill=null;
        if(index<=0||Active is not {EmitsLight:true} p)return;
        var color=(Color)ColorConverter.ConvertFromString(FurnitureBook.GlowHex[index]);
        var fade=color;fade.A=0;
        LightPreview.Fill=new RadialGradientBrush(color,fade);
        LightPreview.Opacity=p.GlowAlpha(Environment.TickCount64)/255d;
    }
    void UpdatePiece(TextBox? source){
        if(syncing||Active is not {Reference:false} p)return;
        dirty=true;
        syncing=true;
        try{
            if(!int.TryParse(Wide.Text,out int w)||!int.TryParse(Tall.Text,out int h)||w is <5 or >1500||h is <5 or >1500||
               !int.TryParse(FootW.Text,out int fw)||!int.TryParse(FootD.Text,out int fd)||fw is <5 or >1500||fd is <5 or >1500||
               !int.TryParse(Lift.Text,out int lift)||lift is <-700 or >700||!int.TryParse(Cost.Text,out int cost)||cost<0){
                Status.Text="Use whole centimetres from 5 to 1500, lift between −700 and 700 and a non-negative price.";return;
            }
            if(Ratio.IsChecked==true){
                if(source==Wide)Tall.Text=(h=Math.Clamp((int)Math.Round(p.Depth*(double)w/p.Width),5,1500)).ToString();
                if(source==Tall)Wide.Text=(w=Math.Clamp((int)Math.Round(p.Width*(double)h/p.Depth),5,1500)).ToString();
            }
            bool resized=p.Width!=w;
            p.Width=w;p.Depth=h;p.FootprintWidthCm=fw;p.FootprintDepthCm=fd;p.LiftCm=lift;
            p.Name=PieceName.Text;p.Collection=Collection.Text;p.Description=Description.Text;p.PriceGold=cost;
            p.VendorId=Vendor.Text.Trim();p.RecipeId=Recipe.Text.Trim();
            p.Rotation=(string)Mode.SelectedItem;p.Scope=(string)Scope.SelectedItem;
            p.LayerType=(string)Layer.SelectedItem;p.PlacementEligibility=(string)Where.SelectedItem;
            if(source==null&&p.Positioning is {} rules)p.Positioning=rules with{Collision=p.LayerType=="furniture"};
            if(p.Wall){
                p.Mount();FootW.Text=w.ToString();
                if(resized)Scene.Rehang(p.Id);
                if(source!=Lift)Lift.Text=p.LiftCm.ToString();
            }
            var id=FurnitureBook.Prefix+Key.Text.Trim();
            if(p.Id!=id){
                if(Book.Pieces.Concat(originals).Any(other=>other!=p&&other.Id==id)){Status.Text="ID already used. Enter a unique ID.";return;}
                for(int i=0;i<Book.Layout.Count;i++){
                    var row=Book.Layout[i];if(row.Id!=p.Id)continue;
                    var replacement=row with{Id=id};Book.Layout[i]=replacement;if(ReferenceEquals(row,Scene.Selected))Scene.Selected=replacement;
                }
                p.Id=id;
            }
            Status.Text="Unsaved changes  ·  Save draft stores designs and room samples together.";
            Refresh();
        }finally{syncing=false;}
        RefreshFilters();
    }
    void Refresh(){
        var p=Active;
        PreviousTurn.Visibility=NextTurn.Visibility=p?.Rules.CanRotate==true?Visibility.Visible:Visibility.Collapsed;
        QuarterTurn.Visibility=p?.Rules.CanRotate!=true||p.Rotation=="directional"||p.Wall?Visibility.Collapsed:Visibility.Visible;
        Nudges.Visibility=p!=null&&p.Rules.Mode!="Fixed"?Visibility.Visible:Visibility.Collapsed;
        Nudges.IsEnabled=Scene.Selected!=null;
        Where.IsEnabled=true;
        Mode.IsEnabled=Layer.IsEnabled=FootW.IsEnabled=FootD.IsEnabled=Angle.IsEnabled=p?.Wall!=true;
        FacingButtons.Visibility=p?.Wall==true?Visibility.Collapsed:Visibility.Visible;
        Lift.ToolTip=p?.Wall==true?"Set the height from 95 to 135 cm. 115 centres the art on each wall.":"Raise a tall sprite without moving its collision footprint.";
        LiftLabel.Text=p?.Wall==true?"Wall height  ·  95 to 135 cm":"Height above centre  ·  cm";
        bool lamp=p?.Id.StartsWith(FurnitureBook.Prefix+"sun_lamp",StringComparison.Ordinal)==true;
        if(Angle.ItemsSource!=(lamp?diagonals:directions)){
            int old=Math.Max(0,Angle.SelectedIndex);bool previous=syncing;syncing=true;
            Angle.ItemsSource=lamp?diagonals:directions;Angle.SelectedIndex=old;syncing=previous;
        }
        ActiveTitle.Text=p==null?"Choose a design":p.Label+"  ·  "+p.Width+" × "+p.Depth+" cm";
        Icon.Source=p==null?null:Art(p,Math.Max(0,Angle.SelectedIndex));
        if(p!=null)for(int i=0;i<4;i++){
            var btn=(Button)FacingButtons.Children[i];
            btn.ToolTip=lamp?diagonals[i]:directions[i];
            ((Image)btn.Content).Source=p.Art[i]==""?null:Art(p,i);
            btn.Background=i==Angle.SelectedIndex?Brushes.PaleTurquoise:Brushes.White;
        }
        Report();Scene.InvalidateVisual();
    }
    void Report(){
        if(Scene.Selected is not {} p){
            Assessment.Foreground=Brushes.PaleTurquoise;
            Assessment.Text=Active?.Wall==true?"Drag along a wall or use the arrows to switch walls.":"Select a design and place a copy in this room.";
            return;
        }
        var issue=Scene.Problem(p);
        var surface=Active?.Wall==true&&Scene.Room?.Yard==true?(p.Y<0?"Gate wall":"Building wall"):Active?.Wall==true?p.Angle switch{90=>"Left wall",270=>"Right wall",_=>"Back wall"}:"Fits";
        Assessment.Foreground=issue==null?Brushes.PaleTurquoise:Brushes.LightSalmon;
        var detail=p.Adjustment.Attached?"On "+Scene.ParentName(p):$"Offset {p.Adjustment.X}, {p.Adjustment.Y} cm";
        Assessment.Text=$"{issue??surface}  ·  {p.X}, {p.Y} cm  ·  {p.Angle}°  ·  {detail}";
    }
    void SwitchRoom(object sender,SelectionChangedEventArgs e){
        if(Rooms.SelectedItem is not SampleRoom room)return;
        Scene.Room=room;Scene.Backdrop=null;
        int rehung=Scene.Rehang();
        if(rehung>0){dirty=true;Status.Text=$"Snapped {rehung} sample decorations to walls. Save draft to keep the new positions.";}
        else if(Status.Text.StartsWith("No clear wall")||Status.Text.StartsWith("No other wall"))Status.Text="";
        Run(()=>Scene.Backdrop=GearDraft.Read(Asset(room.Key)));
        Scene.Selected=Book.Layout.FirstOrDefault(p=>p.Room==room.Key&&p.Id==Active?.Id);
        Fit(sender,e);
        if(Active!=null){
            syncing=true;Angle.SelectedIndex=Active.Facing(Scene.Selected?.Angle??0);syncing=false;Refresh();
        }else Report();
        if(LocationFilter.SelectedIndex==1||FeatureFilter.SelectedIndex==2)Filter(this,e);
    }
    void Zoomed(object sender,RoutedEventArgs e){if(Scene!=null){Scene.Zoom=Zoom.Value;Scene.InvalidateVisual();}}
    void Fit(object sender,RoutedEventArgs e){Scene.Pan=default;Zoom.Value=1;Scene.InvalidateVisual();}
    void Guides(object sender,RoutedEventArgs e){Scene.GridLines=Lines.IsChecked==true;Scene.Guides=Outline.IsChecked==true;Scene.InvalidateVisual();}
    internal void Add(object sender,RoutedEventArgs e){
        if(Active==null||Scene.Room==null)return;
        int x=(int)Math.Round(-Scene.Pan.X/Scene.Scale/5)*5,y=(int)Math.Round(Scene.Pan.Y/Scene.Scale/5)*5;
        if(Active.Wall)
            y=(int)Math.Floor((Scene.Room.Area.Bottom-Active.FootprintDepthCm/2d)/5)*5;
        var p=new DecorPlacement(Active.Id,Scene.Room.Key,x,y,Active.Rules.CanRotate&&Active.Rotation=="directional"?Angle.SelectedIndex*90:0);
        if(Active.Rules.Attach)p=Scene.Drag(p,new Point(x,y));
        if(Active.Wall){
            var snapped=Scene.SnapWall(p);
            if(snapped==null){Status.Text=Active.PlacementEligibility==(Scene.Room.Yard?"indoor":"outdoor")?"Check the allowed location under Rules.":"No clear wall section fits this design here.";return;}
            p=snapped;
        }
        Scene.Selected=p;Book.Layout.Add(p);dirty=true;Refresh();
        if(Active.Wall)Status.Text="Drag along a wall or use the arrows to switch walls. Turn on Footprints to see the wall guides.";
        if(FeatureFilter.SelectedIndex==2)Filter(this,e);
    }
    void Rotate(object sender,RoutedEventArgs e){
        if(Scene.Selected is not {} p||Active==null||!Active.Rules.CanRotate)return;
        int step=int.Parse((string)((Button)sender).Tag);
        if(Active.Wall){
            if(Scene.SnapWall(p,step:step) is {} target&&target!=p)Scene.Replace(target);
            else Status.Text="No other wall fits this piece. Drag along the current wall to move it.";
            return;
        }
        if(Active.Rotation=="directional")step=Math.Sign(step)*90+45-(p.Angle+45)%90;
        Scene.Replace(p with{Angle=(p.Angle+step+360)%360});
        syncing=true;Angle.SelectedIndex=Active.Facing(Scene.Selected!.Angle);syncing=false;Refresh();
    }
    void Pickup(object sender,RoutedEventArgs e){
        if(Scene.Selected!=null&&Book.Layout.Any(p=>p.Adjustment.ParentFurnishingId==Scene.Selected.Instance)){Status.Text="Move the decorations off this piece first.";return;}
        Book.Layout.RemoveAll(p=>ReferenceEquals(p,Scene.Selected));Scene.Selected=null;dirty=true;Refresh();
        if(FeatureFilter.SelectedIndex==2)Filter(this,e);
    }
    void Clear(object sender,RoutedEventArgs e){
        if(!Confirm("Remove all sample placements in this room? The catalogue will be kept."))return;
        Book.Layout.RemoveAll(p=>p.Room==Scene.Room?.Key);Scene.Selected=null;dirty=true;Refresh();
        if(FeatureFilter.SelectedIndex==2)Filter(this,e);
    }
    void ScalePiece(object sender,RoutedEventArgs e){
        var v=double.Parse((string)((Button)sender).Tag,CultureInfo.InvariantCulture);
        if(Active==null)return;
        bool locked=Ratio.IsChecked==true;Ratio.IsChecked=true;
        Wide.Text=Math.Clamp((int)Math.Round(Active.Width*v),5,1500).ToString();Ratio.IsChecked=locked;
    }
    void Match(object sender,RoutedEventArgs e){
        var menu=new ContextMenu{PlacementTarget=(Button)sender};
        foreach(var r in FurnitureBook.References){
            var item=new MenuItem{Header=$"{r.Name}  ·  {r.Width} × {r.Depth} cm"};
            item.Click+=(_,_)=>{Ratio.IsChecked=true;Wide.Text=r.Width.ToString();};
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }

    void UpdateDye(){
        if(syncing)return;
        double h=Hue.Value/60;
        byte Channel(int n){double x=(n+h)%6;return (byte)(255*(1-Math.Clamp(Math.Min(x,4-x),0,1)));}
        Band.Background=new SolidColorBrush(Color.FromRgb(Channel(5),Channel(3),Channel(1)));
        dyed.Clear();Refresh();
    }
    void Sample(object sender,MouseButtonEventArgs e){
        if(Active==null||Active.Reference||!sources.TryGetValue(Active.Image(Math.Max(0,Angle.SelectedIndex)),out var image))return;
        var at=e.GetPosition(Icon);
        double s=Math.Min(Icon.ActualWidth/image.PixelWidth,Icon.ActualHeight/image.PixelHeight);
        var x=(int)((at.X-Icon.ActualWidth/2)/s+image.PixelWidth/2);
        var y=(int)((at.Y-Icon.ActualHeight/2)/s+image.PixelHeight/2);
        if(x<0||y<0||x>=image.PixelWidth||y>=image.PixelHeight)return;
        var data=new byte[4];
        new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(x,y,1,1),data,4,0);
        double r=data[2],g=data[1],b=data[0],m=Math.Max(r,Math.Max(g,b)),d=m-Math.Min(r,Math.Min(g,b));
        if(data[3]<50||d<8){Status.Text="Pick a stronger colour away from shadows and outlines.";return;}
        Tabs.SelectedIndex=1;Hue.Value=(60*(m==r?(g-b)/d:m==g?2+(b-r)/d:4+(r-g)/d)+360)%360;
        Preview.IsChecked=true;UpdateDye();
    }
    DecorPiece Clone(DecorPiece p,string tag,string name){
        var copy=p.Copy();
        copy.Id=Book.Unique(p.Id[..Math.Min(78,p.Id.Length)]+"_"+tag);
        copy.Name=(p.Name.Length>74?p.Name[..74]:p.Name)+" · "+name;
        copy.RecipeId="";copy.VendorId="";copy.PriceGold=0;
        if(p.Reference){
            copy.Collection="Custom";
            foreach(var hash in p.Art.Where(h=>h!=""))Book.Store(FurnitureBook.Originals.Value.Images[hash]);
        }
        return copy;
    }
    void Duplicate(object sender,RoutedEventArgs e)=>Run(()=>{
        if(Active==null)return;
        var copy=Clone(Active,"copy","Copy");
        Book.Pieces.Add(copy);Select(copy);dirty=true;
    });
    internal void CreateColours(bool all){
        if(Active==null||Active.Reference)return;
        var source=Active;
        var added=new List<DecorPiece>();
        foreach(var (label,hex) in all?FurnitureBook.Colours:new[]{("Custom",Picker.Hex)}){
            var copy=Clone(source,label.ToLowerInvariant(),label);
            for(int side=0;side<4;side++)if(source.Art[side]!="")
                copy.Art[side]=Book.Store(FurnitureBook.Dye(sources[source.Art[side]],(int)Hue.Value,(int)Range.Value,hex));
            if(copy.Art.SequenceEqual(source.Art))continue;
            added.Add(copy);
        }
        if(added.Count==0){Status.Text="No matching colour. Sample a colour from the original artwork first.";return;}
        Book.Pieces.AddRange(added);
        var placement=Scene.Selected;
        if(placement!=null)Scene.Replace(placement with{Id=added[0].Id});
        Select(added[0]);dirty=true;
        Status.Text=$"Created {added.Count} variants. Vendor and recipe links stay with the original.";
    }
    void Variant(object sender,RoutedEventArgs e)=>Run(()=>CreateColours(false));
    void Palette(object sender,RoutedEventArgs e)=>Run(()=>CreateColours(true));
    byte[]? ReadPng(){
        var choice=new OpenFileDialog{Filter="Transparent PNG|*.png"};
        if(choice.ShowDialog()!=true)return null;
        if(new FileInfo(choice.FileName).Length>3145728)throw new InvalidDataException("Use a PNG under 3 MiB.");
        var data=File.ReadAllBytes(choice.FileName);FurnitureBook.Decode(data);return data;
    }
    void NewPiece(object sender,RoutedEventArgs e)=>Run(()=>{
        var data=ReadPng();if(data==null)return;
        var img=FurnitureBook.Decode(data);
        var p=new DecorPiece{Id=Book.Unique(FurnitureBook.Prefix+"custom"),Name="New furnishing",Rotation="upright",
            Category=TypeFilter.SelectedIndex>0?(string)TypeFilter.SelectedItem:"Decorations",
            Collection=Group.SelectedIndex>0&&(string)Group.SelectedItem!="Originals"?(string)Group.SelectedItem:"Custom",
            Depth=Math.Clamp((int)Math.Round(160d*img.PixelHeight/img.PixelWidth),5,1500),Art=[Book.Store(data),"","",""]};
        if(p.Wall)p.Mount();
        Book.Pieces.Add(p);Select(p);Tabs.SelectedIndex=0;dirty=true;
    });
    void ReplaceArt(object sender,RoutedEventArgs e)=>Run(()=>{
        if(Active==null||Active.Reference)return;
        var data=ReadPng();if(data==null)return;
        int side=Angle.SelectedIndex;
        Active.Art[side]=Book.Store(data);
        if(side>0)Mode.SelectedItem="directional";
        dyed.Clear();dirty=true;Refresh();Filter(this,e);
    });
    void ResetArt(object sender,RoutedEventArgs e){
        if(Active==null||Active.Reference||Angle.SelectedIndex<=0)return;
        Active.Art[Angle.SelectedIndex]="";dirty=true;Refresh();Filter(this,e);
    }
    void Delete(object sender,RoutedEventArgs e){
        if(Active!=null&&Book.Layout.Any(p=>p.Id==Active.Id&&Book.Layout.Any(q=>q.Adjustment.ParentFurnishingId==p.Instance))){
            Status.Text="Move the decorations off this design before deleting it.";return;
        }
        if(Active==null||Active.Reference||!Confirm("Remove "+Active.Name+" from this draft and all sample rooms?"))return;
        Book.Layout.RemoveAll(p=>p.Id==Active.Id);Book.Pieces.Remove(Active);dirty=true;Select(Book.Pieces.FirstOrDefault());
    }
    static bool Confirm(string text)=>MessageBox.Show(text,"Furniture & Decorations",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    internal bool CanLeave()=>!dirty||Confirm("Discard unsaved furniture and room samples? Choose No to return and save the draft.");
    void Open(object sender,RoutedEventArgs e)=>Run(()=>{
        Directory.CreateDirectory(folder);
        var picker=new OpenFileDialog{InitialDirectory=folder,Filter="Furniture library|*.furniture.json"};
        if(picker.ShowDialog()!=true||!CanLeave())return;
        var book=FurnitureBook.Open(picker.FileName);
        LoadBook(book);draft=picker.FileName;if(!dirty)Status.Text="Opened "+draft;
    });
    void CheckFields(){
        if(Active is {Reference:false}&& !PrecisionInputs())throw new InvalidDataException("Check the step and limits under Positioning.");
        if(Active is {} p&&!p.Reference&&(Key.Text.Trim()!=p.Id[FurnitureBook.Prefix.Length..]||
            !int.TryParse(Wide.Text,out int w)||w!=p.Width||!int.TryParse(Tall.Text,out int h)||h!=p.Depth||
            !int.TryParse(FootW.Text,out int fw)||fw!=p.FootprintWidthCm||!int.TryParse(FootD.Text,out int fd)||fd!=p.FootprintDepthCm||
            !int.TryParse(Lift.Text,out int lift)||lift!=p.LiftCm||!int.TryParse(Cost.Text,out int cost)||cost!=p.PriceGold))
            throw new InvalidDataException("Resolve the invalid number or duplicate ID before saving.");
    }
    internal void SaveForExport(){if(dirty)Write(draft);}
    void Write(string file){
        CheckFields();Directory.CreateDirectory(folder);Book.Save(file);draft=file;
        var release=Directory.CreateDirectory(Path.Combine(folder,"..","Release")).FullName;
        if(Book.Pieces.Count>0)Book.Stage(Path.Combine(release,"Furniture"));
        Book.Export(Path.Combine(release,"Furniture.server.json"));
        ContentFiles.WriteAtomic(Path.Combine(release,"Collection.furniture.json"),temp=>File.Copy(file,temp));
        dirty=false;
        Status.Text="Furniture draft saved  ·  "+file;
    }
    void Save(object sender,RoutedEventArgs e)=>Run(()=>Write(draft));
    void SaveAs(object sender,RoutedEventArgs e)=>Run(()=>{
        Directory.CreateDirectory(folder);
        var picker=new SaveFileDialog{InitialDirectory=folder,Filter="Furniture library|*.furniture.json",FileName="Collection.furniture.json"};
        if(picker.ShowDialog()==true)Write(picker.FileName);
    });
    void Export(object sender,RoutedEventArgs e)=>Run(()=>{
        CheckFields();
        var picker=new SaveFileDialog{Filter="Server definitions|*.json",FileName="Furniture.server.json"};
        if(picker.ShowDialog()!=true)return;
        if(picker.FileName.EndsWith(".furniture.json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Choose a different filename from your draft.");
        Book.Export(picker.FileName);Status.Text=$"Exported {Book.Pieces.Count} definitions. Server import support is required.";
    });
    void Stage(object sender,RoutedEventArgs e)=>Run(()=>{
        CheckFields();
        if(android==null)throw new InvalidDataException("Connect the Android project in Asset Library first.");
        if(Book.Pieces.Count==0)throw new InvalidDataException("An empty furniture library cannot replace the current catalogue.");
        int fallback=Book.Pieces.Count(p=>p.Rotation=="directional"&&p.Art.Any(string.IsNullOrEmpty));
        if(!Confirm($"Replace the permanent furniture pack sources with all {Book.Pieces.Count} designs? {fallback} designs use a front image for missing sides. Save the draft first. This does not publish."))return;
        var path=Path.Combine(android,"app","src","main","assets","furniture");
        if(Directory.Exists(path)){
            var backup=Path.Combine(folder,"Backups",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            foreach(var f in Directory.GetFiles(path,"*.json"))File.Copy(f,Path.Combine(backup,Path.GetFileName(f)));
        }
        Book.Stage(path);Status.Text="Client art staged. Review the interiors pack and media checksum before the next build. Server definitions export separately.";
    });
}
