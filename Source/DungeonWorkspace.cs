using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private DungeonProject dungeonProject = new();
    private FrameworkElement? dungeonWorkspace;
    private const int DungeonSection = 6;
    private Action<DungeonDefinition>? openDungeonRecord;
    private Action? rememberMapView;

    private FrameworkElement BuildDungeonWorkspace()
    {
        var workspace = new DungeonWorkspace(this);
        openDungeonRecord = workspace.OpenMapRecord;
        return workspace.View;
    }

    private sealed partial class DungeonWorkspace
    {
        private enum Tool { Select, Paint, Erase, Entrance, Exit, Place, MoveObject, RuleDestination, Pattern, SmartWall, Perimeter,
            PlacePattern, PlaceAnimated, SelectArea, MoveArea, PasteArea, Terrain, Room, Corridor, Flood, Decorate, Replace, ArenaProp, ProjectSite, WorldEvent, StoryArea, Waypoint, WaypointTile }

        private readonly MainWindow owner;
        private DungeonProject Project => owner.dungeonProject;
        private readonly DungeonImages images = new(Path.Combine(AppContext.BaseDirectory, "dungeon-assets"));
        private readonly DungeonCanvas canvas = new();
        private readonly ComboBox maps = new() { MinWidth=210,MaxWidth=320,IsTextSearchEnabled=true,
            ToolTip="Type the start of a map name to find it. All release stages are included." };
        private readonly MapViews views=MapViews.Load();
        private DungeonDefinition? queuedMap;
        private void SaveMapView(){
            if(map!=null && canvas.Dungeon==map && canvas.ActualWidth>60 && canvas.ActualHeight>60)
                views.Remember(map.Id,canvas.Position);
        }
        private readonly ComboBox layer = new()
        {
            ItemsSource = new[] { DungeonLayer.Floor, DungeonLayer.FloorOverlay, DungeonLayer.Shadows, DungeonLayer.Walls, DungeonLayer.Props }
                .Select(value => new LayerChoice(value, LayerName(value))).ToArray(),
            DisplayMemberPath = nameof(LayerChoice.Name), SelectedValuePath = nameof(LayerChoice.Layer), SelectedIndex = 0
        };
        private readonly ComboBox brush = new() { ItemsSource = new[] { "1 × 1", "3 × 3", "7 × 7" }, SelectedIndex = 0 };
        private readonly ComboBox assets = new() { DisplayMemberPath = nameof(PaletteSheet.Label) };
        private readonly ListBox frames = new()
        {
            Background = WebsiteTheme.Card, BorderThickness = new Thickness(0)
        };
        private readonly ComboBox thumbnailSize = new()
        {
            ItemsSource = new[] { 48d, 64d, 88d, 112d }, SelectedIndex = 0, ItemStringFormat = "{0} px"
        };
        private readonly Image tilePreview = new() { Width = 116, Height = 116, Stretch = Stretch.Uniform };
        private readonly TextBlock tileDetails = new() { Foreground = WebsiteTheme.Solid(0xD6E5EB), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock status;
        private readonly ContentControl inspector = new();
        private readonly ComboBox objects = new();
        private readonly List<Button> editButtons = [];
        private readonly Button fight;
        private readonly Button preview;
        private readonly WrapPanel playtestTools;
        private readonly Button undo;
        private readonly Button redo;
        private readonly Button deleteDungeon;
        private readonly Dictionary<string, DungeonEditHistory> histories = new(StringComparer.Ordinal);
        private bool strokeInProgress;
        private bool historyPending;
        private readonly Button linkMaps;
        private DungeonDefinition? map;
        private DungeonCell? selected;
        private DungeonObject? selectedObject;
        private DungeonRule? activeRule;
        private DungeonObjectKind placement;
        private bool placePickup;
        private ContentRecord? placementRecord;
        private DungeonObject? templateToPlace;
        private DungeonObject? copiedEnemy;
        private string? activeEncounterId;
        private readonly HashSet<string> pickedEnemies = new(StringComparer.Ordinal);
        private Tool tool;
        private int frame;
        private bool refreshing;
        private int inspectorTab;
        private string? lastAndroidDirectory;
        private Dictionary<string, AuditVisual>? creatures;
        private readonly HashSet<ContentRecord> pendingPortraits=[];
        private readonly Dictionary<ContentRecord, ImageSource?> portraits = [];
        private readonly Dictionary<DungeonObject, (ContentRecord? Record, ImageSource? Image)> placedPortraits = [];
        internal FrameworkElement View { get; }

        internal DungeonWorkspace(MainWindow owner)
        {
            this.owner = owner;
            status = owner.Hint("Create a dungeon or choose an example under Tools → Workshops.");
            status.Margin = new Thickness(10, 4, 10, 6);
            var root = new DockPanel { Background = WebsiteTheme.Card, LastChildFill = true };
            undo = MapControl("Undo", "Undo map edit (Ctrl+Z)", () => RestoreHistory(false));
            redo = MapControl("Redo", "Redo map edit (Ctrl+Y or Ctrl+Shift+Z)", () => RestoreHistory(true));
            root.PreviewKeyDown += HandleHistoryKey;
            var top = new WrapPanel { Margin = new Thickness(8, 4, 8, 0) };
            top.Children.Add(maps);
            top.Children.Add(owner.Button("Arena queues…",()=>owner.ManageQueues()));
            top.Children.Add(owner.Button("+ New Map", NewMap));
            deleteDungeon = owner.Button("Delete map", DeleteCurrentDungeon);
            top.Children.Add(deleteDungeon);
            linkMaps=MapControl("Linked maps","Create, check, move or repair two-way travel markers.",EditTravel);
            top.Children.Add(linkMaps);
            top.Children.Add(owner.Button("Validate", Validate));
            preview = owner.Button("Playtest", Preview);
            fight = owner.Button("Resolve fight", () => { canvas.Playtest?.ResolveFight(); UpdateTest(); canvas.Focus(); });
            fight.Visibility = Visibility.Collapsed;
            top.Children.Add(preview);
            top.Children.Add(fight);
            playtestTools = Buttons(owner.Button("Jump to…", ChoosePlaytestDestination),
                owner.Button("Restart checkpoint", RestartPlaytestCheckpoint), owner.Button("Rule log", ShowPlaytestLog), owner.Button("Journal",PreviewJournal));
            playtestTools.Margin = new Thickness(0);
            playtestTools.Visibility = Visibility.Collapsed;
            top.Children.Add(playtestTools);
            top.Children.Add(exportMap=owner.Button("Export map", Export));
            top.Children.Add(owner.Button("Sync catalogue",()=>owner.ConnectToServerClick(this,new RoutedEventArgs())));
            top.Children.Add(sendMap=owner.Button("Send to Test", SendToTest));
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            DockPanel.SetDock(status, Dock.Bottom);
            root.Children.Add(status);

            var layout = new Grid { Margin = new Thickness(8, 3, 8, 5) };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(288), MinWidth = 224 });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 120 });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            layout.Children.Add(BuildSidebar());
            var splitter = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                HorizontalAlignment = HorizontalAlignment.Stretch, Background = WebsiteTheme.Card
            };
            Grid.SetColumn(splitter, 1);
            layout.Children.Add(splitter);
            var mapView = BuildMapView();
            Grid.SetColumn(mapView, 2);
            layout.Children.Add(mapView);
            Grid.SetColumn(inspector, 3);
            layout.Children.Add(inspector);
            root.Children.Add(layout);
            View = root;

            images.RescueSource = RescueSource;
            canvas.Artwork = (id, index) => images.Tile(canvas.TerrainPreview?.Artwork.GetValueOrDefault(id)
                ?? canvas.Construction?.Assets.Assets.FirstOrDefault(a=>a.Id==id)
                ?? (canvas.Scatter?.Art.Id==id ? canvas.Scatter.Art : null)
                ?? Project.Assets.FirstOrDefault(asset => asset.Id == id), index);
            canvas.ActorImage = obj =>
            {
                if (obj.Display is {} display) return images.RescueSprite(display,owner.working);
                if (placedPortraits.TryGetValue(obj, out var cached))
                    return cached.Image;
                var record = RecordFor(obj);
                // Decode uncached actors at background dispatcher priority. Input and the
                // map list stay responsive while a large scene first comes into view.
                if(record!=null&&canvas.IsLoaded&&canvas.Playtest==null&&!portraits.ContainsKey(record)){
                    if(pendingPortraits.Add(record))canvas.Dispatcher.InvokeAsync(()=>{
                        pendingPortraits.Remove(record);
                        if(!canvas.IsLoaded || maps.IsDropDownOpen || canvas.Dungeon?.Objects.Contains(obj)!=true)return;
                        Portrait(record);
                        canvas.InvalidateVisual();
                    },DispatcherPriority.Background);
                    return null;
                }
                var image = record is null ? null : Portrait(record);
                placedPortraits[obj] = (record, image);
                return image;
            };
            canvas.PressCell = OnCell;
            canvas.SampleCell = SampleTerrain;
            canvas.HoverCell = cell =>
            {
                if (tool is Tool.Decorate or Tool.Corridor) { HoverBuilder(cell); return; }
                if (tool != Tool.Terrain) { PreviewAreaDestination(cell); return; }
                canvas.TerrainOutline = map?.Contains(cell) == true ? TerrainBrush.Footprint(cell,WidthInTiles) : null;
                canvas.InvalidateVisual();
            };
            canvas.MouseLeave += (_, _) =>
            {
                ClearAreaDestination();
                if (waitingForEnd && !strokeInProgress) {canvas.Construction=null;hoveredEnd=null;}
                canvas.TerrainOutline = null;
                canvas.InvalidateVisual();
            };
            canvas.BeginStroke = BeginMapStroke;
            canvas.FinishStroke = FinishMapStroke;
            canvas.Walk = delta => { canvas.Playtest?.Move(delta); UpdateTest(); };
            maps.DisplayMemberPath = nameof(DungeonDefinition.Name);
            VirtualizingPanel.SetIsVirtualizing(maps,true);
            VirtualizingPanel.SetVirtualizationMode(maps,VirtualizationMode.Recycling);
            maps.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            maps.SelectionChanged+=(_,_)=>{
                if(refreshing||maps.SelectedItem is not DungeonDefinition chosen)return;
                queuedMap=chosen;
                if(!maps.IsDropDownOpen)ApplySelection();
            };
            maps.DropDownClosed+=(_,_)=>ApplySelection();
            void ApplySelection(){
                var chosen=queuedMap;
                queuedMap=null;
                if(chosen!=null&&chosen!=map&&maps.SelectedItem==chosen)SelectMap(chosen);
            }
            View.Unloaded+=(_,_)=>SaveMapView();
            owner.rememberMapView=SaveMapView;
            layer.SelectionChanged += (_, _) =>
            {
                if ((tool == Tool.Terrain && Layer != terrain?.Layer) ||
                    (tool == Tool.SmartWall && Layer != DungeonLayer.Walls) ||
                    (tool == Tool.Perimeter && Family?.PreferredLayer is { } preferred && Layer != preferred))
                    Mode(Tool.Paint);
                if (inspectorTab == 1 && canvas.Playtest is null)
                    RenderInspector();
            };
            View.Loaded += (_, _) =>
            {
                images.ClearRescueSprites();
                portraits.Clear();
                placedPortraits.Clear();
                if (map is not null)
                    canvas.InvalidateVisual();
            };
            maps.DropDownOpened+=(_,_)=>animationTimer.Stop();
            maps.DropDownClosed+=(_,_)=>{if(View.IsLoaded){animationTimer.Start();canvas.InvalidateVisual();}};
            ConfigurePalette();
            RefreshMaps(Project.Dungeons.FirstOrDefault(m=>m.Id==views.Last)??Project.Dungeons.FirstOrDefault());
        }

        private DungeonLayer Layer => (DungeonLayer)(layer.SelectedValue ?? DungeonLayer.Floor);
        private static string LayerName(DungeonLayer value) => value == DungeonLayer.FloorOverlay ? "Floor overlay" : value.ToString();
        private sealed record LayerChoice(DungeonLayer Layer, string Name);
        private DungeonAsset? Art => Family?.PaletteArtwork ?? (assets.SelectedItem as PaletteSheet)?.Asset;
        private string Id() => Guid.NewGuid().ToString("N");

        private Button EditButton(string text, Action click)
        {
            var button = owner.Button(text, click);
            editButtons.Add(button);
            return button;
        }

        private void MarkDraftChanged()
        {
            owner.draftDirty = true;
            canvas.InvalidateVisual();
        }

        private void Changed(bool deferHistory = false)
        {
            if (tool==Tool.Replace && canvas.Construction!=null) Mode(Tool.Select);
            canvas.InteractivePreview = null;
            MarkDraftChanged();
            historyPending = true;
            if (strokeInProgress)
                return;
            if (deferHistory)
                UpdateEditingControls();
            else
                CommitHistory();
        }

        private DungeonEditHistory? History => map is null ? null : histories.GetValueOrDefault(map.Id);

        private void BeginMapStroke()
        {
            if (map is null || canvas.Playtest is not null)
                return;
            CommitHistory();
            strokeInProgress = true;
            UpdateEditingControls();
        }

        private void FinishMapStroke(bool commitPerimeter)
        {
            if (!strokeInProgress)
                return;
            if (tool == Tool.SelectArea)
                FinishAreaSelection(commitPerimeter);
            else if (tool == Tool.Perimeter)
                CompletePerimeter(commitPerimeter);
            else if (tool is Tool.Room or Tool.Corridor or Tool.Decorate)
                FinishBuilder(commitPerimeter);
            else if (canvas.TerrainPreview is { } stroke)
            {
                canvas.TerrainPreview = null;
                if (commitPerimeter) CommitTerrain(stroke);
                canvas.InvalidateVisual();
            }
            strokeInProgress = false;
            CommitHistory();
            UpdateEditingControls();
        }

        private void CommitHistory()
        {
            if (strokeInProgress || !historyPending || map is null)
                return;
            if (!liveUpdate && liveShadows.IsChecked==true) RefreshShadows(false,null);
            if (showRoutes.IsChecked==true) RefreshConnectivity();
            History?.Record(map);
            historyPending = false;
            UpdateEditingControls();
        }

        private Button exportMap=null!,sendMap=null!;
        private void UpdateEditingControls()
        {
            RefreshTerrainSelection();
            var available = !strokeInProgress && canvas.Playtest is null;
            undo.IsEnabled = available && (historyPending || History?.CanUndo == true);
            redo.IsEnabled = available && !historyPending && History?.CanRedo == true;
            deleteDungeon.IsEnabled = available && map is not null;
            deleteDungeon.Content=map!=null&&owner.State.Maps.ContainsKey(map.Id)?"Revert map":"Delete map";
            linkMaps.Visibility=exportMap.Visibility=sendMap.Visibility=map?.Arena==null?Visibility.Visible:Visibility.Collapsed;
            linkMaps.IsEnabled=available&&map!=null&&map.Arena==null;
            if(linkMaps.IsEnabled){
                int issues=MapTravel.Routes(map!,Project).Count(r=>r.Issue()!=null);
                linkMaps.Content=issues==0?"Linked maps":$"Linked maps ({issues} to fix)";
            }else linkMaps.Content="Linked maps";
        }

        private void HandleHistoryKey(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBoxBase or PasswordBox ||
                canvas.Playtest is not null || strokeInProgress || map is null)
                return;
            switch (e.Key, Keyboard.Modifiers)
            {
                case (Key.Escape, ModifierKeys.None) when buildButtons.ContainsKey(tool) || tool==Tool.Replace || stamping!=null:
                    Mode(Tool.Select);
                    break;
                case (Key.C, ModifierKeys.Control) when inspectorTab == RoomsTab && selectionArea is not null:
                    CopySelectedArea();
                    break;
                case (Key.V, ModifierKeys.Control) when inspectorTab == RoomsTab && copiedArea is not null:
                    Mode(Tool.PasteArea);
                    break;
                case (Key.C, ModifierKeys.Control) when selectedObject?.Kind == DungeonObjectKind.Enemy:
                    CopyEnemy(selectedObject);
                    break;
                case (Key.V, ModifierKeys.Control) when copiedEnemy is not null && map.CombatTools:
                    PlaceEnemyTemplate(copiedEnemy);
                    break;
                case (Key.Z, ModifierKeys.Control):
                    RestoreHistory(false);
                    break;
                case (Key.Y, ModifierKeys.Control):
                case (Key.Z, ModifierKeys.Control | ModifierKeys.Shift):
                    RestoreHistory(true);
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        private void RestoreHistory(bool forward)
        {
            if (strokeInProgress || canvas.Playtest is not null || map is null || History is not { } history)
                return;
            CommitHistory();
            // A paired edit is safe to undo only when it is next in both map histories.
            if(history.Related(forward) is {} linked){
                int otherIndex=Project.Dungeons.FindIndex(x=>x.Id==linked.Map);
                if(otherIndex<0||!histories.TryGetValue(linked.Map,out var other)||
                   other.Related(forward) is not {} partner||partner.Pair!=linked.Pair||partner.Map!=map.Id){
                    var name=otherIndex<0?linked.Map:Project.Dungeons[otherIndex].Name;
                    status.Text=$"Linked maps must change together. Check the edit history of {name} first. Both maps are unchanged.";
                    return;
                }
                Project.Dungeons[otherIndex]=(forward?other.Redo():other.Undo())!;
            }
            var restored = forward ? history.Redo() : history.Undo();
            if (restored is null)
                return;

            Project.Dungeons[Project.Dungeons.IndexOf(map)] = restored;
            ClearConstruction();
            map = restored;
            canvas.Dungeon = restored;
            if (tool==Tool.Replace) Mode(Tool.Select);
            RefreshConnectivity();
            selectedObject = restored.Objects.FirstOrDefault(obj => obj.Id == selectedObject?.Id);
            activeRule = restored.Rules.FirstOrDefault(rule => rule.Id == activeRule?.Id);
            selected = selectedObject?.Cell ?? (selected is { } cell && restored.Contains(cell) ? cell : null);
            pickedEnemies.IntersectWith(restored.Objects.Select(obj => obj.Id));
            if (selectionArea is { } area && (!restored.Contains(area.Start) || !restored.Contains(area.End)))
                SetSelectedArea(null);
            placedPortraits.Clear();
            UpdateMapPicker(restored);
            if ((tool == Tool.MoveObject && selectedObject is null) || (tool == Tool.RuleDestination && activeRule is null))
                Mode(Tool.Select);
            RenderInspector();
            MarkDraftChanged();
            UpdateEditingControls();
            canvas.Focus();
            status.Text = forward ? "Redid map edit." : "Undid map edit.";
        }

        private void RefreshMaps(DungeonDefinition? selectedMap)
        {
            UpdateMapPicker(selectedMap);
            SelectMap(selectedMap);
        }

        private void UpdateMapPicker(DungeonDefinition? selectedMap)
        {
            refreshing = true;
            queuedMap=null;
            maps.ItemsSource = Project.Dungeons.OrderBy(m=>m.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
            maps.SelectedItem = selectedMap;
            refreshing = false;
        }

        internal void OpenMapRecord(DungeonDefinition dungeon) => RefreshMaps(dungeon);

        private void SelectMap(DungeonDefinition? selectedMap)
        {
            SaveMapView();
            FinishMapStroke(false);
            CommitHistory();
            if(canvas.Playtest!=null)StopPreview();
            if (map!=selectedMap) {liveShadows.IsChecked=false;limitShadows.IsEnabled=true;}
            map = selectedMap;
            showProjectTools=false;
            selected = null;
            selectedObject = null;
            activeRule = null;
            activeEncounterId = null;
            activeRoomId = null;
            SetSelectedArea(null);
            canvas.ShownRoom = null;
            pickedEnemies.Clear();
            inspectorTab = map?.Arena == null ? 0 : 8;
            canvas.Dungeon = map;
            RefreshPrefabs();
            if (map is not null && !histories.ContainsKey(map.Id))
            {
                // Viewing a released map must never rewrite authored tiles.
                if(!owner.State.Maps.ContainsKey(map.Id))RestoreWallFaces(map);
                histories.Add(map.Id, new DungeonEditHistory(map));
            }
            RefreshConnectivity();
            UpdateEditingControls();
            Mode(Tool.Select);
            RenderInspector();
            canvas.Dispatcher.InvokeAsync(()=>{
                if(map!=selectedMap)return;
                if(map!=null&&views.Positions.TryGetValue(map.Id,out var position))canvas.RestorePosition(position);
                else canvas.Fit();
            },DispatcherPriority.Loaded);
        }

        private void Mode(Tool next)
        {
            CompletePerimeter(false);
            stamping=null;
            prefabContents=null;
            applyReplace.IsEnabled=false;
            if (tool==Tool.Replace) replaceInfo.Text="Choose a destination in Tiles, then pick a source on the map.";
            areaStart = null;
            if (next != Tool.Pattern)
                selectedStamp = null;
            ClearConstruction();
            if(next!=Tool.WaypointTile)waitPick=null;
            tool = next;
            RefreshBuildPage();
            UpdateTerrainMode();
            status.Text = map is null ? "Create a dungeon or choose an example under Tools → Workshops." : next switch
            {
                Tool.WaypointTile => "Click an open floor tile to set the player trigger. Esc cancels.",
                Tool.Waypoint => "Click floor tiles to add stops. Choose Done in Waypoints to finish.",
                Tool.Paint => $"Paint {LayerName(Layer).ToLowerInvariant()} · click or drag",
                Tool.Pattern => $"Stamp {(selectedStamp is not null ? "selected tiles" : Family?.Name)} on {LayerName(Layer).ToLowerInvariant()} · click to place the top-left tile.",
                Tool.Perimeter => Family?.RepeatAxis == DungeonRepeatAxis.Both
                    ? "Drag a rectangle and release to paint the matching pieces."
                    : "Drag along the span and release to place it.",
                Tool.Replace => "Click a source tile to preview replacement. Esc cancels.",
                Tool.Room => "Drag the outside of a room. Release to build.",
                Tool.Corridor => "Click inside two rooms or drag from one to the other. Esc cancels.",
                Tool.Decorate => "Check the props to mix and drag across clear ground.",
                Tool.Flood => $"Click a connected area to fill with {floodSet?.Family.Name}.",
                Tool.Terrain => TerrainHint(),
                Tool.PlacePattern => $"Click a floor tile for the top-left of {Family?.Name}.",
                Tool.PlaceAnimated => $"Click a map tile for the top-left of {(effectObjects.SelectedItem as EffectPreset)?.Name}.",
                Tool.SelectArea => "Drag a rectangle around the tiles and objects you want to select.",
                Tool.MoveArea => "Click the new top-left tile for the selected area.",
                Tool.PasteArea => "Click the top-left tile for the copied area.",
                Tool.SmartWall => "Smart wall · drag to draw connected walls and corners.",
                Tool.Erase => $"Erase {LayerName(Layer).ToLowerInvariant()} · click or drag",
                Tool.Entrance => "Click a floor tile for the entrance.",
                Tool.Exit => "Click a floor tile for the exit.",
                Tool.Place => $"Click a floor tile to place {templateToPlace?.Name ?? placementRecord?.Name ?? (placePickup ? "Quest item" : placement.ToString())}.",
                Tool.MoveObject => $"Click a floor tile to move {selectedObject?.Name}.",
                Tool.RuleDestination => "Click a floor tile for the rule destination.",
                _ => "Select a tile or object to see its settings."
            };
            UpdateTilePreview();
        }

        private void New(bool example)
        {
            StopPreview();
            var next = new DungeonDefinition
            {
                Id = Id(), Name = example ? "Gate Workshop" : "New map",
                Width = example ? 20 : 80, Height = example ? 12 : 60,
                TargetMinutes = example ? 5 : 50
            };
            if (example)
                PaintWorkshop(next);
            Project.Dungeons.Add(next);
            MarkDraftChanged();
            RefreshMaps(next);
        }

        private void DeleteCurrentDungeon()
        {
            if (map is not { } dungeon || canvas.Playtest is not null || strokeInProgress)
                return;
            if(owner.State.Maps.TryGetValue(dungeon.Id,out var saved)){
                if(WorkspaceState.Hash(dungeon)==saved.Hash){status.Text="Server maps stay in the catalogue.";return;}
                if(MessageBox.Show("Discard local edits to "+dungeon.Name+" and restore the server copy?",
                    "Revert map",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                var restored=saved.Restore();
                Project.Dungeons[Project.Dungeons.IndexOf(dungeon)]=restored;
                histories.Remove(dungeon.Id);
                historyPending=false;
                RefreshMaps(restored);
                MarkDraftChanged();
                return;
            }
            var index = Project.Dungeons.IndexOf(dungeon);
            if (index < 0)
                return;

            var confirmation = new StackPanel();
            confirmation.Children.Add(owner.Label($"Delete ‘{dungeon.Name}’ from this draft?"));
            confirmation.Children.Add(owner.Hint("This removes its map, placements, rules, encounters and saved enemy presets."));
            if(MapTravel.Routes(dungeon,Project).Any(x=>x.Remote!=null))
                confirmation.Children.Add(owner.Hint("This will leave broken links on other maps. Cancel and use Linked maps to remove each pair first."));
            if(owner.Audit().Find("Dungeon",dungeon.Id) is {UsedBy.Count:>0} linked)
                confirmation.Children.Add(owner.Hint("Referenced by "+string.Join(", ",linked.UsedBy.Select(x=>x.Text))));
            if (!Prompt("Delete map", confirmation, () => true, "Delete map", defaultToCancel: true))
                return;

            Project.Dungeons.RemoveAt(index);
            histories.Remove(dungeon.Id);
            foreach (var obj in dungeon.Objects)
                placedPortraits.Remove(obj);
            MarkDraftChanged();
            var remaining = Project.Dungeons.Count;
            RefreshMaps(remaining == 0 ? null : Project.Dungeons[Math.Min(index, remaining - 1)]);
            status.Text = $"Deleted ‘{dungeon.Name}’ from this draft.";
        }

        private void PaintWorkshop(DungeonDefinition next)
        {
            var atlas = availableArt.Select(sheet => sheet.Asset).FirstOrDefault(a => a.Name == "Dungeon@64x64" && a.Count > 116);
            RememberArtwork(atlas);
            for (var y = 2; y <= 9; y++)
            for (var x = 1; x <= 18; x++)
            {
                var cell = new DungeonCell(x, y);
                next.Paint(cell, DungeonLayer.Floor, new() { Cell = cell, Layer = DungeonLayer.Floor, AssetId = atlas?.Id, Index = 4 });
                if (x is 1 or 18 || y is 2 or 9 || (x == 9 && y != 6))
                    next.Paint(cell, DungeonLayer.Walls, new() { Cell = cell, Layer = DungeonLayer.Walls, AssetId = atlas?.Id, Index = 116 });
            }
            next.Entrance = new(3, 6);
            next.Exit = new(16, 6);
            var lever = new DungeonObject { Id = Id(), Kind = DungeonObjectKind.Switch, Name = "Workshop lever", Cell = new(4, 6), Interactable = true };
            var gate = new DungeonObject { Id = Id(), Kind = DungeonObjectKind.Gate, Name = "Workshop gate", Cell = new(9, 6), BlocksMovement = true };
            next.Objects.AddRange([lever, gate]);
            next.Rules.Add(new() { Id = Id(), SourceId = lever.Id, TargetId = gate.Id, Action = DungeonAction.Open });
        }

        private void Import(bool single)
        {
            var picker = new OpenFileDialog
            {
                Title = single ? "Import an image for a dungeon object" : "Import a dungeon tileset",
                Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
            };
            if (picker.ShowDialog(owner) != true)
                return;
            var width = 0;
            var height = 0;
            if (!single)
            {
                var widthInput = new TextBox { Text = "64" };
                var heightInput = new TextBox { Text = "64" };
                var content = new StackPanel();
                content.Children.Add(owner.Labeled("Tile width in pixels", widthInput));
                content.Children.Add(owner.Labeled("Tile height in pixels", heightInput));
                if (!Prompt("Tileset frame size", content, () => int.TryParse(widthInput.Text, out width) && width > 0 &&
                    int.TryParse(heightInput.Text, out height) && height > 0, "Import"))
                    return;
            }
            owner.RunFileAction(() => RefreshAssets(AddArt(images.Import(picker.FileName, width, height))));
        }

        private DungeonAsset AddArt(DungeonAsset asset)
        {
            if (Project.Assets.FirstOrDefault(a => a.Id == asset.Id) is { } existing)
                return existing;
            Project.Assets.Add(asset);
            MarkDraftChanged();
            return asset;
        }

        private void Place(DungeonObjectKind kind, ContentRecord? record = null, bool pickup = false)
        {
            placePickup = pickup;
            placement = kind;
            placementRecord = record;
            templateToPlace = null;
            Mode(Tool.Place);
        }

        private void OnCell(DungeonCell cell, bool first)
        {
            if(tool==Tool.WaypointTile&&canvas.Playtest==null){
                if(first&&waitPick!=null)waitPick(cell);
                return;
            }
            if (tool == Tool.Waypoint && canvas.Playtest == null) {
                if (first && map!=null && (selectedObject??map.Escort) is {Kind:DungeonObjectKind.Npc or DungeonObjectKind.Enemy} walker)
                    AddPatrolPoint(map,walker,cell);
                return;
            }
            if(tool==Tool.StoryArea&&map!=null&&canvas.Playtest==null){if(first)PlaceStory(map,cell);return;}
            if(tool==Tool.WorldEvent&&map!=null&&canvas.Playtest==null){if(first)PlaceEventSite(map,cell);return;}
            if (tool == Tool.ProjectSite && map!=null && canvas.Playtest==null) { if(first)PlaceProject(map,cell);return; }
            if (tool == Tool.ArenaProp && map?.Arena != null && canvas.Playtest == null) { if(first) PlaceArenaProp(map,cell); return; }
            if (map is null)
                return;
            if (canvas.Playtest is { } test)
            {
                if (first)
                {
                    var state = test.Objects.Values.FirstOrDefault(o => !o.Defeated && o.Prop.Covers(o.Cell, cell) &&
                        (test.Interact(o.Prop.Id) || test.Engage(o.Prop.Id)));
                    if (state is null)
                    {
                        var step = new DungeonCell(cell.X - test.Player.X, cell.Y - test.Player.Y);
                        test.Move(step);
                    }
                    UpdateTest();
                    if (state is { Activated: true } && DungeonDialogue.Speaker(owner.working, state.Prop) is { } speaker &&
                        !TryPreviewDungeonDialogue(test, state.Prop, speaker) && speaker.Greeting.Length > 0)
                        status.Text = $"{state.Prop.Name} · {speaker.Greeting}";
                }
                return;
            }
            if (tool==Tool.Replace)
            {
                if (first) StageReplacement(cell);
                return;
            }
            if (tool is Tool.Room or Tool.Corridor or Tool.Flood or Tool.Decorate)
            {
                DragBuilder(cell,first);
                return;
            }
            if (tool == Tool.Terrain)
            {
                DragTerrain(cell,first);
                return;
            }
            if (tool == Tool.Perimeter)
            {
                PreviewPerimeter(cell, first);
                return;
            }
            if (tool == Tool.SelectArea)
            {
                DragAreaSelection(cell, first);
                return;
            }
            if (tool is Tool.MoveArea or Tool.PasteArea)
            {
                if (first)
                {
                    var moving = tool == Tool.MoveArea;
                    var targetMap = map;
                    canvas.Dispatcher.BeginInvoke(() =>
                    {
                        if (map == targetMap)
                            PlaceSelectedArea(cell, moving);
                    }, DispatcherPriority.Background);
                }
                return;
            }
            if (tool is Tool.PlacePattern or Tool.PlaceAnimated)
            {
                if (first)
                {
                    if (tool == Tool.PlacePattern)
                        PlacePatternObject(cell);
                    else if (effectObjects.SelectedItem is EffectPreset preset)
                        PlaceComposedProp(cell, preset.Art, preset.Name, preset.Pieces, false, ReadOffset(effectOffset));
                }
                return;
            }
            if (tool == Tool.SmartWall && Art is { } wallArt && Family is { SmartWall: true } wall)
            {
                RememberArtwork(wallArt);
                var replaced = DungeonSmartWalls.Paint(map, wallArt, wall, first ? cell : lastWallCell ?? cell, cell);
                foreach (var group in replaced.GroupBy(tile => (tile.AssetId, tile.WallFamily)))
                    RepairWallNeighbors(group.First(), group.Select(tile => tile.Cell));
                lastWallCell = cell;
                Changed();
                return;
            }
            if (tool == Tool.Pattern && Art is { } patternArt && ActivePattern is { } pattern)
            {
                if (!first)
                    return;
                if (!map.Contains(new DungeonCell(cell.X + pattern.Max(row => row.Length) - 1, cell.Y + pattern.Length - 1)))
                {
                    status.Text = "Move the stamp inward so the full pattern fits on the map.";
                    return;
                }
                if (Layer == DungeonLayer.FloorOverlay && pattern.SelectMany((row, y) =>
                        row.Select((index, x) => (Index: index, Cell: new DungeonCell(cell.X + x, cell.Y + y))))
                    .Any(piece => piece.Index >= 0 && map.GetTile(piece.Cell, DungeonLayer.Floor) is null))
                {
                    status.Text = "Paint the floor under the entire overlay first.";
                    return;
                }
                RememberArtwork(patternArt);
                for (var y = 0; y < pattern.Length; y++)
                for (var x = 0; x < pattern[y].Length; x++)
                {
                    var point = new DungeonCell(cell.X + x, cell.Y + y);
                    var index = pattern[y][x];
                    if (index < 0)
                        continue;
                    var passage = selectedStamp is null && Layer == DungeonLayer.Walls && Family?.Passage?.Contains(new(x, y)) == true;
                    if (passage && map.GetTile(point, DungeonLayer.Floor) is null)
                        map.Paint(point, DungeonLayer.Floor, new() { Cell = point, Layer = DungeonLayer.Floor });
                    PaintArt(point, patternArt, index, SelectedAnimation(index), passage ? false : null);
                }
                Changed();
                return;
            }
            if (tool is Tool.Paint or Tool.Erase)
            {
                var art = Art;
                var animation = SelectedAnimation(frame);
                if (tool == Tool.Paint)
                    RememberArtwork(art);
                var radius = brush.SelectedIndex switch { 1 => 1, 2 => 3, _ => 0 };
                for (var y = cell.Y - radius; y <= cell.Y + radius; y++)
                for (var x = cell.X - radius; x <= cell.X + radius; x++)
                {
                    var point = new DungeonCell(x, y);
                    if (!map.Contains(point))
                        continue;
                    if (tool == Tool.Erase)
                        ReplaceTile(point, Layer, null);
                    else
                        PaintArt(point, art, frame, animation);
                }
                selected = cell;
                selectedObject = null;
                if (first)
                {
                    pickedEnemies.Clear();
                    if (inspectorTab == 1)
                        RenderInspector();
                    else
                        UpdateEncounterHighlights();
                }
                Changed();
                return;
            }
            if (!first)
                return;

            switch (tool)
            {
                case Tool.Entrance: map.Entrance = cell; break;
                case Tool.Exit: map.Exit = cell; break;
                case Tool.RuleDestination when activeRule is not null: activeRule.Destination = cell; break;
                case Tool.MoveObject when selectedObject is not null:
                    if(selectedObject.ArenaRole!=null&&(!selectedObject.CanPlaceAt(map,cell)||selectedObject.Footprint(cell).Any(c=>
                        c.X<=0||c.X>=map.Width-1||c.Y<=0||c.Y>=map.Height-1||map.Objects.Any(o=>o!=selectedObject&&o.Covers(o.Cell,c))))){
                        status.Text="Choose clear interior floor tiles for the full marker.";return;
                    }
                    if ((selectedObject.SpriteTiles is { Length: > 0 } || selectedObject.IsAnimated) && !selectedObject.CanPlaceAt(map, cell))
                    {
                        status.Text = selectedObject.IsAnimated ? "Choose a position where the whole effect fits."
                            : "Choose a floor area large enough for the whole object.";
                        return;
                    }
                    if(selectedObject.Passage?.ToMap!=null&&MapTravel.Problem(map,cell,selectedObject) is {} conflict){
                        status.Text=conflict+" Open Linked maps to preview a safe position.";return;
                    }
                    if(selectedObject.Patrol is {} patrol)
                        selectedObject.Patrol=patrol.Shift(cell.X-selectedObject.Cell.X,cell.Y-selectedObject.Cell.Y);
                    selectedObject.Cell = cell;
                    break;
                case Tool.Place:
                    if((placement==DungeonObjectKind.Enemy&&!map.CombatTools)||map.Arena!=null)return;
                    var enemy = placementRecord as Enemy;
                    var placed = templateToPlace?.CopyEnemy(Id(), cell) ?? new DungeonObject
                    {
                        Id = Id(), Kind = placement, Name = placementRecord?.Name ?? (placePickup ? "Quest item" : placement.ToString()), Cell = cell,
                        ContentId = placementRecord?.Id, Level = Math.Max(1, enemy?.Stats.Level ?? map.MinimumRecommendedLevel),
                        Passage = placement==DungeonObjectKind.Teleport?new Passage{Sound="TELEPORT"}:null,
                        Interactable = placement is DungeonObjectKind.Teleport or DungeonObjectKind.Npc or DungeonObjectKind.Quest or DungeonObjectKind.Switch,
                        BlocksMovement = placement == DungeonObjectKind.Gate,
                        AssetId = placement == DungeonObjectKind.Prop ? Art?.Id : null, SpriteIndex = frame,
                        Animation = placement == DungeonObjectKind.Prop ? SelectedAnimation(frame) : null
                    };
                    if(placed.IsReward){
                        placed.Interactable=true;
                        placed.Passage=new(){Style=placePickup && placed.Kind==DungeonObjectKind.Rescue?"Pickup":"Custom"};
                        if(placed.Kind!=DungeonObjectKind.Rescue)placed.Prize=new(){Profession=placed.Kind==DungeonObjectKind.Harvest?"mining":""};
                        placed.InteractionVisual=new(){Transition=placed.Kind==DungeonObjectKind.Rescue?DungeonTransition.Fade:DungeonTransition.SlideUp,DurationMilliseconds=placed.Kind==DungeonObjectKind.Rescue?DungeonInteractionVisual.RescueFadeMs:500,HideWhenOpen=placed.Kind!=DungeonObjectKind.Chest,OpenClearsCollision=false};
                    }
                    selectedObject = placed;
                    if (placement == DungeonObjectKind.Prop)
                        RememberArtwork(Art);
                    if (map.Zone!=null && placed.Kind==DungeonObjectKind.Npc && placed.ContentId is string guide)
                        placed.FinderService=owner.State.FinderFor(Project,guide);
                    map.Objects.Add(placed);
                    pickedEnemies.Clear();
                    templateToPlace = null;
                    inspectorTab = 1;
                    break;
                case Tool.Select:
                    var adding = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                    var hit = map.Objects.LastOrDefault(o => o.Covers(o.Cell, cell) && (!adding || o.Kind == DungeonObjectKind.Enemy));
                    if (adding)
                    {
                        if (hit is null)
                            return;
                        if (pickedEnemies.Count == 0 && selectedObject?.Kind == DungeonObjectKind.Enemy && selectedObject != hit)
                            pickedEnemies.Add(selectedObject.Id);
                        if (!pickedEnemies.Add(hit.Id))
                        {
                            pickedEnemies.Remove(hit.Id);
                            selectedObject = map.Objects.LastOrDefault(obj => pickedEnemies.Contains(obj.Id));
                        }
                        else
                            selectedObject = hit;
                        inspectorTab = 3;
                        status.Text = $"{pickedEnemies.Count} enemies selected. Use + Encounter to group them.";
                        break;
                    }
                    pickedEnemies.Clear();
                    selectedObject = hit;
                    inspectorTab = 1;
                    break;
            }
            selected = cell;
            if (tool != Tool.Select)
            {
                if (tool is not (Tool.Place or Tool.MoveObject))
                    selectedObject = null;
                Changed();
                Mode(Tool.Select);
            }
            RenderInspector();
        }

        private void Validate()
        {
            if (map is null)
                return;
            var issues = DungeonFiles.Check(map, Project, owner.working, images);
            if (issues.Count > 0)
                ShowValidationIssues("Dungeon validation", map, issues);
            else
            {
                var report = new DungeonPlaytest(map, map.Entrance!.Value).AnalyzeProgression();
                var summary = report.ExitReachable ? "The simulated route reached the exit." : "The simulated route could not reach the exit.";
                owner.ShowText("Dungeon progression check", string.Join(Environment.NewLine,
                    (string[])[summary, "", .. report.Warnings, "", "Use Playtest to verify alternate routes, repeatable switches and timed transitions."]));
            }
        }

        private void ShowValidationIssues(string title, DungeonDefinition dungeon, IReadOnlyList<string> issues)
        {
            foreach (var placement in dungeon.Objects)
            {
                if (placement.PlacementBlocker(dungeon, placement.Cell) is not { } problem || !dungeon.Contains(problem.Cell))
                    continue;
                Mode(Tool.Select);
                SetSelectedArea(null);
                pickedEnemies.Clear();
                selected = problem.Cell;
                selectedObject = placement;
                inspectorTab = 1;
                layer.SelectedValue = problem.Access switch
                {
                    DungeonTileAccess.BlockedWall => DungeonLayer.Walls,
                    DungeonTileAccess.BlockedFloorOverlay => DungeonLayer.FloorOverlay,
                    DungeonTileAccess.BlockedProp => DungeonLayer.Props,
                    _ => DungeonLayer.Floor
                };
                canvas.CenterOn(problem.Cell);
                RenderInspector();
                break;
            }
            owner.ShowText(title, string.Join(Environment.NewLine + Environment.NewLine, issues));
        }

        private void Preview()
        {
            if (canvas.Playtest is not null)
            {
                StopPreview();
                Mode(Tool.Select);
                return;
            }
            if (map is null)
                return;
            var marker = selectedObject?.Kind == DungeonObjectKind.Checkpoint ? selectedObject : null;
            StartPlaytest(marker?.Cell, marker?.Name ?? "Entrance");
        }

        private void StartPlaytest(DungeonCell? startCell, string name)
        {
            if (map is null)
                return;
            var issues = DungeonFiles.Check(map, Project, owner.working, images);
            if (issues.Count > 0)
            {
                ShowValidationIssues("Dungeon playtest", map, issues);
                return;
            }
            var start = startCell ?? map.Entrance!.Value;
            var test = new DungeonPlaytest(map, start, name);
            if (!test.CanWalk(start))
            {
                status.Text = "Choose an unblocked tile for this playtest start.";
                return;
            }
            canvas.InteractivePreview = null;
            ClearConstruction();
            BeginTravelTest(map,test);
            canvas.Playtest = test;
            test.AdvanceTime(canvas.AnimationMilliseconds);
            UpdateEditingControls();
            foreach (var button in editButtons)
                button.IsEnabled = false;
            inspector.IsEnabled = false;
            preview.Content = "Stop playtest";
            playtestTools.Visibility = Visibility.Visible;
            UpdateTest();
            canvas.Focus();
        }

        private void UpdateTest()
        {
            if (canvas.Playtest is not { } test)
                return;
            if(test.Message.StartsWith("Arrived at "))canvas.CenterOn(test.Player);
            status.Text = $"{test.Message}   ·   Checkpoint: {test.CheckpointName}   ·   WASD or arrows to move";
            if(test.DiscoverStories() is {} story) status.Text="Journal  ·  "+story.Cue;
            fight.Visibility = test.PendingFight is null ? Visibility.Collapsed : Visibility.Visible;
            fight.Content = test.PendingEnemies.Count > 1 ? $"Resolve fight ({test.PendingEnemies.Count} enemies)" : "Resolve fight";
            canvas.InvalidateVisual();
        }

        private void StopPreview()
        {
            travelTests.Clear();
            if(canvas.Dungeon!=map){canvas.Dungeon=map;canvas.Fit();}
            canvas.Playtest = null;
            UpdateEditingControls();
            foreach (var button in editButtons)
                button.IsEnabled = true;
            RefreshToolAvailability();
            inspector.IsEnabled = true;
            preview.Content = "Playtest";
            playtestTools.Visibility = Visibility.Collapsed;
            fight.Visibility = Visibility.Collapsed;
            canvas.InvalidateVisual();
        }

        private void Export()
        {
            if (map?.Arena != null) {status.Text="Save this draft and attach the map in Seasonal Events.";return;}
            if (!owner.CommitEdits() || map is null)
                return;
            var issues = DungeonFiles.Check(map, Project, owner.working, images);
            if (issues.Count > 0)
            {
                ShowValidationIssues("Fix these dungeon fields", map, issues);
                return;
            }
            var file = new SaveFileDialog { Filter = "Dungeon package (*.zip)|*.zip",
                FileName = $"{string.Concat(map.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c))}.dungeon.zip" };
            if (file.ShowDialog(owner) == true && owner.RunFileAction(() => DungeonFiles.Export(file.FileName, map, Project, owner.baseline, owner.working, images)))
                status.Text = $"Exported {Path.GetFileName(file.FileName)}";
        }

        private bool Prompt(string title, StackPanel content, Func<bool> accept, string text, bool defaultToCancel = false)
        {
            var dialog = new Window
            {
                Owner = owner, Title = title, Width = 420, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize
            };
            content.Margin = new Thickness(16);
            var button = owner.Button(text, () =>
            {
                if (accept())
                    dialog.DialogResult = true;
                else
                    MessageBox.Show(dialog, "Fill in the required fields.", title, MessageBoxButton.OK, MessageBoxImage.Information);
            });
            button.IsDefault = !defaultToCancel;
            content.Children.Add(Buttons(button, new Button { Content = "Cancel", IsCancel = true, IsDefault = defaultToCancel }));
            dialog.Content = new ScrollViewer { Content=content, MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-96), VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            return dialog.ShowDialog() == true;
        }
    }
}
