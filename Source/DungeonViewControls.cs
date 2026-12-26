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
        private FrameworkElement BuildMapView()
        {
            var view = new DockPanel();
            var controls = new WrapPanel { Background = WebsiteTheme.Card };
            var zoomOut = MapControl("−", "Zoom out", () => canvas.Zoom(-1));
            var zoomIn = MapControl("+", "Zoom in", () => canvas.Zoom(1));
            var fit = MapControl("Fit map", "Fit map", canvas.Fit);
            var scale = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 8, 0),
                Foreground = WebsiteTheme.Solid(0xE6EDF9), TextWrapping = TextWrapping.NoWrap
            };
            controls.Children.Add(zoomOut);
            controls.Children.Add(scale);
            controls.Children.Add(zoomIn);
            controls.Children.Add(fit);
            controls.Children.Add(undo);
            controls.Children.Add(redo);
            DockPanel.SetDock(controls, Dock.Top);
            view.Children.Add(controls);
            view.Children.Add(canvas);
            canvas.ZoomChanged += UpdateZoomControls;
            UpdateZoomControls();
            return view;

            void UpdateZoomControls()
            {
                zoomOut.IsEnabled = canvas.CanZoomOut;
                zoomIn.IsEnabled = canvas.CanZoomIn;
                fit.IsEnabled = canvas.Dungeon is not null;
                scale.Text = canvas.Dungeon is null ? "—" : $"{canvas.TileSize:0.#} px/tile";
            }
        }

        private Button MapControl(string caption, string name, Action action)
        {
            var button = owner.Button(caption, () =>
            {
                action();
                if (canvas.Playtest is not null)
                    canvas.Focus();
            });
            button.Margin = new Thickness(3);
            button.Padding = new Thickness(8, 3, 8, 3);
            button.MinWidth = 27;
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
            return button;
        }

        private FrameworkElement BuildSidebar()
        {
            var sidebar = new DockPanel { Margin = new Thickness(8, 0, 8, 0) };
            var common = new StackPanel();
            var brushControls = new UniformGrid { Columns = 2 };
            var layerControl = owner.Labeled("Active layer", layer);
            layerControl.Margin = new Thickness(0, 0, 6, 0);
            brushControls.Children.Add(layerControl);
            var sizeSlot = new Grid();
            ordinarySize = owner.Labeled("Brush size", brush);
            smartSize = owner.Labeled("Width (tiles)", terrainWidth);
            smartSize.Visibility = Visibility.Collapsed;
            sizeSlot.Children.Add(ordinarySize);
            sizeSlot.Children.Add(smartSize);
            brushControls.Children.Add(sizeSlot);
            common.Children.Add(brushControls);
            var collision = new CheckBox { Content = "Show tile collision", Margin = new Thickness(0, 7, 0, 7) };
            collision.Click += (_, _) => { canvas.ShowCollision = collision.IsChecked == true; canvas.InvalidateVisual(); };
            common.Children.Add(collision);
            DockPanel.SetDock(common, Dock.Top);
            sidebar.Children.Add(common);
            sidebarTabs = Tabs(("Tools", BuildMapTools()), ("Tiles", BuildTilePalette()), ("Build", BuildConstructionPanel()), ("Map", BuildMapUtilities()));
            foreach (TabItem tab in sidebarTabs.Items) tab.Padding=new Thickness(10,8,10,8);
            sidebarTabs.SelectionChanged+=(_,e)=>
            {
                if (e.OriginalSource!=sidebarTabs) return;
                brushControls.Visibility=sidebarTabs.SelectedIndex>=2 ? Visibility.Collapsed : Visibility.Visible;
            };
            sidebarTabs.SelectedIndex = 0;
            sidebar.Children.Add(sidebarTabs);
            return sidebar;
        }

        private FrameworkElement BuildTilePalette()
        {
            var palette = new DockPanel { Margin = new Thickness(5) };
            var header = new StackPanel();
            header.Children.Add(PalettePair("Pack", packs, "Artwork", assets));
            header.Children.Add(PalettePair("Type", categories, "Matching set", matchingSets));
            header.Children.Add(BuildTerrainTools());
            header.Children.Add(quickTool);
            header.Children.Add(manualReplace);
            var sizes = new DockPanel();
            var artwork = EditButton("Add art…", () => { });
            artwork.Margin = new Thickness(6, 0, 0, 0);
            artwork.VerticalAlignment = VerticalAlignment.Bottom;
            var menu = new ContextMenu { PlacementTarget = artwork, Placement = PlacementMode.Bottom };
            foreach (var (label, click) in new (string, Action)[]
                { ("Locate art packs", LocateArt), ("Import tileset", () => Import(false)), ("Import image", () => Import(true)) })
            {
                var item = new MenuItem { Header = label };
                item.Click += (_, _) => click();
                menu.Items.Add(item);
            }
            var resolutionMenu = new MenuItem { Header = "Tile resolution" };
            foreach (var pixels in new[] { 64, 128 })
            {
                var item = new MenuItem { Header = $"{pixels} px", IsCheckable = true };
                item.Click += (_, _) => ChangePaletteResolution(pixels);
                resolutionMenu.Items.Add(item);
            }
            resolutionMenu.SubmenuOpened += (_, _) =>
            {
                ((MenuItem)resolutionMenu.Items[0]).IsChecked = paletteResolution == 64;
                ((MenuItem)resolutionMenu.Items[1]).IsChecked = paletteResolution == 128;
            };
            menu.Items.Add(resolutionMenu);
            artwork.Click += (_, _) => menu.IsOpen = true;
            DockPanel.SetDock(artwork, Dock.Right);
            sizes.Children.Add(artwork);
            sizes.Children.Add(owner.Labeled("Thumbnail size", thumbnailSize));
            header.Children.Add(sizes);
            var viewControls = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            var expand = EditButton("Expand picker", ExpandTilePicker);
            expand.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(expand, Dock.Right);
            viewControls.Children.Add(expand);
            sourceLayout.Click += (_, _) => RefreshFrameLayout();
            viewControls.Children.Add(sourceLayout);
            header.Children.Add(viewControls);
            header.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(header, Dock.Top);
            palette.Children.Add(header);

            RenderOptions.SetBitmapScalingMode(tilePreview, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetName(tilePreview, "Selected tile preview");
            var selectedFrame = new DockPanel { Margin = new Thickness(0, 6, 0, 0), Background = WebsiteTheme.Card };
            tilePreview.Margin = new Thickness(4, 4, 8, 4);
            DockPanel.SetDock(tilePreview, Dock.Left);
            selectedFrame.Children.Add(tilePreview);
            var selection = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 4, 2) };
            selection.Children.Add(tileDetails);
            animateEffects.Foreground = WebsiteTheme.Solid(0xD6E5EB);
            animateEffects.Margin = new Thickness(0, 6, 0, 0);
            selection.Children.Add(animateEffects);
            selectedFrame.Children.Add(selection);
            DockPanel.SetDock(selectedFrame, Dock.Bottom);
            palette.Children.Add(selectedFrame);

            RefreshFrameLayout();
            ScrollViewer.SetCanContentScroll(frames, false);
            ScrollViewer.SetVerticalScrollBarVisibility(frames, ScrollBarVisibility.Auto);
            AutomationProperties.SetName(frames, "Tile palette");
            palette.Children.Add(frames);
            UpdateTilePreview();
            return palette;
        }

        private FrameworkElement PalettePair(string leftLabel, ComboBox left, string rightLabel, ComboBox right)
        {
            var row = new UniformGrid { Columns = 2 };
            var leftField = owner.Labeled(leftLabel, left);
            leftField.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(leftField);
            row.Children.Add(owner.Labeled(rightLabel, right));
            return row;
        }

        private void UpdateTilePreview()
        {
            var sheet = Art;
            tilePreview.Visibility = sheet is null ? Visibility.Collapsed : Visibility.Visible;
            if (sheet is null)
            {
                tileDetails.Text = "Locate your art packs or import an image.";
                tilePreview.Source = null;
                return;
            }
            if (tool == Tool.Terrain && terrain is { } set)
            {
                if (set.Border is { } border) ShowPattern(sheet,border);
                else tilePreview.Source = images.Tile(sheet,Mix(set).Frames[0]);
                tileDetails.Text = $"{set.Family.Name}\n{WidthInTiles} tiles wide";
                return;
            }
            if (tool is (Tool.Pattern or Tool.SmartWall or Tool.Perimeter or Tool.PlacePattern) && ActivePattern is { } pattern)
            {
                ShowPattern(sheet, pattern);
                tileDetails.Text = selectedStamp is not null ? "Selected tiles" : Family?.Name ?? "";
                return;
            }
            tilePreview.Source = images.Tile(sheet, AnimatedFrame(frame));
            var animation = EffectSheet?.AnimationFor(frame);
            tileDetails.Text = animation is null ? $"Frame {frame}\n{sheet.TileWidth} × {sheet.TileHeight} px"
                : $"Frame {frame}\n{animation.Frames.Length} frames · {animation.FrameMilliseconds} ms";
        }



        private readonly List<(Button Button, Func<bool> Ready)> contextTools = [];
        private TabControl sidebarTabs = null!;

        private readonly List<FrameworkElement> explorationTools=[];
        private void RefreshToolAvailability()
        {
            foreach(var control in explorationTools)control.Visibility=map?.Arena==null?Visibility.Visible:Visibility.Collapsed;
            foreach (var (button, ready) in contextTools){
                bool visible=button.Content?.ToString() switch{
                    "Arena tools"=>map?.Arena!=null,
                    "Event tools"=>map?.Kind==MapKind.Event,
                    "Enemy" or "Encounters" or "Copy enemy" or "Paste enemy"=>map?.CombatTools==true,
                    "Select" or "Paint" or "Erase" or "Entrance" or "Exit" or "Duplicate map" or "Move object"=>true,
                    _=>map?.Arena==null
                };
                button.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
                button.IsEnabled = visible && canvas.Playtest == null && map != null && ready();
            }
            RefreshTerrainSelection();
        }

        private FrameworkElement BuildMapTools()
        {
            var tools = new StackPanel();
            Button ActionButton(string label, Action action, Func<bool>? ready = null)
            {
                var button = EditButton(label, action);
                button.Margin = new Thickness(2);
                button.Padding = new Thickness(3, 6, 3, 6);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                contextTools.Add((button, ready ?? (() => true)));
                return button;
            }
            Button Marker(string label, DungeonObjectKind kind) => ActionButton(label, () => Place(kind));
            UniformGrid Row(int columns, params Button[] buttons)
            {
                var grid = new UniformGrid { Columns = columns };
                foreach (var button in buttons) grid.Children.Add(button);
                return grid;
            }
            void Group(string title, params Button[] buttons)
            {
                var heading=owner.Label(title);explorationTools.Add(heading);tools.Children.Add(heading);
                tools.Children.Add(Row(2, buttons));
            }
            void Section(string title, FrameworkElement content)
            {
                tools.Children.Add(new Expander
                {
                    Header = title, Content = content, Margin = new Thickness(2, 7, 2, 3),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                });
            }

            tools.Children.Add(owner.Label("Map tools"));
            tools.Children.Add(Row(3, ActionButton("Select", () => Mode(Tool.Select)),
                ActionButton("Paint", () => Mode(Tool.Paint)), ActionButton("Erase", () => Mode(Tool.Erase))));
            tools.Children.Add(Row(2, ActionButton("Entrance", () => Mode(Tool.Entrance)),
                ActionButton("Exit", () => Mode(Tool.Exit))));
            tools.Children.Add(ActionButton("Arena tools",()=>{inspectorTab=8;RenderInspector();}));
            tools.Children.Add(ActionButton("Event tools",()=>{inspectorTab=8;RenderInspector();}));
            Group("Actors and objects",
                ActionButton("Enemy", () => PickPlace(DungeonObjectKind.Enemy)),
                ActionButton("NPC", () => PickPlace(DungeonObjectKind.Npc)),
                ActionButton("Quest", () => PickPlace(DungeonObjectKind.Quest)),
                Marker("Prop", DungeonObjectKind.Prop),
                Marker("Switch", DungeonObjectKind.Switch), Marker("Gate", DungeonObjectKind.Gate));
            Group("Travel and objectives",
                Marker("Teleport", DungeonObjectKind.Teleport), Marker("Landing", DungeonObjectKind.Landing),
                Marker("Checkpoint", DungeonObjectKind.Checkpoint), Marker("Rescue", DungeonObjectKind.Rescue),
                Marker("Chest", DungeonObjectKind.Chest), Marker("Harvest node", DungeonObjectKind.Harvest),
                ActionButton("Quest item", () => Place(DungeonObjectKind.Rescue, pickup:true)));

            var objectTools = Row(2,
                ActionButton("Move object", () => Mode(Tool.MoveObject), () => selectedObject != null),
                ActionButton("Encounters", ShowEncounters),
                ActionButton("Copy enemy", () => CopyEnemy(selectedObject!), () => selectedObject?.Kind == DungeonObjectKind.Enemy),
                ActionButton("Paste enemy", PasteEnemy, () => copiedEnemy != null));
            tools.Children.Add(owner.Label("Edit placements"));
            tools.Children.Add(objectTools);
            var destination = ActionButton("Rule destination", () => Mode(Tool.RuleDestination),
                () => inspectorTab == 2 && activeRule?.Action == DungeonAction.Move);
            destination.ToolTip = "Choose a Move rule in Rules, then click the target tile.";
            tools.Children.Add(destination);

            var areaTools = Row(2,
                ActionButton("Rooms", ShowRooms), ActionButton("Select area", SelectMapArea),
                ActionButton("Copy area", CopySelectedArea, () => selectionArea != null),
                ActionButton("Paste area", () => { ShowRooms(); Mode(Tool.PasteArea); }, () => copiedArea != null),
                ActionButton("Move area", () => { ShowRooms(); Mode(Tool.MoveArea); }, () => selectionArea != null),
                ActionButton("Deselect", () => { SetSelectedArea(null); Mode(Tool.Select); RenderInspector(); }, () => selectionArea != null));
            var roomTools = new StackPanel();
            roomTools.Children.Add(areaTools);
            roomTools.Children.Add(ActionButton("Move walls to floor", () => MoveWallsToFloor(map!, selectionArea!.Value), () => selectionArea != null));
            var stamp = ActionButton("Stamp saved room…", () => { }, () => Project.Dungeons.Any(d => d.Rooms.Count > 0));
            stamp.Click += (_, _) => OpenRoomLibrary(stamp);
            roomTools.Children.Add(stamp);
            Section("Rooms and areas", roomTools);
            explorationTools.Add((FrameworkElement)tools.Children[tools.Children.Count-1]);
            Section("Animated objects", BuildAnimatedObjects());

            var tileTools = new StackPanel();
            tileTools.Children.Add(owner.Hint("Choose a matching set in Tiles to see its available tools."));
            var actions = new WrapPanel();
            patternButton = EditButton("Stamp set", UsePattern);
            patternButton.ToolTip = "Preview and place the assembled matching pieces.";
            smartWallButton = EditButton("Smart wall", UseSmartWall);
            smartWallButton.ToolTip = "Drag to draw connected walls with automatic straight pieces and corners.";
            actions.Children.Add(patternButton);
            actions.Children.Add(smartWallButton);
            perimeterButton = EditButton("Smart perimeter", UsePerimeter);
            perimeterButton.ToolTip = "Drag a rectangle with matching corners, edges and fill.";
            actions.Children.Add(perimeterButton);
            placePatternButton = EditButton("Place as object", UsePatternObject);
            placePatternButton.ToolTip = "Place all the assembled tiles as one movable object.";
            actions.Children.Add(placePatternButton);

            tileTools.Children.Add(actions);
            Section("Tile sets and walls", tileTools);

            var workshops = new StackPanel();
            workshops.Children.Add(EditButton("Gate Workshop", () => New(true)));
            workshops.Children.Add(EditButton("Exploration Workshop", NewExpedition));
            workshops.Children.Add(EditButton("Treasure Workshop", () => CreateExpedition(true)));
            Section("Workshops", workshops);
            tools.Children.Add(ActionButton("Duplicate map", () =>
            {
                var copy = Exploration.CopyMap(map!, Id());
                Project.Dungeons.Add(copy);
                MarkDraftChanged();
                RefreshMaps(copy);
            }));
            var page = Page(tools);
            tools.Margin = new Thickness(6, 2, 6, 10);
            return page;
        }

        private void OpenRoomLibrary(Button anchor)
        {
            var library = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            foreach (var source in Project.Dungeons)
            foreach (var room in source.Rooms)
            {
                var item = new MenuItem { Header = $"{source.Name} / {room.Name}" };
                item.Click += (_, _) =>
                {
                    var copy = DungeonAreaContent.Capture(source, room.Area, out var error);
                    if (copy == null) { status.Text = error; return; }
                    copiedArea = copy;
                    ShowRooms();
                    Mode(Tool.PasteArea);
                };
                library.Items.Add(item);
            }
            library.IsOpen = true;
        }
    }
}
