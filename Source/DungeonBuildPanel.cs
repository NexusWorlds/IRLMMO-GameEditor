using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private readonly ComboBox buildPack=new(), buildFloor=new(), buildWall=new(), buildTrim=new();
        private readonly ComboBox roomDoor=new() {ItemsSource=Enum.GetValues<RoomOpening>(),SelectedIndex=0};
        private readonly TextBox roomName=new() {MaxLength=64};
        private readonly ComboBox routeWidth=Numbers(1,DungeonRoute.MaxWidth,2), scatterWidth=Numbers(1,32,5), scatterGap=Numbers(0,8,1);
        private readonly Slider scatterRate=new() {Minimum=1,Maximum=100,Value=15,IsSnapToTickEnabled=true,TickFrequency=1};
        private readonly CheckBox linePassage=new() {Content="Wall off empty space",IsChecked=true};
        private readonly CheckBox scatterSolid=new() {Content="Use each prop’s collision",IsChecked=true};
        private readonly CheckBox scatterMatch=new() {Content="Only on the chosen floor"};
        private readonly CheckBox floodSelection=new() {Content="Limit to selected rectangle"};
        private readonly WrapPanel scatterGallery=new();
        private readonly StackPanel roomFields=new(), corridorFields=new(), decorFields=new(), floodFields=new(), wallFields=new();
        private readonly Dictionary<Tool,Button> buildButtons=[];
        private bool loadingBuilder;
        private PaletteSheet? builderSheet;
        private Tool buildPage=Tool.Room;
        private TerrainBrush? BuildFloor => (buildFloor.SelectedItem as ComboBoxItem)?.Tag as TerrainBrush;
        private BuildingWall? BuildWall => (buildWall.SelectedItem as ComboBoxItem)?.Tag as BuildingWall;
        private TerrainBrush? BuildTrim => (buildTrim.SelectedItem as ComboBoxItem)?.Tag as TerrainBrush;
        private static ComboBox Numbers(int min,int max,int value) =>
            new() {ItemsSource=Enumerable.Range(min,max-min+1),SelectedItem=value};

        private FrameworkElement BuildConstructionPanel()
        {
            var content=new StackPanel {Margin=new Thickness(6,4,6,10)};
            var actions=new UniformGrid {Columns=2};
            void Add(Tool kind,string caption,string detail)
            {
                var button=EditButton(caption,()=>StartBuilder(kind));
                button.Margin=new Thickness(2);
                button.Padding=new Thickness(2,6,2,6);
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                button.ToolTip=detail;
                AutomationProperties.SetName(button,caption);
                actions.Children.Add(button);
                buildButtons[kind]=button;
            }
            Add(Tool.Room,"Smart room","Drag the outside rectangle. Floor, trim, walls and an opening are built together.");
            Add(Tool.Corridor,"Corridor","Click the start and finish, or drag between them. Escape cancels the start.");
            Add(Tool.Flood,"Flood fill","Click a tile to replace its connected material, including variations.");
            Add(Tool.Decorate,"Decorate","Drag to scatter the checked objects over clear floor.");
            content.Children.Add(actions);
            content.Children.Add(owner.Labeled("Artwork",buildPack));
            content.Children.Add(owner.Labeled("Floor",buildFloor));
            content.Children.Add(wallFields);
            wallFields.Children.Add(owner.Labeled("Wall style",buildWall));
            content.Children.Add(roomFields);
            roomFields.Children.Add(owner.Labeled("Floor trim",buildTrim));
            roomFields.Children.Add(owner.Labeled("Doorway",roomDoor));
            roomFields.Children.Add(owner.Labeled("Room name (optional)",roomName));
            roomFields.Children.Add(owner.Hint("Choose Smart room and drag the outer bounds. The opening is walkable. Add a gate separately for a locked door."));
            content.Children.Add(corridorFields);
            corridorFields.Children.Add(owner.Labeled("Clear width in tiles",routeWidth));
            corridorFields.Children.Add(linePassage);
            corridorFields.Children.Add(owner.Hint("Click inside each room or drag between them. The route can cut smart walls. Existing room floors stay in place. Esc clears the start."));
            content.Children.Add(floodFields);
            floodFields.Children.Add(floodSelection);
            floodFields.Children.Add(owner.Hint("Click inside a region. Stops at material changes, walls and blocking objects. For ponds, overlays or custom mixes, use Flood fill under Tiles."));
            content.Children.Add(decorFields);
            decorFields.Children.Add(PalettePair("Brush width",scatterWidth,"Spacing",scatterGap));
            var density=owner.Label("");
            void UpdateDensity() => density.Text=$"Density · {scatterRate.Value:0}%";
            scatterRate.ValueChanged+=(_,_)=>UpdateDensity();
            UpdateDensity();
            decorFields.Children.Add(density);
            decorFields.Children.Add(scatterRate);
            decorFields.Children.Add(scatterSolid);
            decorFields.Children.Add(scatterMatch);
            decorFields.Children.Add(owner.Hint("Check the props to mix. Spacing leaves clear tiles between footprints. Large pieces can extend beyond the brush."));
            var all=EditButton("All",()=>SetGallery(true));
            var none=EditButton("None",()=>SetGallery(false));
            decorFields.Children.Add(Buttons(all,none));
            decorFields.Children.Add(scatterGallery);
            buildPack.SelectionChanged+=(_,_) =>
            {
                if (loadingBuilder || buildPack.SelectedItem is not ComboBoxItem {Tag:PaletteSheet entry}) return;
                var active=tool;
                refreshing=true;
                packs.SelectedItem=entry.Pack;
                refreshing=false;
                LoadSheets(entry.Asset.Id);
                if (buildButtons.ContainsKey(active)) StartBuilder(active);
            };
            foreach (var control in new[]{buildFloor,buildWall,buildTrim,roomDoor,routeWidth})
                control.SelectionChanged+=(_,_) =>
                {
                    if (loadingBuilder) return;
                    hoveredEnd=null;
                    canvas.Construction=null;
                    canvas.InvalidateVisual();
                    if (tool==Tool.Flood && sidebarTabs.SelectedIndex==2) floodSet=BuildFloor;
                    roomDoor.IsEnabled=BuildWall!=null;
                };
            RefreshBuildPage();
            var page=Page(content);
            content.Margin=new Thickness(6,4,6,10);
            return page;
        }

        private void RefreshBuildPage()
        {
            if (buildButtons.ContainsKey(tool)) buildPage=tool;
            foreach (var (kind,button) in buildButtons)
            {
                button.FontWeight=kind==tool ? FontWeights.Bold : FontWeights.Normal;
                button.Background=kind==tool ? Brush("#A8E5D6") : Brush("#F5F8FA");
                button.Foreground = WebsiteTheme.Solid(0xE6EDF9);
            }
            wallFields.Visibility=buildPage is Tool.Room or Tool.Corridor ? Visibility.Visible : Visibility.Collapsed;
            roomFields.Visibility=buildPage==Tool.Room ? Visibility.Visible : Visibility.Collapsed;
            corridorFields.Visibility=buildPage==Tool.Corridor ? Visibility.Visible : Visibility.Collapsed;
            decorFields.Visibility=buildPage==Tool.Decorate ? Visibility.Visible : Visibility.Collapsed;
            floodFields.Visibility=buildPage==Tool.Flood ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetGallery(bool selected)
        {
            foreach (var check in scatterGallery.Children.OfType<CheckBox>()) check.IsChecked=selected;
        }

        private void RefreshBuildChoices(PaletteSheet? entry)
        {
            if (entry==null || builderSheet==entry) return;
            builderSheet=entry;
            loadingBuilder=true;
            try
            {
                foreach (var combo in new[]{buildPack,buildFloor,buildWall,buildTrim}) combo.Items.Clear();
                var sheets=availableArt.Where(p=>artLibrary.Sheet(p.Asset.Id) is { IsBaseArtwork:true })
                    .GroupBy(p=>(p.Pack,artLibrary.Sheet(p.Asset.Id)!.ColorNumber))
                    .Select(g=>g.OrderBy(p=>Math.Abs(p.Asset.TileWidth-paletteResolution)).First()).ToArray();
                foreach (var s in sheets.Concat(availableArt.Where(p=>p.Pack=="Custom")))
                {
                    var sheet=artLibrary.Sheet(s.Asset.Id);
                    var item=new ComboBoxItem {Tag=s,Content=sheet==null ? s.Asset.Name :
                        $"{s.Pack} · {sheet.ColorNumber} · {sheet.Width}px"};
                    buildPack.Items.Add(item);
                    if (s.Asset.Id==entry.Asset.Id) buildPack.SelectedItem=item;
                }
                void Option(ComboBox target,string label,object option,DungeonAsset art,int index)
                {
                    var row=new StackPanel {Orientation=Orientation.Horizontal};
                    row.Children.Add(new Image {Source=images.Tile(art,index),Width=26,Height=26,Margin=new Thickness(0,0,5,0)});
                    row.Children.Add(new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center,MaxWidth=164,
                        TextTrimming=TextTrimming.CharacterEllipsis});
                    target.Items.Add(new ComboBoxItem {Content=row,ToolTip=label,Tag=option});
                }
                foreach (var set in TerrainSets(entry.Asset).Where(t=>t.Layer==DungeonLayer.Floor && !t.Family.ImpassableTerrain))
                    Option(buildFloor,set.Family.Name,set,set.Art,Mix(set).Frames[0]);
                buildFloor.SelectedIndex=buildFloor.Items.Count>0 ? 0 : -1;
                buildWall.Items.Add(new ComboBoxItem {Content="No walls"});
                buildTrim.Items.Add(new ComboBoxItem {Content="No trim"});
                int color=artLibrary.Sheet(entry.Asset.Id)?.ColorNumber ?? 1;
                foreach (var s in sheets.GroupBy(p=>p.Pack).Select(g=>g.OrderByDescending(p=>
                    artLibrary.Sheet(p.Asset.Id)!.ColorNumber==color).First()).OrderByDescending(p=>p.Pack==entry.Pack)
                    .ThenByDescending(p=>p.Pack=="Town"))
                {
                    foreach (var family in artLibrary.Families(s.Asset).Where(f=>f.SmartWall).OrderByDescending(f=>f.HasWallProfile))
                        Option(buildWall,family.Name,new BuildingWall(s.Asset,family),s.Asset,family.Pattern![0][0]);
                    foreach (var set in TerrainSets(s.Asset).Where(t=>t.Layer==DungeonLayer.FloorOverlay))
                        Option(buildTrim,set.Family.Name,set,s.Asset,set.Border![0][0]);
                }
                buildWall.SelectedIndex=buildWall.Items.Count>1 ? 1 : 0;
                roomDoor.IsEnabled=BuildWall!=null;
                buildTrim.SelectedIndex=0;
                if (entry.Pack=="Dungeon")
                    buildTrim.SelectedItem=buildTrim.Items.OfType<ComboBoxItem>().FirstOrDefault(c=>c.Tag is TerrainBrush {Trim:true})
                        ?? buildTrim.Items[0];
                LoadGallery(entry);
            }
            finally { loadingBuilder=false; }
        }

        private void LoadGallery(PaletteSheet entry)
        {
            scatterGallery.Children.Clear();
            void Item(string name,int[][] pattern,bool solid,bool chosen)
            {
                var check=new CheckBox {Content=new Image {Source=PatternArtwork(entry.Asset,pattern,false),Width=50,Height=50},
                    Tag=new Decoration(name,PatternPieces(pattern,i=>artLibrary.Sheet(entry.Asset.Id)?.Sequences?.GetValueOrDefault(i)),solid), Margin=new Thickness(3),IsChecked=chosen,
                    VerticalContentAlignment=VerticalAlignment.Center,ToolTip=name+(solid ? " · blocks movement" : " · walkable")};
                AutomationProperties.SetName(check,name);
                scatterGallery.Children.Add(check);
            }
            foreach (var f in artLibrary.Families(entry.Asset))
            {
                if (f.Placeable && f.Pattern is { } pattern && f.Passage==null)
                    Item(f.Name,pattern,f.BlocksMovement,f.Name is "Little spruce" or "Winterberry" or "Snowy boulder" or
                        "Stone pedestal" or "East-facing street lamp" or "Tables and draped tables");
                if (f.Name is "Flowers, shrubs and mushrooms" or "Rocks and pebbles")
                    foreach (var i in f.Frames) Item($"{f.Name} #{i}",[[i]],i is 33 or 114 or 115,i is 34 or 130 or 131 or 114);
            }
            if (scatterGallery.Children.Count==0)
                scatterGallery.Children.Add(owner.Hint("Choose a pack with placeable objects."));
        }
    }
}
