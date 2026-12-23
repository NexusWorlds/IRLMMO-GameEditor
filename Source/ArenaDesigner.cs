using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    internal Func<DungeonProject>? ArenaProject {get;init;}
    internal Action? QueueManager {get;init;}
    void OpenQueues(object sender,RoutedEventArgs args){QueueManager?.Invoke();RefreshSeasonMaps();}
    void EditArena(object sender,RoutedEventArgs args)
    {
        if(EventId.Text.Trim()!="frostlight"){Status.Text="Select Frostlight Festival first.";return;}
        var project=ArenaProject?.Invoke();
        if(project==null)return;
        var menu=new ContextMenu {PlacementTarget=(Button)sender};
        foreach(var map in project.Dungeons.Where(m=>m.Arena!=null)){
            var item=new MenuItem{Header=map.Name+"   ·   "+map.Id,IsChecked=doc.Arena?.MapId==map.Id};
            item.Click+=(_,_)=>{
                try{
                    var village=project.Dungeons.FirstOrDefault(m=>m.Id=="frostlight_bellrunner");
                    if(village==null||DungeonFiles.UsedArt(map).Except(DungeonFiles.UsedArt(village)).Any())
                        throw new InvalidDataException("Use only sheets also present on the marshal’s village map. Sync the village before attaching.");
                    doc.Arena=DungeonFiles.CompileArena(map,project);
                    dirty=true;UpdateSeasonHeader();RefreshSeasonMaps();
                    Status.Text=map.Name+" attached. Save the season. After editing the map, attach it again before publishing.";
                }catch(Exception ex){Status.Text=ex.Message;}
            };
            menu.Items.Add(item);
        }
        if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header="Create a map with Map Editor → + New Map → Arena",IsEnabled=false});
        if(doc.Arena!=null){
            var remove=new MenuItem{Header="Detach "+doc.Arena.Title};
            remove.Click+=(_,_)=>{doc.Arena=null;dirty=true;UpdateSeasonHeader();RefreshSeasonMaps();Status.Text="Arena removed from this draft.";};
            menu.Items.Add(remove);
        }
        menu.IsOpen=true;
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private string arenaRole="pile";
        private void NewArena(string name)
        {
            try{
                StopPreview();
                var next=DungeonFiles.Snowgrounds(Project,artLibrary,images,Id());
                next.Name=name;
                RefreshAssets(artLibrary.Sheets.Single(s=>s.Pack=="Frostlight" && s.Width==64).Asset);
                Project.Dungeons.Add(next);
                MarkDraftChanged();
                RefreshMaps(next);
            }catch(Exception ex){status.Text=ex.Message;}
        }

        private StackPanel? ArenaSettings(DungeonDefinition dungeon)
        {
            if(dungeon.Arena is not {} r)return null;
            var panel=Editable(r);
            panel.Children.Add(owner.Labeled("Arena type",new ComboBox{ItemsSource=new[]{"Snowball Fight"},SelectedIndex=0}));
            var memberships=owner.Hint("");
            void RefreshQueues(){
                var names=owner.QueueChoices().Queues.Where(q=>q.Maps.Contains(dungeon.Id)).Select(q=>q.Title).ToArray();
                memberships.Text=names.Length==0?"No queues assigned":string.Join(", ",names);
            }
            RefreshQueues();
            panel.Children.Add(memberships);
            panel.Children.Add(owner.Button("Assign to queues…",()=>{owner.ManageQueues(dungeon.Id);RefreshQueues();}));
            panel.Children.Add(owner.Label("Queue modes"));
            var modes=new WrapPanel();
            foreach(var mode in ArenaRules.QueueModes){
                var choice=new CheckBox{Content=mode switch{"teams"=>"Teams","duel"=>"1v1","solo"=>"Solo","guild"=>"Guild",_=>"Practice"},
                    IsChecked=r.Allows(mode),Margin=new Thickness(3,4,8,4)};
                choice.Click+=(_,_)=>{
                    var enabled=ArenaRules.QueueModes.Where(m=>m==mode?choice.IsChecked==true:r.Allows(m)).ToArray();
                    if(enabled.Length==0){choice.IsChecked=true;status.Text="Keep at least one queue open.";return;}
                    r.Modes=enabled.Length==ArenaRules.QueueModes.Length?null:enabled;Changed();
                };
                modes.Children.Add(choice);
            }
            panel.Children.Add(modes);
            void Team(string label,string? value,string fallback,Action<string?> set){
                var box=new TextBox{Text=value??fallback,MaxLength=12};
                box.TextChanged+=(_,_)=>{
                    var v=box.Text.Trim();set(v==fallback||v==""?null:v);Changed(true);
                };
                panel.Children.Add(owner.Labeled(label,box));
            }
            Team("Team 1",r.Team1,"Frostfangs",v=>r.Team1=v);
            Team("Team 2",r.Team2,"Emberbells",v=>r.Team2=v);
            panel.Children.Add(owner.Hint("Place a six-tile scoreboard or individual two-tile signs. Add one spawn per team slot and 6–64 piles. Select a marker to move or remove it."));
            var buttons=new WrapPanel();
            foreach(var (role,name) in DungeonFiles.ArenaProps.Prepend(new("board","Scoreboard")))
                buttons.Children.Add(owner.Button(name,()=>{
                    arenaRole=role;
                    Mode(Tool.ArenaProp);
                    status.Text="Place "+name+" on a clear floor tile. Choose Select to stop.";
                }));
            panel.Children.Add(buttons);
            panel.Children.Add(owner.Hint("The outer row is a closed boundary. IN and OUT are for local playtest. Choose Assign to queues to connect this map to an NPC service."));
            foreach(var prop in typeof(ArenaRules).GetProperties().Where(p=>p.CanWrite&&p.PropertyType==typeof(int))){
                var label=prop.Name switch{
                    "Seconds"=>"Round (s)", "Speed"=>"Throw (tiles/s)", "RunSpeed"=>"Run (tiles/s)", "Range"=>"Range (tiles)", "Capacity"=>"Snowballs carried", "TeamSize"=>"Players per team (2–5)",
                    "RebuildSeconds"=>"Rebuild (s)", "Completion"=>"Tokens per round", "Win"=>"Win bonus", "First"=>"Daily bonus",
                    _=>System.Text.RegularExpressions.Regex.Replace(prop.Name,"([a-z])([A-Z])","$1 $2").Replace(" Ms"," (ms)")};
                panel.Children.Add(owner.Field(label,prop.Name));
            }
            return panel;
        }
        private void PlaceArenaProp(DungeonDefinition dungeon,DungeonCell cell)
        {
            var sheet=artLibrary.Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64).Asset;
            string[] roles=arenaRole=="board"?["blue","clock","red"]:[arenaRole];
            var markers=roles.Select((role,i)=>DungeonFiles.MatchProp(role,new(cell.X+i*2,cell.Y),sheet.Id)).ToArray();
            if(markers.Any(obj=>!obj.CanPlaceAt(dungeon,obj.Cell)||obj.Footprint(obj.Cell).Any(c=>
                c.X<=0||c.X>=dungeon.Width-1||c.Y<=0||c.Y>=dungeon.Height-1||dungeon.Objects.Any(o=>o.Covers(o.Cell,c))))){
                status.Text="Choose clear interior floor tiles for the full marker.";return;
            }
            if(markers.Any(o=>o.AssetId!=null))RememberArtwork(sheet);
            dungeon.Objects.AddRange(markers);
            Changed();
            RenderInspector();
        }
    }
}

internal static partial class DungeonFiles
{
    internal static readonly Dictionary<string,string> ArenaProps=new(){
        ["blue"]="Team 1 board",["clock"]="Timer",["red"]="Team 2 board",
        ["blueName"]="Team 1 name",["blueScore"]="Team 1 score",["redName"]="Team 2 name",["redScore"]="Team 2 score",
        ["spawnA"]="Team 1 spawn",["spawnB"]="Team 2 spawn",["pile"]="Snowball pile",["wall"]="Gift barricade"
    };

    internal static DungeonObject MatchProp(string role,DungeonCell cell,string atlas)
    {
        bool board=role is not ("spawnA" or "spawnB" or "pile" or "wall");
        return new DungeonObject {
            Kind=DungeonObjectKind.Prop,Id=Guid.NewGuid().ToString("N"),Name=ArenaProps[role],Cell=cell,ArenaRole=role,
            BlocksMovement=board||role=="wall",AssetId=board||role=="wall"?atlas:null,
            SpriteIndex=board?103:175,SpriteTiles=board?[new(new(0,0),103),new(new(1,0),105)]:null
        };
    }

    internal static ArenaRules CompileArena(DungeonDefinition map,DungeonProject project)
    {
        if(map.Arena==null||map.Width is <12 or >64||map.Height is <12 or >64||map.MetersPerTile<=0)
            throw new InvalidDataException("Use 12–64 tiles per side and a positive tile size.");
        if(map.Zone!=null||map.ProjectSite!=null||map.Encounters.Count>0||map.Rules.Count>0||map.Objects.Any(o=>o.Kind!=DungeonObjectKind.Prop||o.Interactable||o.InteractionVisual!=null||o.Scale!=1))
            throw new InvalidDataException("Arena maps support terrain, regular props at 1× and match props. Remove adventure routes, interactions and encounters.");
        var used=UsedArt(map).ToHashSet();
        var assets=project.Assets.Where(a=>used.Contains(a.Id)).ToArray();
        int Count(string? id)=>assets.FirstOrDefault(a=>a.Id==id)?.Count??0;
        if(assets.Length!=used.Count||map.Tiles.Any(t=>!map.Contains(t.Cell)||t.Index<0||t.Index>=Count(t.AssetId)||t.Animation?.IsValid(Count(t.AssetId))==false)
            ||map.Objects.Any(o=>o.ArenaRole is not ("spawnA" or "spawnB" or "pile") &&
                (o.SpriteIndex<0||o.SpriteIndex>=Count(o.AssetId)||o.Animation?.IsValid(Count(o.AssetId))==false||
                o.SpriteTiles?.Any(p=>p.Index<0||p.Index>=Count(o.AssetId)||p.Animation?.IsValid(Count(o.AssetId))==false)==true)))
            throw new InvalidDataException("Every visible tile and prop needs valid artwork.");
        bool Has(string role)=>map.Objects.Any(o=>o.ArenaRole==role);
        if(!Has("clock"))throw new InvalidDataException("Place a timer in the arena.");
        foreach(var role in new[]{"blue","red"})
            if(!Has(role)&&!(Has(role+"Name")&&Has(role+"Score")))
                throw new InvalidDataException("Place a "+ArenaProps[role]+" or both its name and score.");
        int w=map.Width,h=map.Height;
        var cells=Enumerable.Range(0,w*h).Select(i=>i%w==0||i%w==w-1||i/w==0||i/w==h-1||!map.IsWalkable(new(i%w,i/w))?'#':'.').ToArray();
        var occupied=new HashSet<DungeonCell>();
        foreach(var o in map.Objects){
            if(!o.CanPlaceAt(map,o.Cell)||o.ArenaRole!=null&&!ArenaProps.ContainsKey(o.ArenaRole))
                throw new InvalidDataException("Check the placement of "+o.Name+" at "+o.Cell);
            if(o.ArenaRole!=null && (o.BlocksMovement!=(o.ArenaRole is not ("spawnA" or "spawnB" or "pile"))||o.VerticalOffsetTiles!=0))
                throw new InvalidDataException("Restore default collision and offset on "+o.Name);
            foreach(var c in o.Footprint(o.Cell)){
                if(!occupied.Add(c))throw new InvalidDataException("Overlapping props at "+c);
                int i=c.Y*w+c.X;
                if(o.ArenaRole!=null&&cells[i]=='#')throw new InvalidDataException("Move "+o.Name+" inside the boundary.");
                cells[i]=o.ArenaRole switch{"spawnA"=>'A',"spawnB"=>'B',"wall"=>'W',"pile"=>'o',_=>o.BlocksMovement?'#':cells[i]};
            }
        }
        if(map.Entrance is not {} start || map.Exit is not {} end || !map.IsWalkable(start) || !map.IsWalkable(end))
            throw new InvalidDataException("Place a walkable playtest entrance and exit.");
        var dungeon=new {map.Id,map.Name,map.Width,map.Height,map.MetersPerTile,map.Entrance,map.Exit,map.Tiles,
            objects=map.Objects.Where(o=>o.ArenaRole is not ("spawnA" or "spawnB" or "pile"))};
        using var bytes=new MemoryStream();
        using(var gzip=new GZipStream(bytes,CompressionLevel.SmallestSize,true))
            JsonSerializer.Serialize(gzip,new {dungeon,assets},JsonSerializerOptions.Web);
        var rules=map.Arena with {MapId=map.Id,Title=map.Name,Layout=Convert.ToBase64String(bytes.ToArray()),
            Extended=assets.Length!=1||assets[0].Name!="Frostlight@64x64"||Has("blueName")||Has("redName")||Has("blueScore")||Has("redScore"),
            Rows=Enumerable.Range(0,h).Select(i=>new string(cells,i*w,w)).ToArray()};
        rules.Validate();
        return rules;
    }

    internal static DungeonDefinition Snowgrounds(DungeonProject project,DungeonArtLibrary library,DungeonImages images,string id)
    {
        var sheet=library.Sheets.Single(s=>s.Pack=="Frostlight" && s.Width==64);
        if(images.Tile(sheet.Asset,0)==null)throw new InvalidDataException("Load the Frostlight 64 px sheet in Tiles first.");
        var families=library.Families(sheet.Asset);
        var sets=families.Select(f=>TerrainBrush.Create(sheet.Asset,f)).OfType<TerrainBrush>().ToArray();
        var map=new DungeonDefinition{Id=id,Name="Frostlight Snowgrounds",Width=32,Height=24,
            Arena=new(){Rows=[]},Entrance=new(2,11),Exit=new(29,11),TargetMinutes=3,MinimumRecommendedLevel=1,MaximumRecommendedLevel=50};
        static IEnumerable<DungeonCell> Box(int x,int y,int w,int h)=>TerrainBrush.Cells(new(new(x,y),new(x+w-1,y+h-1)));
        void Fill(string name,IEnumerable<DungeonCell> cells){
            var brush=sets.Single(s=>s.Family.Name==name);
            var stroke=new TerrainStroke(map,brush,images,sets,1,brush.Fills,32,false,743);
            stroke.Add(cells);stroke.Commit(project);
        }
        Fill("Powder snow",Box(0,0,32,24));
        Fill("Hearthstone path",Box(2,5,28,2).Concat(Box(2,17,28,2)).Concat(Box(2,6,2,12)).Concat(Box(28,6,2,12))
            .Concat(Box(9,5,2,14)).Concat(Box(21,5,2,14)).Concat(Box(9,11,14,2)));
        Fill("Frozen pond",Box(12,9,8,7).Where(c=>Math.Abs(c.X-15.5)+Math.Abs(c.Y-12)<5));
        foreach(var tile in map.Tiles)tile.CollisionOverride=false;
        void Place(string name,int x,int y,bool solid=true){
            var family=families.Single(f=>f.Name==name&&f.Placeable);
            var pieces=family.Pattern!.SelectMany((row,j)=>row.Select((frame,i)=>new DungeonSpriteTile(new(i,j),frame))).Where(t=>t.Index>=0).ToArray();
            map.Objects.Add(new(){Id=Guid.NewGuid().ToString("N"),Name=name,Cell=new(x,y),Kind=DungeonObjectKind.Prop,
                AssetId=sheet.Asset.Id,SpriteIndex=pieces[0].Index,SpriteTiles=pieces.Length>1?pieces:null,BlocksMovement=solid});
        }
        void Match(string role,int x,int y)=>map.Objects.Add(MatchProp(role,new(x,y),sheet.Asset.Id));
        void Boards(int x,int y){Match("blue",x,y);Match("clock",x+2,y);Match("red",x+4,y);}
        Boards(13,1);Boards(4,11);Boards(22,11);Boards(13,21);
        Place("Frostlight fir",14,3);Place("Bellrunner sleigh",15,18);
        foreach(bool mirror in new[]{false,true}){
            int X(int x,int width=1)=>mirror?32-x-width:x;
            foreach(int y in new[]{3,7,12,16,20})Match(mirror?"spawnB":"spawnA",X(2),y);
            foreach(var (x,y) in new[]{(3,4),(3,9),(3,14),(3,19),(8,3),(8,8),(8,14),(8,20),(12,7),(12,16),(14,12)})
                Match("pile",X(x),y);
            foreach(var (x,y) in new[]{(5,5),(6,5),(6,6),(5,17),(6,17),(6,16),(10,9),(11,9),(10,14),(11,14),(13,10),(13,14),(13,18)})
                Match("wall",X(x),y);
            foreach(int y in new[]{0,20})Place("Blue spruce",X(5,3),y);
            foreach(int y in new[]{0,8,15,21})Place("Crooked pine",X(0,2),y);
            Place("Winter oak",X(9,3),0);Place("Little spruce",X(9,2),20);
            Place("Snowman",X(5,2),8);Place("Snowy boulder",X(5,2),13);
            Place("Crystal outcrop",X(11,2),4);Place("Little spruce",X(10,2),16);
            foreach(int y in new[]{0,20})Place("Ribbon lamp",X(12),y);
            foreach(int y in new[]{4,12,18})Place("Ribbon lamp",X(0),y);
            foreach(int y in new[]{0,23})foreach(int x in new[]{2,3,4,8,13,14,15})Place(x%2==0?"Holly":"Winterberry",X(x),y);
            foreach(int y in new[]{3,6,7,11,14,20})Place("Holly",X(0),y);
        }
        return map;
    }
}
