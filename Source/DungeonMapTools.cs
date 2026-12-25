using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private readonly CheckBox showRoutes=new() {Content="Show connectivity"};
        private readonly CheckBox liveShadows=new() {Content="Update after edits on this map"};
        private readonly CheckBox wallShadows=new() {Content="Walls",IsChecked=true};
        private readonly CheckBox propShadows=new() {Content="Props",IsChecked=true};
        private readonly CheckBox limitShadows=new() {Content="Selected rectangle only"};
        private readonly CheckBox exactFrame=new() {Content="Exact frame only"};
        private readonly CheckBox limitReplace=new() {Content="Selected rectangle only"};
        private readonly TextBox prefabName=new() {MaxLength=64};
        private readonly ComboBox prefabList=new() {DisplayMemberPath=nameof(DungeonDefinition.Name)};
        private readonly DungeonCanvas prefabPreview=new() {Height=140,IsHitTestVisible=false};
        private TextBlock routeReport=null!, prefabInfo=null!, replaceInfo=null!;
        private Button applyReplace=null!;
        private Expander replacePanel=null!;
        private int issue;
        private bool liveUpdate;
        private DungeonDefinition? stamping;
        private DungeonAreaContent? prefabContents;

        private FrameworkElement BuildMapUtilities()
        {
            var panel=new StackPanel();
            Button Action(string text,Action run)
            {
                var b=EditButton(text,run);
                b.Margin=new Thickness(2);
                b.Padding=new Thickness(3,5,3,5);
                b.HorizontalAlignment=HorizontalAlignment.Stretch;
                return b;
            }
            UniformGrid Pair(UIElement a,UIElement b)=>new() {Columns=2,Children={a,b}};
            Expander Section(string title,params UIElement[] controls)
            {
                var body=new StackPanel {Margin=new Thickness(2,3,2,4)};
                foreach (var control in controls) body.Children.Add(control);
                var section=new Expander {Header=title,Content=body,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Margin=new Thickness(0,4,0,4)};
                panel.Children.Add(section);
                return section;
            }
            showRoutes.Click+=(_,_)=>RefreshConnectivity();
            panel.Children.Add(showRoutes);
            routeReport=owner.Hint("");
            panel.Children.Add(routeReport);
            panel.Children.Add(Pair(Action("Next issue",NextIssue),Action("Fit map",canvas.Fit)));
            liveShadows.Click+=(_,_) =>
            {
                if (liveShadows.IsChecked==true)
                {
                    limitShadows.IsChecked=false;
                    GenerateShadows(false);
                }
                limitShadows.IsEnabled=liveShadows.IsChecked!=true;
            };
            Section("Automatic shadows",Pair(wallShadows,propShadows),limitShadows,liveShadows,
                Pair(Action("Generate",()=>GenerateShadows(false)),Action("Clear",()=>GenerateShadows(true))),
                owner.Hint("Hand-painted shadows stay in place. Clear removes generated shadows and stops live updates."));
            replaceInfo=owner.Hint("Choose a destination in Tiles, then click Pick source and sample a map tile.");
            applyReplace=Action("Apply",ApplyReplacement);
            applyReplace.IsEnabled=false;
            replacePanel=Section("Replace matching tiles",replaceInfo,exactFrame,limitReplace,Action("Pick source",BeginReplacement),
                Pair(applyReplace,Action("Cancel",()=>Mode(Tool.Select))),
                owner.Hint("The default replaces the whole material, including variations and corners. Exact mode copies one selected frame."));
            exactFrame.Click+=(_,_)=>BeginReplacement();
            limitReplace.Click+=(_,_)=>BeginReplacement();
            prefabInfo=owner.Hint("Select a rectangle including whole objects and both halves of each wall.");
            prefabList.SelectionChanged+=(_,_)=>RefreshPrefabPreview();
            prefabPreview.SizeChanged+=(_,_)=>prefabPreview.Fit();
            prefabPreview.Artwork=(id,i)=>images.Tile(Project.Assets.FirstOrDefault(a=>a.Id==id)??artLibrary.Sheet(id)?.Asset,i);
            prefabPreview.ActorImage=o=>canvas.ActorImage?.Invoke(o);
            Section("Reusable prefabs",Action("Select rectangle",SelectMapArea),owner.Labeled("New prefab name",prefabName),
                Action("Save selection",SavePrefab),owner.Labeled("Draft and built-in prefabs",prefabList),prefabPreview,prefabInfo,
                Pair(Action("Stamp",StampPrefab),Action("Delete",RemovePrefab)));
            Section("Linked maps",owner.Hint("Choose two maps and click one clear tile on each. Create the link once for travel in both directions."),
                Action("Open Linked maps",EditTravel));
            Section("Map stitching",owner.Hint("Align two maps and join them as a new map. Your originals stay separate."),
                Action("Stitch maps…",OpenStitcher));
            var page=Page(panel);
            panel.Margin=new Thickness(6,7,6,10);
            return page;
        }

        private void RefreshConnectivity()
        {
            issue=0;
            canvas.Connectivity=null;
            routeReport.Text="Green is reachable. Amber assumes open gates and unlocked portals. Red is disconnected.";
            if (showRoutes.IsChecked==true && map!=null)
            {
                try
                {
                    var report=new DungeonConnectivity(map);
                    canvas.Connectivity=report;
                    routeReport.Text=report.Summary+"\nGreen · now     Amber · conditional\nRed · isolated     Pink · check door";
                }
                catch (ArgumentException) {routeReport.Text="Check duplicate object and encounter IDs with Validate.";}
            }
            canvas.InvalidateVisual();
        }

        private void NextIssue()
        {
            if (showRoutes.IsChecked!=true) {showRoutes.IsChecked=true;RefreshConnectivity();}
            if (canvas.Connectivity is not { Issues.Count:>0 } report)
            {
                status.Text="No disconnected areas or suspect doorways found.";
                return;
            }
            var (cell,label)=report.Issues[issue++%report.Issues.Count];
            canvas.FocusArea(new(cell.Offset(new(-7,-6)),cell.Offset(new(7,6))));
            status.Text=$"{label} at {cell}.";
        }

        private int RefreshShadows(bool clear,DungeonArea? area)
        {
            if (map==null) return 0;
            var art=availableArt.Select(a=>artLibrary.Sheet(a.Asset.Id)).OfType<DungeonArtSheet>()
                .Where(s=>s.BaseSeries=="Shadows" && s.Pack is "Interior" or "Dungeon" or "Town")
                .OrderBy(s=>Math.Abs(s.Width-paletteResolution)).FirstOrDefault()?.Asset;
            if (!clear && art==null) return -1;
            int count=DungeonShadows.Apply(map,clear ? null : art,wallShadows.IsChecked==true,propShadows.IsChecked==true,area);
            if (!clear && count>0) RememberArtwork(art);
            return count;
        }

        private void GenerateShadows(bool clear)
        {
            if (map==null || canvas.Playtest!=null || strokeInProgress) return;
            if (limitShadows.IsChecked==true && selectionArea==null) {status.Text="Select a rectangle first.";return;}
            if (clear) {liveShadows.IsChecked=false;limitShadows.IsEnabled=true;}
            int count=RefreshShadows(clear,limitShadows.IsChecked==true ? selectionArea : null);
            if (count<0) {status.Text="Locate the Dungeon, Interior or Town shadow sheet first.";return;}
            liveUpdate=true;
            try {Changed();} finally {liveUpdate=false;}
            status.Text=clear ? $"Removed {count} generated shadows." : $"Generated {count} shadow tiles.";
        }

        private void BeginReplacement()
        {
            if (map==null || canvas.Playtest!=null || Art==null) return;
            Mode(Tool.Replace);
            sidebarTabs.SelectedIndex=3;
            replacePanel.IsExpanded=true;
            replacePanel.BringIntoView();
            replaceInfo.Text=$"Destination · {Family?.Name}"+(exactFrame.IsChecked==true ? $" #{frame}" : "")+
                "\nClick a source tile on the map.";
        }

        private void StageReplacement(DungeonCell cell)
        {
            if (map==null || Art is not {} art || Family is not {} family) return;
            canvas.Construction=null;
            canvas.InvalidateVisual();
            applyReplace.IsEnabled=false;
            bool exact=exactFrame.IsChecked==true;
            if (limitReplace.IsChecked==true && selectionArea==null) {status.Text="Select a rectangle first.";return;}
            var wall=family.SmartWall && !exact ? new BuildingWall(art,family) : null;
            var target=exact ? null : terrain;
            var level=wall!=null ? DungeonLayer.Walls : target?.Layer ?? Layer;
            var styles=Project.Assets.Where(a=>artLibrary.Sheet(a.Id)!=null).SelectMany(TerrainSets).ToArray();
            var tile=new DungeonTile {Cell=cell,Layer=level,AssetId=art.Id,Index=frame,Animation=SelectedAnimation(frame),
                ImpassableTerrain=level==DungeonLayer.Floor && family.ImpassableTerrain,
                WalkableSurface=level==DungeonLayer.FloorOverlay && family.WalkableSurface,
                ShadowOverWalls=level==DungeonLayer.Shadows && Equals(packs.SelectedItem,"Interior"),
                CollisionOverride=level==DungeonLayer.Props && SelectedAnimation(frame)!=null ? false : null};
            var plan=new DungeonConstruction(map,wall,artLibrary,(draft,set)=>StartTerrain(set,false,draft));
            try
            {
                if (plan.Replace(cell,level,limitReplace.IsChecked==true ? selectionArea : null,styles,target,tile,exact || target==null && wall==null))
                {
                    if (target==null && wall==null) plan.Assets.Assets.Add(art);
                    canvas.Construction=plan;
                    applyReplace.IsEnabled=true;
                }
                replaceInfo.Text=$"Destination · {family.Name}\n"+plan.Message;
                status.Text=plan.Message;
            }
            catch (Exception ex) when (IsFileError(ex)) {status.Text=ex.Message;}
        }

        private void ApplyReplacement()
        {
            if (tool!=Tool.Replace || canvas.Construction is not {} plan || canvas.Playtest!=null || map==null) return;
            plan.Commit(Project);
            Mode(Tool.Select);
            Changed();
            status.Text=$"Replaced {plan.MatchCount} matches.";
        }

        private void RefreshPrefabs(DungeonDefinition? selected=null)
        {
            var prior=selected ?? prefabList.SelectedItem as DungeonDefinition;
            var choices=Project.Prefabs.Concat(artLibrary.Presets.Where(p=>System.IO.File.Exists(images.PathFor(p.Value))).Select(p=>p.Key)).ToArray();
            prefabList.ItemsSource=choices;
            prefabList.SelectedItem=prior!=null && choices.Contains(prior) ? prior : choices.FirstOrDefault();
            RefreshPrefabPreview();
        }

        private void RefreshPrefabPreview()
        {
            var item=prefabList.SelectedItem as DungeonDefinition;
            prefabPreview.Dungeon=item;
            prefabPreview.Visibility=item==null ? Visibility.Collapsed : Visibility.Visible;
            prefabPreview.Fit();
            prefabInfo.Text=item==null ? "Select a rectangle and save it for reuse on any map in this draft." :
                $"{item.Width} × {item.Height} tiles · {item.Objects.Count} objects\nClick repeatedly to stamp. Esc stops.";
        }

        private void SavePrefab()
        {
            if (map==null || canvas.Playtest!=null) return;
            if (selectionArea is not {} area) {status.Text="Select a rectangle first.";return;}
            string name=prefabName.Text.Trim();
            if (name.Length==0) name=$"Prefab {Project.Prefabs.Count+1}";
            if (Project.Prefabs.Any(p=>p.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
            {status.Text="Choose a unique prefab name.";return;}
            var item=DungeonPrefabs.Capture(map,area,name,out var error);
            if (item==null) {status.Text=error;return;}
            Project.Prefabs.Add(item);
            prefabName.Clear();
            RefreshPrefabs(item);
            MarkDraftChanged();
            status.Text=$"Saved {name} in this draft.";
        }

        private void StampPrefab()
        {
            if (map==null || canvas.Playtest!=null || prefabList.SelectedItem is not DungeonDefinition item) return;
            var contents=DungeonAreaContent.Capture(item,DungeonPrefabs.Bounds(item),out var error);
            if (contents==null) {status.Text=error;return;}
            Mode(Tool.PasteArea);
            stamping=item;
            prefabContents=contents;
            status.Text=$"Stamp {item.Name} · click the top-left tile. Esc stops.";
        }

        private void RemovePrefab()
        {
            if (prefabList.SelectedItem is not DungeonDefinition item || canvas.Playtest!=null) return;
            if(artLibrary.Presets.ContainsKey(item)){status.Text="Built-in prefab. Stamp and save a selection to make your own copy.";return;}
            var panel=new StackPanel();
            panel.Children.Add(owner.Hint($"Delete {item.Name} from this draft’s library? Already placed copies stay on their maps."));
            if (!Prompt("Delete prefab",panel,()=>true,"Delete",true)) return;
            Mode(Tool.Select);
            Project.Prefabs.Remove(item);
            RefreshPrefabs();
            MarkDraftChanged();
        }
    }
}
