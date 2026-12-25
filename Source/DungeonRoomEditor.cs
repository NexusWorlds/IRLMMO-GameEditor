using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private const int RoomsTab = 4;
        private string? activeRoomId;
        private DungeonCell? areaStart;
        private DungeonArea? selectionArea;
        private DungeonAreaContent? copiedArea;

        private DungeonRoom? ActiveRoom => map?.Rooms.FirstOrDefault(room => room.Id == activeRoomId);

        private void ShowRooms()
        {
            inspectorTab = RoomsTab;
            RenderInspector();
        }

        private void SelectMapArea()
        {
            if (map is null)
                return;
            Mode(Tool.SelectArea);
            ShowRooms();
        }

        private void ShowRoomOutline()
        {
            canvas.ShownRoom = inspectorTab == RoomsTab ? ActiveRoom?.Area : null;
            canvas.SelectionArea = inspectorTab == RoomsTab ? selectionArea : null;
            canvas.InvalidateVisual();
        }

        private const string ClearRoomHelp = "When a party member enters, everyone sees the connected room regardless of distance. Walls and closed doors still block sight. Explored ground stays visible for the rest of the run. Fog outside the room still follows the dungeon sight radius. Secret and quest conditions still apply.";
        private static CheckBox FogChoice(bool active) => new()
        {
            Content = "No fog in this room", IsChecked = active, ToolTip = ClearRoomHelp,
            Margin = new Thickness(0, 6, 0, 3)
        };

        private StackPanel RoomSettings(DungeonDefinition dungeon)
        {
            var panel = new StackPanel();
            var roomPicker = Options("Room", new[] { new Choice("", "None") }.Concat(dungeon.Rooms.Select(room =>
                new Choice(room.Id, $"{room.Name} · {room.Area.Start}"))), ActiveRoom?.Id ?? "");
            AutomationProperties.SetName(roomPicker, "Room");
            roomPicker.SelectionChanged += (_, _) =>
            {
                activeRoomId = roomPicker.SelectedValue as string;
                RenderInspector();
            };
            panel.Children.Add(owner.Labeled("Named rooms", roomPicker));
            if (ActiveRoom is { } current)
            {
                var noFog = FogChoice(current.NoFog);
                noFog.Click += (_, _) => { current.NoFog = noFog.IsChecked == true; Changed(); };
                panel.Children.Add(noFog);
                panel.Children.Add(owner.Hint(ClearRoomHelp));
                if (dungeon.FogRadius == 0)
                    panel.Children.Add(owner.Hint("Fog is off for this dungeon. Set Party sight radius in Explore to use room overrides."));
                panel.Children.Add(Buttons(owner.Button("Jump to room", () => canvas.FocusArea(current.Area)),
                    owner.Button("Select room area", () => { SetSelectedArea(current.Area); RenderInspector(); }),
                    owner.Button("Playtest room", () => StartRoomPlaytest(dungeon, current))));
                panel.Children.Add(Buttons(owner.Button("Rename room", () => EditRoom(dungeon, current)), owner.Button("Remove room label", () =>
                {
                    dungeon.Rooms.Remove(current);
                    activeRoomId = null;
                    Changed();
                    RenderInspector();
                })));
            }
            if (selectionArea is { } area)
            {
                panel.Children.Add(owner.Hint($"Selected area · {area.Width} × {area.Height} tiles from {area.Start}"));
                panel.Children.Add(owner.Button("Name selected room", () => EditRoom(dungeon, null)));
            }
            panel.Children.Add(owner.Hint("Use Tools → Select area to drag a rectangle. Copy, move and stamp rooms from Tools."));
            return panel;
        }

        private void MoveWallsToFloor(DungeonDefinition dungeon, DungeonArea area)
        {
            var walls = dungeon.IndexedTiles.Where(tile => tile.Layer == DungeonLayer.Walls && area.Contains(tile.Cell)).ToArray();
            if (walls.Length == 0)
            {
                status.Text = "The selected area has no tiles on the Walls layer.";
                return;
            }
            if (walls.Any(tile => tile.WallFamily is not null || tile.WallFaceOf is not null))
            {
                status.Text = "The selection includes Smart Wall pieces. Select the room's interior floor artwork.";
                return;
            }

            var replacing = walls.Count(tile => dungeon.GetTile(tile.Cell, DungeonLayer.Floor) is not null);
            var confirmation = new StackPanel();
            confirmation.Children.Add(owner.Hint($"Move {walls.Length} Walls tiles in the selected area to Floor, using floor collision?"));
            if (replacing > 0)
                confirmation.Children.Add(owner.Hint($"This will replace {replacing} existing Floor tiles."));
            if (!Prompt("Move Walls tiles to Floor", confirmation, () => true, "Move tiles", defaultToCancel: true))
                return;

            var floor = walls.Select(tile => new DungeonTile
            {
                Cell = tile.Cell, Layer = DungeonLayer.Floor, AssetId = tile.AssetId, Index = tile.Index,
                Animation = tile.Animation, ImpassableTerrain = tile.ImpassableTerrain
            }).ToArray();
            dungeon.ReplaceTiles(walls.Select(tile => (tile.Cell, tile.Layer)), floor);
            Changed();
            Mode(Tool.Select);
            RenderInspector();
            status.Text = $"Moved {floor.Length} tiles from Walls to Floor.";
        }

        private void EditRoom(DungeonDefinition dungeon, DungeonRoom? current)
        {
            var bounds = current?.Area ?? selectionArea;
            if (bounds is not { } area)
                return;
            var name = new TextBox { Text = current?.Name ?? "" };
            var fields = new StackPanel();
            fields.Children.Add(owner.Labeled("Room name", name));
            var noFog = FogChoice(current?.NoFog == true);
            if (current is null) fields.Children.Add(noFog);
            if (!Prompt(current is null ? "Name room" : "Rename room", fields, () => !string.IsNullOrWhiteSpace(name.Text), "Save room"))
                return;
            var room = new DungeonRoom(current?.Id ?? Id(), name.Text.Trim(), area) {Music=current?.Music??"DUNGEON",NoFog=noFog.IsChecked==true};
            if (current is null)
                dungeon.Rooms.Add(room);
            else
                dungeon.Rooms[dungeon.Rooms.IndexOf(current)] = room;
            activeRoomId = room.Id;
            Changed();
            RenderInspector();
        }

        private void StartRoomPlaytest(DungeonDefinition dungeon, DungeonRoom room)
        {
            var start = FindRoomStart(dungeon, room, cell => dungeon.IsWalkable(cell) && !dungeon.Objects.Any(obj =>
                obj.BlocksMovement && (!obj.OpensCollision || !obj.StartsOpen) && obj.Covers(obj.Cell, cell)));
            if (start is not { } cell)
            {
                status.Text = $"'{room.Name}' has no walkable playtest start tile.";
                return;
            }
            StartPlaytest(cell, room.Name);
            if (canvas.Playtest is not null)
                canvas.CenterOn(cell);
        }

        private void DragAreaSelection(DungeonCell cell, bool first)
        {
            if (first)
                areaStart = cell;
            if (areaStart is not { } anchor)
                return;
            canvas.PreviewArea = (anchor, cell);
            canvas.InvalidateVisual();
        }

        private void FinishAreaSelection(bool commit)
        {
            if (areaStart is null)
                return;
            if (commit && canvas.PreviewArea is { } previewArea)
            {
                SetSelectedArea(DungeonArea.Between(previewArea.Start, previewArea.End));
                selectedObject = null;
                pickedEnemies.Clear();
                RenderInspector();
                status.Text = "Area selected. Fill it in Tiles, name it in Rooms, or copy and move it in Tools.";
            }
            areaStart = null;
            canvas.PreviewArea = null;
            canvas.InvalidateVisual();
        }

        private void SetSelectedArea(DungeonArea? area)
        {
            selectionArea = area;
            RefreshTerrainSelection();
            canvas.SelectionArea = area;
            canvas.InvalidateVisual();
        }

        private void CopySelectedArea()
        {
            if (map is not { } dungeon || selectionArea is not { } area)
                return;
            var copy = DungeonAreaContent.Capture(dungeon, area, out var error);
            if (copy is null)
            {
                status.Text = error;
                return;
            }
            copiedArea = copy;
            status.Text = "Area copied. Choose Tools → Paste area or press Ctrl+V in Rooms.";
            RenderInspector();
        }

        private void PreviewAreaDestination(DungeonCell cell)
        {
            var source = tool switch { Tool.MoveArea => selectionArea, Tool.PasteArea => (prefabContents ?? copiedArea)?.Area, _ => null };
            if (source is not { } area)
                return;
            if (map?.Contains(cell) == true)
                canvas.PreviewArea = (cell, cell.Offset(new DungeonCell(area.Width - 1, area.Height - 1)));
            else
                canvas.PreviewArea = null;
            canvas.InvalidateVisual();
        }

        private void ClearAreaDestination()
        {
            if (tool is not (Tool.MoveArea or Tool.PasteArea))
                return;
            canvas.PreviewArea = null;
            canvas.InvalidateVisual();
        }

        private void PlaceSelectedArea(DungeonCell destination, bool moving)
        {
            if (map is not { } dungeon || canvas.Playtest is not null || tool != (moving ? Tool.MoveArea : Tool.PasteArea))
                return;
            var content = prefabContents ?? copiedArea;
            if (moving)
            {
                if (selectionArea is not { } selectedArea)
                    return;
                content = DungeonAreaContent.Capture(dungeon, selectedArea, out var error);
                if (content is null)
                {
                    status.Text = error;
                    return;
                }
            }
            if (content is null)
                return;
            if (content.CheckDestination(dungeon, destination, moving, out var overwritten) is { } problem)
            {
                status.Text = problem;
                return;
            }
            if (overwritten > 0)
            {
                var confirmation = new StackPanel();
                confirmation.Children.Add(owner.Hint($"This will replace {overwritten} existing layered tiles at the destination."));
                if (!Prompt("Replace destination tiles?", confirmation, () => true, "Replace tiles", defaultToCancel: true))
                    return;
            }

            var destinationArea = new DungeonArea(destination, destination.Offset(new DungeonCell(content.Area.Width - 1, content.Area.Height - 1)));
            var styles = content.SmartWalls.Concat(dungeon.IndexedTiles.Where(tile => tile.WallFamily is not null && destinationArea.Contains(tile.Cell)))
                .DistinctBy(tile => (tile.AssetId, tile.WallFamily)).ToArray();
            if(!moving && stamping!=null && artLibrary.Presets.TryGetValue(stamping,out var presetArt))
                RememberArtwork(presetArt);
            SetSelectedArea(moving ? content.Move(dungeon, destination) : content.Paste(dungeon, destination, Id));
            foreach (var wall in styles)
            {
                if (WallStyle(wall) is not { } family)
                    continue;
                var anchors = dungeon.IndexedTiles.Where(tile => tile.AssetId == wall.AssetId && tile.WallFamily == wall.WallFamily)
                    .Select(tile => tile.Cell).ToArray();
                DungeonSmartWalls.Refresh(dungeon, wall.AssetId!, family, anchors);
            }
            Changed();
            if (stamping==null) Mode(Tool.Select);
            else canvas.PreviewArea=null;
            RenderInspector();
            status.Text = stamping!=null ? $"Placed {stamping.Name}. Click again or press Esc." : moving ? "Moved the selected map area." : "Pasted the copied map area.";
        }
    }
}
