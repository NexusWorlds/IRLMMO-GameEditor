using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public sealed record AdventureZone(int SoftCap=30,int HardCap=50,bool Entry=true);

internal static class MapTravel
{
    internal static bool Linked(DungeonDefinition d)=>d.Zone!=null||d.Objects.Any(o=>o.Passage?.ToMap!=null);
    // An edge route is one arm of the party's arrival cross. Its centre sits one tile inland.
    internal static DungeonCell LandingCenter(DungeonDefinition d,DungeonCell c) =>
        new(Math.Clamp(c.X,1,d.Width-2),Math.Clamp(c.Y,1,d.Height-2));
    internal static IEnumerable<DungeonCell> Arrival(DungeonDefinition d,DungeonCell c)
    {
        if(d.Width<3||d.Height<3||!d.Contains(c))yield break;
        var center=LandingCenter(d,c);
        foreach(var offset in Exploration.Cross)yield return center.Offset(offset);
    }

    internal static string? Obstacle(DungeonDefinition d,DungeonCell tile,DungeonObject? ignore=null)
    {
        if(!d.IsWalkable(tile))return d.TileAccess(tile) switch {
            DungeonTileAccess.MissingFloor=>"Missing floor",DungeonTileAccess.BlockedWall=>"Wall",
            DungeonTileAccess.BlockedFloor=>"Blocked floor",DungeonTileAccess.BlockedFloorOverlay=>"Blocked floor overlay",
            DungeonTileAccess.BlockedProp=>"Blocked prop",_=>"Outside the map"};
        if(tile==d.Exit)return "Map exit";
        foreach(var o in d.Objects){
            if(o==ignore)continue;
            if(o.Covers(o.Cell,tile)){
                if(o.BlocksMovement)return o.Name+" blocks movement";
                if(o.Passage?.Automatic==true)return "Automatic passage "+o.Name;
                if(d.Rules.Any(r=>r.SourceId==o.Id&&r.Trigger==DungeonTrigger.WalkOn))return "Walk-on trigger "+o.Name;
            }
            if(o.Kind==DungeonObjectKind.Enemy&&o.StartsAs==DungeonDisposition.Hostile&&
                o.Footprint(o.Cell).Any(p=>Math.Sqrt(Math.Pow(p.X-tile.X,2)+Math.Pow(p.Y-tile.Y,2))*(double)d.MetersPerTile<=(double)o.AggroMeters))
                return "In range of "+o.Name;
        }
        return null;
    }

    internal static string? Problem(DungeonDefinition d,DungeonCell c,DungeonObject? marker=null,bool placing=true)
    {
        if(d.Width<3||d.Height<3||!d.Contains(c))return "Pick a tile inside the map.";
        if((c.X==0||c.X==d.Width-1)&&(c.Y==0||c.Y==d.Height-1))return "Pick an edge or interior tile away from corners.";
        foreach(var tile in Arrival(d,c))
            if(Obstacle(d,tile,marker) is {} reason)return $"{reason} at ({tile}). Keep all five arrival tiles clear.";
        if(!placing)return null;
        if(d.Entrance is not {} start)return "Set the map entrance first.";
        if(start.DistanceTo(c)<=1)return "Choose a tile at least two steps from the entrance.";
        if(d.Objects.FirstOrDefault(o=>o!=marker&&o.Covers(o.Cell,c)) is {} other)return $"{other.Name} already occupies ({c}).";
        return null;
    }
    internal static bool Safe(DungeonDefinition d,DungeonCell c)=>Problem(d,c,placing:false)==null;
    internal static bool Free(DungeonDefinition d,DungeonCell c)=>Problem(d,c)==null;

    internal static DungeonCell? Nearest(DungeonDefinition d,DungeonCell origin,DungeonObject? marker)
    {
        // Search in rings of increasing Manhattan distance.
        var start=new DungeonCell(Math.Clamp(origin.X,0,d.Width-1),Math.Clamp(origin.Y,0,d.Height-1));
        for(int radius=0;radius<d.Width+d.Height;radius++){
            for(int dx=-radius;dx<=radius;dx++){
                int dy=radius-Math.Abs(dx);
                var a=new DungeonCell(start.X+dx,start.Y+dy);
                if(d.Contains(a)&&Problem(d,a,marker)==null)return a;
                var b=new DungeonCell(start.X+dx,start.Y-dy);
                if(dy!=0&&d.Contains(b)&&Problem(d,b,marker)==null)return b;
            }
        }
        return null;
    }

    internal sealed record Route(DungeonDefinition Source,DungeonObject? Local,DungeonDefinition? Target,DungeonObject? Remote)
    {
        internal string Name=>Target?.Name??Local?.Passage?.ToMap??"Missing map";
        internal string? Issue(){
            if(Target==null)return $"Load {Name} into this draft or remove the orphaned marker.";
            if(Source.Id==Target.Id||Source.Arena!=null||Target.Arena!=null)return "Choose two different travel maps.";
            if((Source.Zone==null)!=(Target.Zone==null))return "Both maps must be public adventure zones or both private.";
            foreach(var (d,o,other,partner) in new[]{(Source,Local,Target,Remote),(Target,Remote,Source,Local)}){
                if(o==null)return $"{d.Name} is missing its marker. Pick a tile to restore it.";
                if(o.Kind!=DungeonObjectKind.Teleport||!o.Interactable||o.Passage?.ToMap!=other.Id||
                    o.Passage.Automatic||o.Passage.ReturnTrip||o.BlocksMovement||partner!=null&&o.Passage.Landing!=partner.Id)
                    return $"{d.Name} has an invalid link at ({o.Cell}).";
                if(Problem(d,o.Cell,placing:false) is {} reason)return $"{d.Name} ({o.Cell}) - {reason}";
            }
            return null;
        }
    }
    internal static IEnumerable<Route> Routes(DungeonDefinition source,DungeonProject project)
    {
        var matched=new HashSet<DungeonObject>();
        foreach(var o in source.Objects.Where(o=>o.Passage?.ToMap!=null)){
            var dest=project.Dungeons.FirstOrDefault(d=>d.Id==o.Passage!.ToMap);
            // Never take a marker belonging to a different pair, even on a damaged map.
            var back=dest?.Objects.FirstOrDefault(b=>b.Id==o.Passage!.Landing&&b.Passage?.ToMap==source.Id&&b.Passage.Landing==o.Id);
            if(back!=null)matched.Add(back);
            yield return new(source,o,dest,back);
        }
        foreach(var d in project.Dungeons.Where(d=>d!=source))
            foreach(var back in d.Objects.Where(o=>o.Passage?.ToMap==source.Id&&!matched.Contains(o)))
                yield return new(source,null,d,back);
    }

    internal static void Pair(DungeonDefinition a,DungeonCell from,DungeonDefinition b,DungeonCell to)=>
        Connect(new(a,null,b,null),from,to);
    internal static void Connect(Route route,DungeonCell from,DungeonCell to)
    {
        var a=route.Source;var b=route.Target??throw new InvalidOperationException("Load the destination map first.");
        if(a.Id==b.Id||a.Arena!=null||b.Arena!=null||(a.Zone==null)!=(b.Zone==null))
            throw new InvalidOperationException("Choose two different maps with matching public or private access.");
        Validate(a,from,route.Local);Validate(b,to,route.Remote);
        var left=route.Local??New(b);var right=route.Remote??New(a);
        Set(a,from,b,left,right);Set(b,to,a,right,left);
        static void Validate(DungeonDefinition d,DungeonCell cell,DungeonObject? marker){
            if(marker!=null&&(!d.Objects.Contains(marker)||marker.Kind!=DungeonObjectKind.Teleport))
                throw new InvalidOperationException("Select a travel marker.");
            if(Problem(d,cell,marker) is {} reason)throw new InvalidOperationException(d.Name+" - "+reason);
        }
        static DungeonObject New(DungeonDefinition target)=>new(){Id=Guid.NewGuid().ToString("N"),Name="To "+target.Name,
            Kind=DungeonObjectKind.Teleport,Passage=new(){Sound="TELEPORT"}};
        static void Set(DungeonDefinition d,DungeonCell c,DungeonDefinition target,DungeonObject o,DungeonObject back){
            d.ExplorationEnabled=true;
            if(!d.Objects.Contains(o))d.Objects.Add(o);
            o.Cell=c;o.Interactable=true;o.BlocksMovement=false;
            o.Passage=(o.Passage??new()) with{ToMap=target.Id,Landing=back.Id,ReturnTrip=false,Automatic=false};
        }
    }
    internal static IEnumerable<string> Errors(DungeonDefinition d,DungeonProject p)
    {
        var routes=Routes(d,p).ToArray();
        if(!Linked(d)&&routes.Length==0)yield break;
        if(d.Zone is {} z && (z.SoftCap<1||z.HardCap<5||z.HardCap>50||z.SoftCap>z.HardCap))
            yield return "Choose a soft cap of 1 to the hard cap and a hard cap of 5 to 50 players.";
        var ids=DungeonFiles.UsedArt(d).ToHashSet();
        if(d.Width>256||d.Height>256||d.Tiles.Count>24576||d.Objects.Count>512||
           p.Assets.Where(a=>ids.Contains(a.Id)).Sum(a=>(long)a.Columns*a.Rows*a.TileWidth*a.TileHeight)>4194304)
            yield return "Split this map. Linked maps allow 256 × 256 cells, 24,576 tiles, 512 objects and 4,194,304 sheet pixels.";
        foreach(var route in routes)
            if(route.Issue() is {} reason)
                yield return $"Linked maps > {route.Name} - {reason}";
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        readonly Dictionary<string,DungeonPlaytest> travelTests=new();
        void BeginTravelTest(DungeonDefinition source,DungeonPlaytest test){
            travelTests[source.Id]=test;
            test.CrossMap=o=>{
                var dest=Project.Dungeons.FirstOrDefault(x=>x.Id==o.Passage?.ToMap);
                var back=dest?.Objects.FirstOrDefault(x=>x.Id==o.Passage?.Landing);
                if(dest==null||back==null||back.Passage?.Landing!=o.Id||MapTravel.Errors(dest,Project).Any())return false;
                if(!travelTests.TryGetValue(dest.Id,out var next)){
                    next=new DungeonPlaytest(dest,back.Cell,dest.Name);
                    BeginTravelTest(dest,next);
                }
                if(!next.Arrive(back.Cell))return false;
                canvas.Dungeon=dest;canvas.Playtest=next;canvas.Fit();canvas.InvalidateVisual();return true;
            };
        }

        void EditTravel()
        {
            if(map is not {} source||canvas.Playtest!=null)return;
            if(source.Arena!=null){status.Text="Arenas use matchmaking. Open a dungeon or adventure zone to link maps.";return;}
            CommitHistory();
            var win=new Window {Owner=owner,Title="Linked maps - "+source.Name,Width=1100,Height=790,
                MinWidth=840,MinHeight=620,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brushes.WhiteSmoke,Foreground=Brushes.Black};
            win.Content=BuildTravel(source,win.Close);
            win.ShowDialog();
        }

        DockPanel BuildTravel(DungeonDefinition source,Action close)
        {
            var root=new DockPanel{Background=Brush("#F1F5F8"),Margin=new Thickness(10)};
            var ink=Brush("#173650");var good=Brush("#11664D");var bad=Brush("#AA3424");
            var bar=new StackPanel();DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
            var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
            var gap=new Thickness(5,3,5,3);
            TextBlock Text(string s,bool bold=false)=>new(){Text=s,FontSize=bold?15:13,Foreground=ink,Margin=gap,
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            Button Action(string s,Action? click=null){
                var button=new Button{Content=s};if(click!=null)button.Click+=(_,_)=>click();
                button.Margin=gap;button.Padding=new Thickness(10,6,10,6);return button;
            }
            UniformGrid Columns(UIElement a,UIElement b)=>new(){Columns=2,Children={a,b}};
            DockPanel Row(UIElement label,UIElement control){
                var row=new DockPanel();row.Children.Add(label);row.Children.Add(control);return row;
            }
            var zone=source.Zone??new();
            var enabled=new CheckBox{Content="Public adventure zone",IsChecked=source.Zone!=null,Margin=gap,VerticalAlignment=VerticalAlignment.Center,Foreground=ink};
            var entry=new CheckBox{Content="List as entrance",IsChecked=zone.Entry,Margin=gap,VerticalAlignment=VerticalAlignment.Center,Foreground=ink};
            var soft=new TextBox{Text=zone.SoftCap.ToString(),Width=45,VerticalContentAlignment=VerticalAlignment.Center};
            var hard=new TextBox{Text=zone.HardCap.ToString(),Width=45,VerticalContentAlignment=VerticalAlignment.Center};
            var note=Text("");
            var settings=new Expander{Margin=gap,Foreground=ink,Header="Access and player limits for "+source.Name};
            var save=Action("Apply settings");
            settings.Content=new StackPanel{Children={
                new WrapPanel{Children={enabled,Text("Soft cap"),soft,Text("Hard cap"),hard,entry,save}},
                Text("Both maps must be public or both private. Public zones share players. List only starting maps as entrances. Private maps stay with the party.")}};
            var existing=MapTravel.Routes(source,Project).OrderBy(x=>x.Issue()==null).ToArray();
            var picker=new ComboBox{Margin=gap,MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center};
            foreach(var route in existing){
                string where=route.Local==null?"missing marker":$"({route.Local.Cell})";
                picker.Items.Add(new ComboBoxItem{Content=(route.Issue()==null?"Linked":"Needs repair")+"   /   "+route.Name+"   /   "+where,
                    ToolTip=route.Issue()??"Select to inspect or move either marker.",Tag=route});
            }
            picker.Items.Add(new ComboBoxItem{Content="+ New two-way link"});
            var options=Project.Dungeons.Where(d=>d!=source&&d.Arena==null).OrderBy(d=>(d.Zone==null)!=(source.Zone==null)).ThenBy(d=>d.Name).ToArray();
            var destination=new ComboBox{Margin=gap,MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center};
            foreach(var d in options)destination.Items.Add(new ComboBoxItem{Content=d.Name+(d.Zone==null?"   /   Private":"   /   Public"),Tag=d,ToolTip=d.Id});
            var left=new DungeonCanvas{Artwork=canvas.Artwork,ActorImage=canvas.ActorImage,Dungeon=source};
            var right=new DungeonCanvas{Artwork=canvas.Artwork,ActorImage=canvas.ActorImage};
            var boards=Columns(left,right);
            root.Children.Add(boards);
            var start=Text("",true);
            var aInfo=Text("");var bInfo=Text("");
            var newLink=Action("+ New link",()=>picker.SelectedIndex=existing.Length);
            var fit=Action("Fit both maps",()=>{left.Fit();right.Fit();});
            var row=new DockPanel();
            foreach(var control in new[]{fit,newLink}){DockPanel.SetDock(control,Dock.Right);row.Children.Add(control);}
            row.Children.Add(Row(Text("1   Choose a link",true),picker));bar.Children.Add(row);
            var help=new Expander{Header="How to link maps",Margin=gap,Foreground=ink};
            help.Content=new Border{Padding=new Thickness(5),Background=Brushes.White,Child=new StackPanel{Children={
                Text("1. Put both maps in the same draft. Use Pull maps for existing releases. Set an entrance on each map and match their access settings."),
                Text("2. Choose + New link. Click the tile where players should leave this map. Pick the other map on the right and click its return tile."),
                Text("3. Check both arrival areas. Create two-way link places both markers. A player or party leader uses one marker to travel to the other."),
                Text("4. To move or repair a link, select it above. Click a replacement tile on either map. Apply the change once. Remove link deletes the pair."),
                Text("5. Save the draft and validate each map. In Playtest, walk to a marker, click it, then use the return marker. Publish each changed map separately.")
            }}};
            var details=Columns(settings,help);
            settings.Expanded+=(_,_)=>{help.IsExpanded=false;details.Columns=1;help.Visibility=Visibility.Collapsed;};
            settings.Collapsed+=(_,_)=>{details.Columns=2;help.Visibility=Visibility.Visible;};
            help.Expanded+=(_,_)=>{settings.IsExpanded=false;details.Columns=1;settings.Visibility=Visibility.Collapsed;};
            help.Collapsed+=(_,_)=>{details.Columns=2;settings.Visibility=Visibility.Visible;};
            bar.Children.Add(details);
            bar.Children.Add(Text("Choose + New link to connect two maps. To move a marker, select an existing link and click a new tile on that side."));
            bar.Children.Add(Columns(start,Row(Text("3   To",true),destination)));
            bottom.Children.Add(Columns(aInfo,bInfo));
            bottom.Children.Add(Text("Click a tile on each map. The five outlined tiles must be clear for the party. Red marks a conflict. At an edge the centre shifts one tile inward. Scroll to zoom and drag with the middle button to pan."));
            var suggest=Action("Suggest safe tiles");
            suggest.ToolTip="Preview a nearby valid tile for each blocked or missing marker. Valid selections stay in place.";
            var remove=Action("Remove link...");
            var apply=Action("");
            apply.FontWeight=FontWeights.SemiBold;
            var cancel=Action("Cancel",close);cancel.IsCancel=true;
            bottom.Children.Add(new Border{Background=Brushes.White,Margin=gap,Padding=new Thickness(4),Child=note});
            var actions=new DockPanel();
            foreach(var button in new[]{apply,cancel}){DockPanel.SetDock(button,Dock.Right);actions.Children.Add(button);}
            actions.Children.Add(new WrapPanel{Children={suggest,remove}});
            bottom.Children.Add(actions);
            bottom.Children.Add(Text("After applying, save the draft. Playtest the trip in both directions. Send each changed map to Test and publish it. Creating or removing a pair changes both maps."));
            MapTravel.Route? current=null;
            bool loading=false;
            void Message(string message,bool error=false){note.Foreground=error?bad:good;note.Text=message;}
            void Locate(){
                loading=true;
                current=(picker.SelectedItem as ComboBoxItem)?.Tag as MapTravel.Route;
                newLink.IsEnabled=remove.IsEnabled=current!=null;
                destination.IsEnabled=current==null;
                destination.SelectedIndex=current==null?(options.Length>0?0:-1):Array.IndexOf(options,current.Target);
                right.Dungeon=(destination.SelectedItem as ComboBoxItem)?.Tag as DungeonDefinition;
                left.Selection=current?.Local?.Cell;
                right.Selection=current?.Remote?.Cell;
                loading=false;left.Fit();right.Fit();Refresh();
            }
            string? ShowSite(DungeonCanvas board,TextBlock info,DungeonObject? marker){
                var d=board.Dungeon;
                string? issue;
                if(d==null)issue=current!=null?"Load the missing map in this draft.":"Add another map to this draft first.";
                else if(board.Selection is not {} c)issue="Click a tile for the travel marker.";
                else issue=MapTravel.Problem(d,c,marker);
                info.Text=(board.Selection is {} at?$"({at})   ":"")+(issue??"Clear arrival");
                info.Foreground=issue==null?good:board.Selection==null?ink:bad;
                board.TravelPreview=(marker,issue==null);
                board.InvalidateVisual();
                return issue;
            }
            void Refresh(){
                start.Text="2   From "+source.Name+(source.Zone==null?"   /   Private":"   /   Public");
                var dest=right.Dungeon;
                var a=ShowSite(left,aInfo,current?.Local);var b=ShowSite(right,bInfo,current?.Remote);
                bool mismatch=dest!=null&&(dest.Zone==null)!=(source.Zone==null);
                bool broken=current?.Issue()!=null;
                bool moved=current!=null&&(left.Selection!=current.Local?.Cell||right.Selection!=current.Remote?.Cell);
                bool missing=left.Selection==null||right.Selection==null;
                var verb=current==null?"Create two-way link":broken?"Repair link":"Apply changes";
                apply.Content="4   "+verb;
                apply.IsEnabled=dest!=null&&!mismatch&&a==null&&b==null&&(current==null||broken||moved);
                apply.Background=apply.IsEnabled?Brush("#146859"):Brush("#DEE5EB");
                apply.Foreground=apply.IsEnabled?Brushes.White:ink;
                suggest.IsEnabled=dest!=null&&!mismatch&&(a!=null||b!=null);
                if(dest==null)Message(current?.Issue()??"Create or open another dungeon or adventure zone in this draft. Arenas use matchmaking.",true);
                else if(mismatch)Message("Access differs. Expand Access and player limits above or open the other map to change its settings.",true);
                else if(missing&&broken)Message(current!.Issue()!,true);
                else if(a!=null||b!=null)Message(missing?"Select both marker tiles or use Suggest safe tiles to preview a starting point.":"Choose a new tile on the side marked in red, or preview a nearby safe tile.",!missing);
                else if(current!=null&&!moved&&!broken)Message("Linked both ways. Click a map to move its marker, or select + New link to connect another map.");
                else Message($"Ready to link {source.Name} ({left.Selection}) and {dest.Name} ({right.Selection}). Choose {verb} to update the draft.");
            }
            void Suggest(){
                void Pick(DungeonCanvas board,DungeonObject? marker){
                    if(board.Dungeon is not {} d||d.Width<3||d.Height<3)return;
                    if(board.Selection is {} c&&MapTravel.Problem(d,c,marker)==null)return;
                    var near=board.Selection??d.Entrance??new DungeonCell(d.Width/2,d.Height/2);
                    board.Selection=MapTravel.Nearest(d,near,marker);
                    if(board.Selection!=null)board.Fit();
                }
                Pick(left,current?.Local);Pick(right,current?.Remote);Refresh();
                if(left.Selection==null||right.Selection==null)Message("No safe arrival found. Add a walkable five-tile cross away from entrances, exits and hazards.",true);
            }
            void Save(){
                if(!int.TryParse(soft.Text,out var s)||!int.TryParse(hard.Text,out var h)||s<1||h<5||h>50||s>h){
                    Message("Hard cap must be 5-50. Soft cap must be 1 through the hard cap.",true);return;}
                bool makePublic=enabled.IsChecked==true;
                if(makePublic!=(source.Zone!=null)&&existing.Any(x=>x.Target!=null&&(x.Target.Zone!=null)!=makePublic)){
                    Message("Changing access would break an existing link. Remove the affected link first.",true);return;}
                source.Zone=makePublic?new(s,h,entry.IsChecked==true):null;
                if(source.Zone!=null)source.ExplorationEnabled=true;
                Changed();settings.IsExpanded=false;Refresh();
                Message("Map settings applied to the draft. "+note.Text);
            }
            void Apply(){
                if(!apply.IsEnabled||right.Dungeon is not {} d||left.Selection is not {} a||right.Selection is not {} b)return;
                try{
                    var route=current??new MapTravel.Route(source,null,d,null);
                    StartEdit(d);
                    MapTravel.Connect(route,a,b);
                    Done(d,$"Linked {source.Name} ({a}) and {d.Name} ({b}).");
                }catch(InvalidOperationException ex){Message(ex.Message,true);}
            }
            void Remove(){
                if(current is not {} route)return;
                var dest=route.Target;
                var endpoints=new[]{(source,route.Local),(dest,route.Remote)}.Where(x=>x.Item1!=null&&x.Item2!=null).ToArray();
                if(endpoints.Any(x=>x.Item1!.Rules.Any(rule=>rule.SourceId==x.Item2!.Id||rule.TargetId==x.Item2.Id||rule.RequiredSwitchId==x.Item2.Id))){
                    Message("A rule uses this marker. Reassign the rule before removing the link.",true);return;}
                var names=string.Join(" and ",endpoints.Select(x=>$"{x.Item1!.Name} ({x.Item2!.Cell})"));
                if(MessageBox.Show(Window.GetWindow(root),$"Remove the travel marker(s) at {names}? The maps will remain in the draft.",
                    "Remove link",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                StartEdit(dest);
                if(route.Local!=null)source.Objects.Remove(route.Local);
                if(route.Remote!=null)dest?.Objects.Remove(route.Remote);
                Done(dest,"Removed travel markers from "+names+".");
            }
            // Save a baseline even for maps that have never been opened.
            void StartEdit(DungeonDefinition? d){
                if(d!=null&&!histories.ContainsKey(d.Id))histories.Add(d.Id,new DungeonEditHistory(d));
            }
            void Done(DungeonDefinition? d,string result){
                var first=History?.CurrentStep;
                var second=d==null?null:histories[d.Id].CurrentStep;
                if(d!=null)histories[d.Id].Record(d);
                if(selectedObject!=null&&!source.Objects.Contains(selectedObject))selectedObject=null;
                if(selectedObject!=null)selected=canvas.Selection=selectedObject.Cell;
                Changed();RenderInspector();
                bool here=first!=History?.CurrentStep;
                bool there=d!=null&&second!=histories[d.Id].CurrentStep;
                if(here&&there&&d!=null&&History!=null){
                    var pair=Guid.NewGuid();
                    History.PairWith(d.Id,pair);histories[d.Id].PairWith(source.Id,pair);
                }
                var changed=here&&there?"both maps":there?d!.Name:source.Name;
                status.Text=result+" Save the draft, playtest both ways and publish "+changed+".";
                close();
            }
            save.Click+=(_,_)=>Save();suggest.Click+=(_,_)=>Suggest();
            remove.Click+=(_,_)=>Remove();apply.Click+=(_,_)=>Apply();
            picker.SelectionChanged+=(_,_)=>Locate();
            destination.SelectionChanged+=(_,_)=>{
                if(loading)return;
                right.Dungeon=(destination.SelectedItem as ComboBoxItem)?.Tag as DungeonDefinition;
                right.Selection=null;right.Fit();Refresh();
            };
            foreach(var board in new[]{left,right}){
                board.PressCell=(cell,_)=>{board.Selection=cell;Refresh();};
                board.SizeChanged+=(_,_)=>board.Fit();
            }
            int chosen=Array.FindIndex(existing,x=>selectedObject!=null&&x.Local==selectedObject);
            picker.SelectedIndex=chosen>=0?chosen:0;
            return root;
        }
    }
}
