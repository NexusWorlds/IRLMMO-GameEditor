using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Text.Json;

namespace IRLMMO.GameEditor;

public sealed record Passage
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ToMap { get; set; }
    public string Landing { get; set; } = "";
    public bool ReturnTrip { get; set; }
    public bool Automatic { get; set; }
    public string Key { get; set; } = "";
    public string Quest { get; set; } = "";
    public string Switch { get; set; } = "";
    public string Encounter { get; set; } = "";
    public bool HideUntilReady { get; set; }
    public int DiscoverTiles { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int RespawnSeconds {get;set;}
    public int CloseSeconds { get; set; }
    public int Facing {get;set;}=-1;
    public string Style { get; set; } = "Custom";
    public string Sound { get; set; } = "OPEN";
}

internal static class Exploration
{
    internal static readonly DungeonCell[] Cross = [new(0,0), new(0,-1), new(1,0), new(0,1), new(-1,0)];
    internal static int StoneOpening(this DungeonDefinition d,DungeonObject o)=>d.StoneFit(o).Facing;
    internal static (int Facing,int Row) StoneFit(this DungeonDefinition d,DungeonObject o){
        if(o.Kind!=DungeonObjectKind.Gate || !string.IsNullOrEmpty(o.AssetId) ||
           o.InteractionVisual is {Transition:DungeonTransition.Frames} or {OpenAssetId:not null})return (-1,0);
        return DungeonGateArt.Fit(DungeonGateArt.Style(o.Passage?.Style),(dx,dy,index)=>{
            var at=o.Cell.Offset(new(dx,dy));
            foreach(var layer in DoorLayers)
                if(d.GetTile(at,layer) is {} t && t.Index==index)return t.AssetId;
            return null;
        },o.VerticalOffsetTiles==0);
    }
    internal static readonly DungeonLayer[] DoorLayers=[DungeonLayer.Floor,DungeonLayer.FloorOverlay,DungeonLayer.Walls,DungeonLayer.Props];
    internal static int Facing(this DungeonDefinition d,DungeonObject o){
        if(o.Kind!=DungeonObjectKind.Gate||o.Passage?.Style=="Trapdoor")return 0;
        if(o.Passage is {Facing:>=0 and <=3} p)return p.Facing;
        bool Wall(int x,int y)=>d.GetTile(o.Cell.Offset(new(x,y)),DungeonLayer.Walls)!=null;
        return (Wall(0,1)||Wall(0,-1))&&!Wall(1,0)&&!Wall(-1,0)?1:0;
    }
    internal static bool Enabled(this DungeonDefinition d) => d.ExplorationEnabled || d.FogRadius!=0 ||
        (d.Stories is {Length:>0} && MapTravel.Linked(d)) ||
        d.Objects.Any(o=>o.Objective || o.IsReward || o.Passage!=null || o.Kind is DungeonObjectKind.Teleport or DungeonObjectKind.Landing)
        || d.Rooms.Any(r=>r.NoFog||r.Music!="DUNGEON");
    internal static DungeonDefinition CopyMap(DungeonDefinition original,string id)
    {
        var copy=Duplicate(original,id);
        if(copy.Zone!=null)copy.EventMap=original.Kind==MapKind.Event;
        if(copy.Arena!=null)copy.Arena=copy.Arena with{MapId=null,Layout=null};
        // Travel markers are reciprocal. Copying an endpoint would create a one-way link.
        copy.Objects.RemoveAll(o=>o.Passage?.ToMap!=null);
        return copy;
    }
    internal static DungeonDefinition Duplicate(DungeonDefinition d,string id)
    {
        var node=JsonSerializer.SerializeToNode(d)!;
        node["Id"]=id;
        node["Name"]=d.Name+" (copy)";
        node["UnlockQuestId"]="";
        return node.Deserialize<DungeonDefinition>()!;
    }
    internal static DungeonObject? Destination(this DungeonDefinition d,DungeonObject o) =>
        o.Kind==DungeonObjectKind.Teleport && o.Passage?.ToMap==null ? d.Objects.FirstOrDefault(x=>x.Id==o.Passage?.Landing && x.Kind==DungeonObjectKind.Landing) :
        o.Kind==DungeonObjectKind.Landing ? d.Objects.FirstOrDefault(x=>x.Passage is {ReturnTrip:true} p && p.Landing==o.Id) : null;
    internal static IEnumerable<string> Errors(DungeonDefinition d, ContentSnapshot content)
    {
        if(!d.Enabled())yield break;
        if(d.MetersPerTile<=0.6m || d.FogRadius is <0 or >24)yield return "Exploration needs tiles of more than 0.6 metres and fog radius 0 to 24.";
        if(d.Entrance is {} entry)
        foreach(var delta in Cross)
        {
            var spot=entry.Offset(delta);
            if(!d.IsWalkable(spot)||spot==d.Exit||d.Objects.Any(o=>o.Footprint(o.Cell).Any(cell=>
                cell==spot&&(o.BlocksMovement||o.Kind==DungeonObjectKind.Teleport||d.Rules.Any(r=>r.SourceId==o.Id&&r.Trigger==DungeonTrigger.WalkOn))
                ||o.Kind==DungeonObjectKind.Enemy&&o.StartsAs==DungeonDisposition.Hostile&&
                Math.Sqrt(Math.Pow(cell.X-spot.X,2)+Math.Pow(cell.Y-spot.Y,2))*(double)d.MetersPerTile<=(double)o.AggroMeters)))
                yield return $"Clear the five entrance spaces. Unsafe arrival at {spot}.";
        }
        foreach(var o in d.Objects)
        {
            if(o.Kind is DungeonObjectKind.Teleport or DungeonObjectKind.Landing or DungeonObjectKind.Checkpoint &&
                (o.BlocksMovement||o.Cell==d.Exit||d.Objects.Any(x=>x!=o&&x.Covers(x.Cell,o.Cell)&&(x.BlocksMovement||x.Kind is DungeonObjectKind.Teleport or DungeonObjectKind.Landing))))
                yield return $"Keep {o.Name} at {o.Cell} clear of gates, exits and other portals.";
            if(o.Kind==DungeonObjectKind.Teleport && o.Passage?.ToMap==null && d.Destination(o)==null)yield return $"Choose a landing marker for {o.Name} at {o.Cell}.";
            if(o.Kind==DungeonObjectKind.Landing && d.Objects.Count(x=>x.Passage?.Landing==o.Id && x.Passage.ReturnTrip)>1)yield return $"Only one return route can use {o.Name}.";
            if(o.Passage is not {} p)continue;
            if(p.RespawnSeconds is <0 or >86400 || p.RespawnSeconds!=0 && o.Kind!=DungeonObjectKind.Rescue)
                yield return $"{o.Name} needs a rescue or quest item delay of 0–86400 seconds.";
            if(p.CloseSeconds is <0 or >3600 || p.DiscoverTiles is <0 or >12)yield return $"{o.Name} needs a close delay of 0–3600 seconds and a search radius of 0–12 tiles.";
            if(p.Switch.Length>0&&!d.Objects.Any(x=>x.Id==p.Switch&&x.Kind==DungeonObjectKind.Switch&&x!=o)
               ||p.Encounter.Length>0&&!d.Objects.Any(x=>x.EncounterId==p.Encounter)
               ||!string.IsNullOrEmpty(p.Key)&&!content.Items.Any(x=>x.Id==p.Key)
               ||!string.IsNullOrEmpty(p.Quest)&&!content.Quests.Any(x=>x.Id==p.Quest))
                yield return $"Repair the requirements on {o.Name}.";
        }
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void NewExpedition()=>CreateExpedition(false);
        private void CreateExpedition(bool treasure)
        {
            StopPreview();
            var d=new DungeonDefinition{Id=Id(),Name="The Sunken Archive",Width=28,Height=15,TargetMinutes=5,
                FogRadius=4,ExplorationEnabled=true,PartyPolicy=new IRLMMO.Authoring.PartyPolicy()};
            PaintWorkshop(d);
            var lever=d.Objects.Single(o=>o.Kind==DungeonObjectKind.Switch);
            var gate=d.Objects.Single(o=>o.Kind==DungeonObjectKind.Gate);
            gate.Name="Archive portcullis";gate.Passage=new(){Style="Portcullis",CloseSeconds=10};
            gate.InteractionVisual=new(){Transition=DungeonTransition.SlideUp,DurationMilliseconds=1100,PassableAtPercent=80,HideWhenOpen=true,OpenClearsCollision=true};
            d.Rooms.Add(new(Id(),"Guardroom",new(new(1,2),new(8,9))));
            d.Rooms.Add(new(Id(),"Upper stacks",new(new(10,2),new(18,9))){Music="BONE_RISING"});
            d.Rooms.Add(new(Id(),"Crystal vault",new(new(21,4),new(26,10))){Music="SLIME_BLOOM"});
            var floor=d.GetTile(new(3,6),DungeonLayer.Floor)!;
            for(int y=4;y<=10;y++)for(int x=21;x<=26;x++){
                DungeonCell cell=new(x,y);
                d.Paint(cell,DungeonLayer.Floor,new(){Cell=cell,AssetId=floor.AssetId,Index=floor.Index,Layer=DungeonLayer.Floor});
            }
            DungeonObject landing=new(){Kind=DungeonObjectKind.Landing,Id=Id(),Name="Upper stacks",Cell=new(22,6)};
            d.Objects.Add(landing);
            d.Objects.Add(new(){Kind=DungeonObjectKind.Teleport,Id=Id(),Name="Crystal vault",Cell=new(15,6),
                Passage=new(){Landing=landing.Id,ReturnTrip=true,Switch=lever.Id,Sound="TELEPORT"},Interactable=true});
            d.Objects.Add(new(){Kind=DungeonObjectKind.Checkpoint,Id=Id(),Name="Archive camp",Cell=new(11,6)});
            d.Objects.Add(new(){Kind=DungeonObjectKind.Gate,Id=Id(),Name="Hidden shelf",Cell=new(24,7),BlocksMovement=true,Interactable=true,
                Passage=new(){Style="Secret",DiscoverTiles=2},InteractionVisual=new(){Transition=DungeonTransition.SlideRight,DurationMilliseconds=850,HideWhenOpen=true}});
            d.Exit=new(25,9);
            if(treasure){
                var herb=owner.working.Items.FirstOrDefault(i=>i.Id=="wild_herb")??owner.working.Items.FirstOrDefault();
                if(herb==null){status.Text="Load a content snapshot with at least one item.";return;}
                d.Name="The Archivist’s Cache";
                d.Description="Rescue the archivist and open the vault cache. The herb patch is optional.";
                d.Objects.Add(new(){Id=Id(),Kind=DungeonObjectKind.Chest,Cell=new(24,8),Name="Vault cache",Interactable=true,Passage=new(),Objective=true,
                    InteractionVisual=new(){Transition=DungeonTransition.SlideUp,DurationMilliseconds=550},
                    Prize=new(){Gold=25,Minimum=3,Maximum=5,Duplicates=true,Lines=[new(){Item=herb.Id,High=2}]}});
                d.Objects.Add(new(){Id=Id(),Kind=DungeonObjectKind.Harvest,Cell=new(5,7),Name="Herb patch",Interactable=true,Passage=new(),
                    InteractionVisual=new(){HideWhenOpen=true},Prize=new(){Profession="herbalism",Personal=true,Charges=2,Respawn=10}});
                d.Objects.Add(new(){Id=Id(),Kind=DungeonObjectKind.Rescue,Cell=new(14,5),Name="Archivist",Interactable=true,Passage=new(),Objective=true,
                    InteractionVisual=new(){Transition=DungeonTransition.Fade,DurationMilliseconds=DungeonInteractionVisual.RescueFadeMs,HideWhenOpen=true}});
            }
            Project.Dungeons.Add(d);MarkDraftChanged();RefreshMaps(d);
            inspectorTab=treasure?7:6;RenderInspector();
        }
        private FrameworkElement Pick(string label,string selected,IEnumerable<Choice> choices,Action<string> apply)
        {
            var picker=Options(label,choices,selected);
            picker.SelectionChanged+=(_,_)=>{if(picker.SelectedValue is string value){apply(value);Changed();}};
            return owner.Labeled(label,picker);
        }
        private StackPanel ExploreSettings(DungeonDefinition d)
        {
            var panel=Editable(d);
            if(d.Zone==null)Check(panel,"Exploration and five arrival spaces",nameof(d.ExplorationEnabled));
            else panel.Children.Add(owner.Hint("Shared maps need five clear arrival spaces around the entrance."));
            Fields(panel,("Party sight radius (tiles)",nameof(d.FogRadius),false));
            panel.Children.Add(owner.Hint("A radius of 1 to 24 tiles reveals a circle with soft edges. The circle follows the room edge and wraps around pillars. Closed doors hide the next room. An opening gate reveals the view when it becomes passable. Explored areas stay visible to the party. Use 0 for no fog anywhere, or select a named room in Rooms to clear just that room on entry."));
            panel.Children.Add(owner.Hint("Use Tools → Select area, then name it in Rooms. Click an area below to focus the canvas. Cyan links connect portals. Gold marks arrivals."));
            var extent=d.IndexedTiles.Select(t=>t.Cell).Concat(d.Rooms.SelectMany(r=>new[]{r.Area.Start,r.Area.End})).Concat(d.Objects.Select(o=>o.Cell)).ToArray();
            int minX=extent.Length>0?extent.Min(c=>c.X):0,minY=extent.Length>0?extent.Min(c=>c.Y):0;
            int cols=extent.Length>0?extent.Max(c=>c.X)-minX+1:d.Width,rows=extent.Length>0?extent.Max(c=>c.Y)-minY+1:d.Height;
            double k=Math.Min(254.0/Math.Max(1,cols),154.0/Math.Max(1,rows));
            double ox=(270-cols*k)/2-minX*k,oy=(170-rows*k)/2-minY*k;
            var nav=new Canvas{Width=270,Height=170,Background=new SolidColorBrush(Color.FromRgb(16,29,48)),ClipToBounds=true};
            Point At(DungeonCell cell)=>new(ox+(cell.X+.5)*k,oy+(cell.Y+.5)*k);
            var geometry=new StreamGeometry();
            using(var g=geometry.Open())
            foreach(var row in d.IndexedTiles.Where(t=>t.Layer==DungeonLayer.Floor&&d.IsWalkable(t.Cell)).GroupBy(t=>t.Cell.Y))
            {
                int last=-2;
                foreach(int x in row.Select(t=>t.Cell.X).Order()){
                    if(x!=last+1)g.BeginFigure(new(ox+x*k,oy+(row.Key+.5)*k),false,false);
                    g.LineTo(new(ox+(x+1)*k,oy+(row.Key+.5)*k),true,false);last=x;
                }
            }
            geometry.Freeze();
            nav.Children.Add(new System.Windows.Shapes.Path{Data=geometry,Stroke=Brushes.SlateGray,StrokeThickness=Math.Max(.7,k)});
            foreach(var room in d.Rooms.OrderByDescending(r=>r.Area.Width*r.Area.Height)){
                var r=new Border{Width=Math.Max(7,room.Area.Width*k),Height=Math.Max(7,room.Area.Height*k),
                    BorderBrush=Brushes.LightSkyBlue,BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromArgb(48,56,162,197)),
                    ToolTip=room.Name+" · "+room.Music};
                Canvas.SetLeft(r,ox+room.Area.Start.X*k);Canvas.SetTop(r,oy+room.Area.Start.Y*k);
                r.MouseLeftButtonDown+=(_,args)=>{args.Handled=true;activeRoomId=room.Id;canvas.FocusArea(room.Area);RenderInspector();};
                nav.Children.Add(r);
            }
            foreach(var o in d.Objects.Where(o=>o.Kind==DungeonObjectKind.Teleport))
                if(d.Destination(o) is {} dest){
                    var l=At(o.Cell);var r=At(dest.Cell);
                    nav.Children.Add(new Line{X1=l.X,Y1=l.Y,X2=r.X,Y2=r.Y,Stroke=Brushes.Cyan,StrokeThickness=2,IsHitTestVisible=false});
                }
            foreach(var o in d.Objects.Where(o=>o.Kind is DungeonObjectKind.Teleport or DungeonObjectKind.Landing or DungeonObjectKind.Checkpoint or DungeonObjectKind.Gate)){
                var pos=At(o.Cell);
                var dot=new Ellipse{Height=8,Width=8,Stroke=Brushes.White,Fill=o.Kind switch{DungeonObjectKind.Gate=>Brushes.IndianRed,DungeonObjectKind.Checkpoint=>Brushes.Gold,_=>Brushes.DarkCyan},ToolTip=o.Name};
                Canvas.SetLeft(dot,pos.X-4);Canvas.SetTop(dot,pos.Y-4);
                dot.MouseLeftButtonDown+=(_,args)=>{args.Handled=true;selectedObject=o;selected=o.Cell;inspectorTab=1;canvas.CenterOn(o.Cell);RenderInspector();};
                nav.Children.Add(dot);
            }
            if(d.Entrance is {} start)foreach(var delta in Exploration.Cross){
                var pos=At(start.Offset(delta));var dot=new Ellipse{Height=4,Width=4,Fill=Brushes.Gold,IsHitTestVisible=false};
                Canvas.SetLeft(dot,pos.X-2);Canvas.SetTop(dot,pos.Y-2);nav.Children.Add(dot);
            }
            nav.MouseLeftButtonDown+=(_,args)=>{var p=args.GetPosition(nav);var cell=new DungeonCell((int)((p.X-ox)/k),(int)((p.Y-oy)/k));if(d.Contains(cell))canvas.CenterOn(cell);};
            panel.Children.Add(nav);
            if(ActiveRoom is {} current){
                panel.Children.Add(Pick(current.Name+" · music",current.Music,new[]{new Choice("DUNGEON","Necropolis"),new Choice("WORLD","Reborn"),
                    new Choice("TAVERN","Lighthold Tavern"),new Choice("BONE_RISING","Mausoleum"),new Choice("SLIME_BLOOM","Crystal Caves")},v=>current.Music=v));
            }
            foreach(var room in d.Rooms)panel.Children.Add(owner.Button(room.Name+" · "+room.Music.Replace("_"," "),()=>{activeRoomId=room.Id;canvas.FocusArea(room.Area);RenderInspector();}));
            return panel;
        }
        private void PassageSettings(StackPanel parent,DungeonDefinition d,DungeonObject o)
        {
            if(!o.IsReward && o.Kind is not (DungeonObjectKind.Teleport or DungeonObjectKind.Gate or DungeonObjectKind.Switch or DungeonObjectKind.Prop))return;
            if(o.Kind==DungeonObjectKind.Gate){
                foreach(var row in new[]{new[]{"Wooden","Rock","Secret"},new[]{"Trapdoor","Portcullis","Custom"}})
                parent.Children.Add(Buttons(row.Select(style=>owner.Button(style,()=>{
                    o.Interactable=true;o.BlocksMovement=true;o.Passage??=new();o.Passage.Style=style;
                    o.Passage.DiscoverTiles=style=="Secret"?2:0;
                    if(style!="Custom")o.InteractionVisual=new(){Transition=style switch{"Rock" or "Secret"=>DungeonTransition.SlideRight,"Trapdoor"=>DungeonTransition.SlideDown,"Wooden"=>DungeonTransition.SlideLeft,_=>DungeonTransition.SlideUp},
                        DurationMilliseconds=style=="Rock"?1800:800,PassableAtPercent=85,HideWhenOpen=true,OpenClearsCollision=true};
                    Changed();RenderInspector();
                })).ToArray()));
            }
            if(o.Kind==DungeonObjectKind.Gate)DoorPreview(parent,d,o);
            if(o.Passage is not {} path){
                parent.Children.Add(owner.Button("Add exploration settings",()=>{o.Passage=new();Changed();RenderInspector();}));return;
            }
            var p=Editable(path);parent.Children.Add(p);
            if(o.Kind==DungeonObjectKind.Teleport && path.ToMap!=null)
                p.Children.Add(owner.Hint("Two-way travel to "+(Project.Dungeons.FirstOrDefault(x=>x.Id==path.ToMap)?.Name??"missing map")+". Open Linked maps to view or move both ends."));
            else if(o.Kind==DungeonObjectKind.Teleport){
                p.Children.Add(ObjectControl("Landing",d.Objects.Where(x=>x.Kind==DungeonObjectKind.Landing),path.Landing,v=>path.Landing=v));
                Check(p,"Allow return from landing",nameof(path.ReturnTrip));Check(p,"Automatic on entry",nameof(path.Automatic));
                p.Children.Add(owner.Button("Show landing",()=>{if(d.Destination(o) is {} dest)canvas.CenterOn(dest.Cell);}));
            }
            if(o.Kind==DungeonObjectKind.Gate){
                p.Children.Add(owner.Hint(path.Style+" door · choose closed art and preview its transition below."));
                Fields(p,("Auto-close delay (seconds)",nameof(path.CloseSeconds),false));
                p.Children.Add(owner.Hint("Use 0 to keep the door open."));
            }
            if(o.Kind==DungeonObjectKind.Rescue){
                p.Children.Add(Pick("Interaction",path.Style=="Pickup"?"Pickup":"Rescue",
                    new[]{new Choice("Rescue","Rescue NPC"),new Choice("Pickup","Collect quest item")},v=>{path.Style=v;RenderInspector();}));
                Fields(p,("Respawn delay (seconds)",nameof(path.RespawnSeconds),false));
                p.Children.Add(owner.Hint("0 means once per run. A timer brings it back for everyone. Each reuse counts toward the quest. Quest items take no bag space."));
            }
            p.Children.Add(Pick("Sound",path.Sound,new[]{"OPEN","TELEPORT","CLOSE","NONE"}.Select(s=>new Choice(s,s)),v=>path.Sound=v));
            Fields(p,("Discovery radius (tiles)",nameof(path.DiscoverTiles),false));
            p.Children.Add(owner.Hint("Use 0 for a public marker."));
            if (o.Kind == DungeonObjectKind.Chest)
            {
                p.Children.Add(Pick("Chest visibility", path.HideUntilReady ? "Hidden" : "Visible",
                    new[] { new Choice("Visible", "Always visible (locked until ready)"),
                            new Choice("Hidden", "Hide until conditions are met") },
                    value => { path.HideUntilReady = value == "Hidden"; Changed(); RenderInspector(); }));
                p.Children.Add(owner.Hint("Always visible shows the chest after discovery. Keys, quests and switches still lock it. Choose Hide to reveal it only after all requirements are met. Set discovery radius to 0 to remove the extra proximity requirement."));
            }
            else Check(p,"Hide until conditions are met",nameof(path.HideUntilReady));
            p.Children.Add(owner.RecordLookup("Require carried key · kept",nameof(path.Key),owner.working.Items,true));
            p.Children.Add(owner.RecordLookup("Require completed quest",nameof(path.Quest),owner.working.Quests,true));
            if (!string.IsNullOrEmpty(path.Switch))
            {
                var key = d.Objects.FirstOrDefault(x => x.Id == path.Switch && x.Kind == DungeonObjectKind.Switch);
                p.Children.Add(owner.Hint(key == null ? "Switch lock needs repair." : $"Locked by {key.Name} at {key.Cell}."));
                p.Children.Add(owner.Button("Edit lock in Rules", () =>
                {
                    lockTarget = o.Id;
                    inspectorTab = 2;
                    RenderInspector();
                }));
            }
            p.Children.Add(Pick("Require defeated encounter",path.Encounter,new[]{new Choice("","None")}.Concat(d.Encounters.Select(x=>new Choice(x.Id,x.Name))),v=>path.Encounter=v));
            if(!o.IsReward && o.Kind!=DungeonObjectKind.Teleport)p.Children.Add(owner.Button("Remove exploration settings",()=>{o.Passage=null;Changed();RenderInspector();}));
        }
    }
}
