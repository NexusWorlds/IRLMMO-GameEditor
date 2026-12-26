using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private readonly ComboBox terrainWidth = new() { ItemsSource = Enumerable.Range(1,32), SelectedIndex = 2 };
        private FrameworkElement ordinarySize = null!, smartSize = null!;
        private readonly UniformGrid terrainTools = new() { Columns = 2, Margin = new Thickness(0,4,0,3) };
        private Button quickTool = null!, manualReplace = null!;
        private Button terrainButton = null!, fillButton = null!, mixButton = null!;
        private readonly Dictionary<string,TerrainBrush[]> terrainSets = [];
        private readonly Dictionary<TerrainBrush,(int[] Frames,int Percent)> mixes = [];
        private TerrainBrush? terrain;
        private int WidthInTiles => (int)(terrainWidth.SelectedItem ?? 1);

        private FrameworkElement BuildTerrainTools()
        {
            Button Add(string name, string tip, Action run)
            {
                var button = EditButton(name,run);
                button.ToolTip = tip;
                button.Padding = new Thickness(2,5,2,5);
                button.Margin = new Thickness(2);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                terrainTools.Children.Add(button);
                return button;
            }
            quickTool = EditButton("Stretch span",() =>
            {
                if (Family?.SmartWall == true) UseSmartWall();
                else if (Family?.SmartPerimeter == true) UsePerimeter();
                else UsePatternObject();
            });
            quickTool.Visibility = Visibility.Collapsed;
            terrainButton = Add("Smart path","Drag to paint and reconnect edges. Set width above the tabs.",ActivateTerrain);
            mixButton = Add("Variations","Choose the base tile, allowed variants and how often to use them.",ConfigureMix);
            Add("Select rectangle","Drag a rectangle on the map, then choose a set and fill it.",SelectMapArea);
            fillButton = Add("Fill selection","Replace only the selected terrain layer. Repeat for a new mix.",FillTerrain);
            Add("Flood fill","Fill a connected region of the clicked material. Walls and blocking objects stop the fill.",() =>
            {
                if (terrain==null) return;
                floodSet=terrain;
                layer.SelectedValue=terrain.Layer;
                Mode(Tool.Flood);
            });
            Add("Replace…","Choose this destination, then sample a source on the map.",BeginReplacement);
            manualReplace=EditButton("Replace matching tiles…",BeginReplacement);
            AutomationProperties.SetName(terrainWidth,"Smart brush width in tiles");
            terrainWidth.ToolTip = "Width in tiles. Even brushes extend one extra tile to the right and bottom.";
            terrainWidth.SelectionChanged += (_,_) =>
            {
                if (tool != Tool.Terrain) return;
                status.Text = TerrainHint();
                UpdateTilePreview();
            };
            return terrainTools;
        }

        private TerrainBrush[] TerrainSets(DungeonAsset art)
        {
            if (!terrainSets.TryGetValue(art.Id,out var sets))
            {
                sets = artLibrary.Families(art).Select(f => TerrainBrush.Create(art,f)).OfType<TerrainBrush>().ToArray();
                foreach (var set in sets)
                    set.Extra = Project.Assets.FirstOrDefault(a => a.Name == set.SheetName && a.Columns == set.Columns && a.Count == TerrainBrush.Bank*set.Phases);
                terrainSets[art.Id] = sets;
            }
            return sets;
        }

        private void SampleTerrain(DungeonCell cell)
        {
            if (map == null || canvas.Playtest != null || strokeInProgress) return;
            var styles = Project.Assets.Where(a=>artLibrary.Sheet(a.Id)!=null).SelectMany(TerrainSets).ToArray();
            foreach (var level in new[] { Layer, DungeonLayer.Walls, DungeonLayer.FloorOverlay,
                         DungeonLayer.Floor, DungeonLayer.Shadows, DungeonLayer.Props }.Distinct())
            {
                var tile = map.GetTile(cell,level);
                if (tile?.WallFaceOf is { } anchor) tile = map.GetTile(anchor,level);
                if (tile?.AssetId == null) continue;
                var candidates = styles.Where(s=>s.Matches(tile)).ToArray();
                var style = candidates.FirstOrDefault();
                // Sandy and grassy banks share open water. Find the nearest distinguishing shore.
                if (candidates.Length > 1)
                {
                    var nearest = int.MaxValue;
                    foreach (var t in map.Tiles)
                    {
                        var distance = Math.Abs(t.Cell.X-cell.X)+Math.Abs(t.Cell.Y-cell.Y);
                        if (t.Layer != level || distance >= nearest) continue;
                        var distinct = candidates.Where(s=>s.Matches(t)).ToArray();
                        if (distinct.Length != 1) continue;
                        nearest = distance;
                        style = distinct[0];
                    }
                }
                var id = style?.Art.Id ?? tile.AssetId;
                var source = availableArt.FirstOrDefault(a=>a.Asset.Id==id);
                if (source == null) continue;
                var sheet = artLibrary.Sheet(id);
                var pack = sheet?.BaseSeries == "Shadows" && source.Pack == "Interior" && !tile.ShadowOverWalls
                    ? "Dungeon" : source.Pack;
                if (sheet != null) paletteResolution = sheet.Width;
                refreshing = true;
                packs.SelectedItem = pack;
                refreshing = false;
                LoadSheets(id);
                var family = sheetFamilies.FirstOrDefault(f=>
                    (f.PaletteArtwork ?? (assets.SelectedItem as PaletteSheet)?.Asset)?.Id == id &&
                    (style != null ? f.Name == style.Family.Name :
                     tile.WallFamily != null ? f.Name == tile.WallFamily : f.Frames.Contains(tile.Index)));
                if (family == null) continue;
                categories.SelectedItem = family.Category;
                matchingSets.SelectedItem = family;
                sidebarTabs.SelectedIndex = 1;
                layer.SelectedValue = level;
                if (sheet?.AnimationFor(tile.Index) != null) animateEffects.IsChecked = tile.Animation != null;
                if (style != null && terrain != null) ActivateTerrain();
                else if (family.SmartWall) UseSmartWall();
                else
                {
                    frames.SelectedIndex = Array.IndexOf(family.Frames,tile.Index);
                    Mode(Tool.Paint);
                }
                return;
            }
            status.Text = "No tile to sample here.";
        }

        private void RefreshTerrainTools()
        {
            terrain = Art is { } art && Family is { } family
                ? TerrainSets(art).FirstOrDefault(b => b.Family.Name == family.Name ||
                    b.Family.FillPattern?.Name == family.Name || b.Border != null && family.Frames.All(b.Fills.Contains))
                : null;
            quickTool.Visibility = terrain == null && Family is { } f &&
                (f.SmartWall || f.SmartPerimeter || f.Placeable && f.Pattern != null) ? Visibility.Visible : Visibility.Collapsed;
            quickTool.Content = Family?.SmartWall == true ? "Smart wall" : Family?.SmartPerimeter == true
                ? "Stretch span" : "Place as object";
            quickTool.ToolTip = Family?.SmartWall == true ? "Drag to connect wall pieces and corners."
                : Family?.SmartPerimeter == true ? "Drag along the span to repeat the middle and keep the ends."
                : "Place the complete set as one movable object.";
            manualReplace.Visibility=terrain==null && Family!=null ? Visibility.Visible : Visibility.Collapsed;
            terrainTools.Visibility = terrain == null ? Visibility.Collapsed : Visibility.Visible;
            frames.SelectionMode = terrain is { Border:null } ? SelectionMode.Extended : SelectionMode.Single;
            frames.ToolTip = terrain is { Border:null }
                ? "Ctrl-click ground tiles to mix exactly those frames, or use the set's default mix." : null;
            if (terrain == null) return;
            terrainButton.Content = terrain.Trim ? "Smart trim" : terrain.Border == null ? "Smart paint" :
                terrain.Layer == DungeonLayer.Shadows ? "Smart shadow" :
                terrain.Layer == DungeonLayer.Walls ? terrain.Family.Category == "Cliffs" ? "Smart cliff" : "Smart panel" :
                terrain.Family.Category is "Shorelines" or "Water" || terrain.Family.FillPattern != null ||
                terrain.Family.AnimatedSheet != null ? "Smart pond" :
                terrain.Layer == DungeonLayer.FloorOverlay ? "Smart border" : "Smart path";
            RefreshMixButton(terrain);
            RefreshTerrainSelection();
        }

        private void RefreshMixButton(TerrainBrush set)
        {
            mixButton.Visibility = MixOptions(set).Length > 1 || set.Family.FillPattern != null ? Visibility.Visible : Visibility.Collapsed;
            mixButton.Content = $"Mix {Mix(set).Percent}%";
            mixButton.ToolTip = set.Family.FillPattern is { } detail ? $"Adjust {detail.Name} inside the shoreline." :
                "Choose the base tile, allowed variants and how often to use them.";
        }

        private int[] MixOptions(TerrainBrush set) => set.Border != null ? set.Fills :
            set.Family.Category == "Custom" ? Mix(set).Frames : set.Fills.Union(Mix(set).Frames).ToArray();

        private void PickGroundFrames()
        {
            if (terrain is not { Border:null } set) return;
            var chosen = frames.SelectedItems.OfType<ListBoxItem>().Select(item=>(int)item.Tag).ToArray();
            if (chosen.Length == 0) return;
            mixes[set] = (chosen,chosen.Length == 1 ? 0 : (int)Math.Round(100.0*(chosen.Length-1)/chosen.Length));
            RefreshMixButton(set);
        }

        private void RefreshTerrainSelection()
        {
            if (fillButton == null) return;
            fillButton.IsEnabled = selectionArea != null && map != null && canvas.Playtest == null && !strokeInProgress;
            fillButton.Content = selectionArea is { } a ? $"Fill {a.Width} × {a.Height}" : "Fill selection";
        }

        private (int[] Frames,int Percent) Mix(TerrainBrush set) =>
            mixes.TryGetValue(set,out var saved) ? saved : (set.Fills,set.Family.Terrain?.Chance ?? 30);

        private void ConfigureMix()
        {
            if (terrain is not { } set) return;
            var mix = Mix(set);
            var dialog = new Window { Owner = owner, Title = set.Family.Name + " • Ground mix",
                WindowStartupLocation = WindowStartupLocation.CenterOwner, SizeToContent = SizeToContent.Height,
                Width = 390, ResizeMode = ResizeMode.NoResize, Background = WebsiteTheme.Card };
            var panel = new StackPanel { Margin = new Thickness(16) };
            var detail = set.Family.FillPattern;
            if (detail?.Pattern is { } pattern)
            {
                panel.Children.Add(owner.Label(detail.Name));
                panel.Children.Add(new Image { Source=PatternArtwork(set.Art,pattern), Height=142, Margin=new Thickness(0,6,0,8) });
                panel.Children.Add(owner.Hint($"Each reflection needs {pattern[0].Length} × {pattern.Length} interior tiles. " +
                    "The mix rounds up to whole patches. Set 0% for plain ice."));
            }
            else panel.Children.Add(owner.Hint("Pick a base with the circle. Tick the other tiles to scatter. Edges and corners are automatic."));
            var options = new UniformGrid { Columns = 4 };
            var choices = new List<(int Frame,RadioButton Base,CheckBox Use)>();
            foreach (int index in detail == null ? MixOptions(set) : Array.Empty<int>())
            {
                var card = new StackPanel { Margin = new Thickness(4,8,4,2) };
                var image = new Image { Width=64, Height=64, Source=images.Tile(set.Art,index), Cursor=Cursors.Hand };
                var basis = new RadioButton { GroupName="Base", IsChecked=index==mix.Frames[0], ToolTip=$"Use #{index} as the base" };
                var use = new CheckBox { Content=$"{index}", IsChecked=mix.Frames.Contains(index), ToolTip="Include in random mix" };
                image.MouseLeftButtonDown += (_,_) => basis.IsChecked=true;
                basis.Checked += (_,_) => { use.IsChecked=true; use.IsEnabled=false; };
                basis.Unchecked += (_,_) => use.IsEnabled=true;
                use.IsEnabled = basis.IsChecked != true;
                card.Children.Add(image);
                card.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { basis,use } });
                options.Children.Add(card);
                choices.Add((index,basis,use));
            }
            if (detail == null)
                panel.Children.Add(new ScrollViewer { Content=options, MaxHeight=310, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            var caption = owner.Label("");
            var chance = new Slider { Minimum=0, Maximum=100, TickFrequency=5, IsSnapToTickEnabled=true, Value=mix.Percent,
                Margin = new Thickness(0,6,0,14) };
            void Label() => caption.Text = detail == null ? $"Base {100-chance.Value:0}%     Variations {chance.Value:0}%"
                : $"{detail.Name}   {chance.Value:0}%";
            chance.ValueChanged += (_,_) => Label();
            Label();
            panel.Children.Add(caption);
            panel.Children.Add(chance);
            var apply = owner.Button("Apply mix",() => dialog.DialogResult=true);
            apply.IsDefault=true;
            panel.Children.Add(Buttons(apply,new Button { Content="Cancel", IsCancel=true }));
            dialog.Content=panel;
            if (dialog.ShowDialog()!=true) return;
            var frames = choices.Where(c=>c.Use.IsChecked==true).OrderByDescending(c=>c.Base.IsChecked==true)
                .Select(c=>c.Frame).ToArray();
            mixes[set]=detail != null ? (set.Fills,(int)chance.Value) : (frames,frames.Length==1 ? 0 : (int)chance.Value);
            RefreshMixButton(set);
            ActivateTerrain();
        }

        private string TerrainHint() => $"{terrain?.Family.Name} • {WidthInTiles} tiles wide. Ctrl locks direction. Right-click to sample." +
            (terrain?.CanRemove == true ? terrain.Layer != DungeonLayer.Floor
                ? " Shift-drag removes this material." : " Shift-drag restores the pack's base ground." : "");

        private void ActivateTerrain()
        {
            if (terrain == null || canvas.Playtest != null) return;
            layer.SelectedValue = terrain.Layer;
            Mode(Tool.Terrain);
        }

        private void UpdateTerrainMode()
        {
            bool active = tool == Tool.Terrain;
            smartSize.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            ordinarySize.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
            terrainButton.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            canvas.TerrainPreview = null;
            canvas.TerrainOutline = null;
            canvas.InvalidateVisual();
        }

        private TerrainStroke StartTerrain(TerrainBrush set,bool remove,DungeonDefinition? draft=null,int? seed=null)
        {
            var styles = Project.Assets.Where(a=>artLibrary.Sheet(a.Id)!=null).Append(set.Art)
                .DistinctBy(a=>a.Id).SelectMany(TerrainSets).Where(s=>s.Layer==set.Layer && s.Border!=null).ToArray();
            var mix = Mix(set);
            var ground = set.Family.AnimatedSheet != null ? (assets.SelectedItem as PaletteSheet)?.Asset : null;
            return new TerrainStroke(draft ?? map!,set,images,styles,WidthInTiles,mix.Frames,mix.Percent,remove,seed ?? Random.Shared.Next(),
                animateEffects.IsChecked == true,ground,Equals(packs.SelectedItem,"Interior"),
                Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        }

        private void DragTerrain(DungeonCell cell,bool first)
        {
            if (terrain == null || map == null) return;
            try
            {
                if (first || canvas.TerrainPreview == null)
                    canvas.TerrainPreview = StartTerrain(terrain,terrain.CanRemove && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                canvas.TerrainPreview.Drag(cell);
                canvas.TerrainOutline = TerrainBrush.Footprint(canvas.TerrainPreview.Tip ?? cell,WidthInTiles);
                canvas.InvalidateVisual();
            }
            catch (Exception e) when (IsFileError(e)) { canvas.TerrainPreview=null; status.Text=e.Message; }
        }

        private void CommitTerrain(TerrainStroke stroke)
        {
            if (stroke.Pending.Count != 0)
            {
                stroke.Commit(Project);
                Changed();
            }
            status.Text = $"{(tool==Tool.Flood ? floodSet : terrain)?.Family.Name} • {stroke.Count} tiles" +
                (stroke.Skipped > 0 ? $" • skipped {stroke.Skipped} protected or missing floor tiles" : "") +
                ". " + (tool == Tool.Terrain ? "Drag to continue." : "Fill again to shuffle.");
        }

        private void FillTerrain()
        {
            if (map == null || terrain == null || canvas.Playtest != null || strokeInProgress || selectionArea is not { } area) return;
            CommitHistory();
            ActivateTerrain();
            try
            {
                var stroke = StartTerrain(terrain,false);
                stroke.Add(TerrainBrush.Cells(area));
                CommitTerrain(stroke);
            }
            catch (Exception e) when (IsFileError(e)) { status.Text=e.Message; }
        }
    }
}
