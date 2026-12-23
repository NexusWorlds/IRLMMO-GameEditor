using System.Windows.Controls;
using System.Windows.Input;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private DungeonCell? buildStart, hoveredEnd;
        private TerrainBrush? floodSet;
        private bool waitingForEnd, pickingEnd;
        private int buildSeed;

        private void StartBuilder(Tool kind)
        {
            if (map==null || canvas.Playtest!=null) return;
            if (kind!=Tool.Decorate && BuildFloor==null) { status.Text="Choose a floor first."; return; }
            if (kind==Tool.Flood) floodSet=BuildFloor;
            Mode(kind);
        }

        private void ClearConstruction()
        {
            buildStart=hoveredEnd=null;
            waitingForEnd=pickingEnd=false;
            canvas.Construction=null;
            canvas.Scatter=null;
            canvas.TerrainOutline=null;
            canvas.InvalidateVisual();
        }

        private void HoverBuilder(DungeonCell cell)
        {
            if (map?.Contains(cell)!=true) return;
            if (tool==Tool.Decorate)
                canvas.TerrainOutline=TerrainBrush.Footprint(cell,(int)scatterWidth.SelectedItem);
            else if (tool==Tool.Corridor && waitingForEnd && hoveredEnd!=cell)
            {
                hoveredEnd=cell;
                PreviewConstruction(cell);
            }
            canvas.InvalidateVisual();
        }

        private void DragBuilder(DungeonCell cell,bool first)
        {
            if (map==null) return;
            if (tool==Tool.Flood)
            {
                if (!first || floodSet is not { } material) return;
                var limited=floodSelection.IsChecked==true && sidebarTabs.SelectedIndex==2;
                if (limited && selectionArea==null) {status.Text="Select a rectangle first or turn off the limit.";return;}
                var styles=Project.Assets.Where(a=>artLibrary.Sheet(a.Id)!=null).Append(material.Art)
                    .DistinctBy(a=>a.Id).SelectMany(TerrainSets);
                var cells=DungeonFlood.Region(map,cell,material.Layer,styles,limited ? selectionArea : null);
                if (cells.Count==0) {status.Text="Pick an unblocked tile inside the region.";return;}
                try
                {
                    var fill=StartTerrain(material,false);
                    fill.Add(cells);
                    canvas.TerrainPreview=fill;
                    status.Text=$"Flood fill · {cells.Count} connected tiles";
                }
                catch (Exception e) when (IsFileError(e)) {status.Text=e.Message;}
            }
            else if (tool==Tool.Decorate)
            {
                if (first)
                {
                    var choices=scatterGallery.Children.OfType<CheckBox>().Where(b=>b.IsChecked==true)
                        .Select(b=>(Decoration)b.Tag).ToArray();
                    if (choices.Length==0 || builderSheet==null) {status.Text="Check at least one decoration first.";return;}
                    canvas.Scatter=new(map,builderSheet.Asset,choices,(int)scatterWidth.SelectedItem,(int)scatterRate.Value,
                        (int)scatterGap.SelectedItem,scatterSolid.IsChecked==true,scatterMatch.IsChecked==true ? BuildFloor : null,
                        Random.Shared.Next());
                }
                if (canvas.Scatter is not { } scatter) return;
                scatter.Drag(cell);
                canvas.TerrainOutline=TerrainBrush.Footprint(cell,(int)scatterWidth.SelectedItem);
                status.Text=$"Decorations · {scatter.Props.Count} objects";
            }
            else
            {
                if (first)
                {
                    pickingEnd=waitingForEnd;
                    if (!waitingForEnd)
                    {
                        buildStart=cell;
                        buildSeed=Random.Shared.Next();
                    }
                }
                PreviewConstruction(cell);
            }
            canvas.InvalidateVisual();
        }

        private void PreviewConstruction(DungeonCell cell)
        {
            if (map==null || buildStart is not { } start || BuildFloor is not { } floor) return;
            canvas.Construction=null;
            canvas.TerrainOutline=tool==Tool.Room ? DungeonArea.Between(start,cell) : new DungeonArea(start,start);
            if (tool==Tool.Corridor && start==cell)
            {
                status.Text="Choose the other end of the corridor. Esc cancels.";
                return;
            }
            if (tool==Tool.Corridor) pickingEnd=true;
            try
            {
                var plan=new DungeonConstruction(map,BuildWall,artLibrary,
                    (draft,set)=>StartTerrain(set,false,draft,buildSeed));
                string name=roomName.Text.Trim();
                if (name.Length==0)
                {
                    int n=map.Rooms.Count+1;
                    do name=$"Room {n++}"; while (map.Rooms.Any(r=>r.Name==name));
                }
                bool ok=tool==Tool.Room
                    ? plan.BuildRoom(DungeonArea.Between(start,cell),floor,BuildTrim,(RoomOpening)roomDoor.SelectedItem,name)
                    : plan.Connect(start,cell,floor,(int)routeWidth.SelectedItem,linePassage.IsChecked==true);
                if (ok) canvas.Construction=plan;
                status.Text=plan.Message;
            }
            catch (Exception e) when (IsFileError(e)) {status.Text=e.Message;}
        }

        private void FinishBuilder(bool commit)
        {
            if (commit && tool==Tool.Corridor && !pickingEnd && buildStart!=null)
            {
                waitingForEnd=true;
                return;
            }
            if (commit && map!=null)
            {
                if (canvas.Construction is { } plan)
                {
                    plan.Commit(Project);
                    if (plan.Room!=null)
                    {
                        activeRoomId=plan.Room.Id;
                        roomName.Clear();
                        RenderInspector();
                    }
                    Changed();
                    status.Text=plan.Message+" added.";
                }
                if (canvas.Scatter is { } scatter)
                {
                    if (scatter.Props.Count>0)
                    {
                        RememberArtwork(scatter.Art);
                        map.Objects.AddRange(scatter.Props);
                        Changed();
                        status.Text=$"Placed {scatter.Props.Count} decorations. Drag again to add more.";
                    }
                    else status.Text="No placements. Try more space, smaller props or a higher density.";
                }
            }
            ClearConstruction();
        }
    }
}
