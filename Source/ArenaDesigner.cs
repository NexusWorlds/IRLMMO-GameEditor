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
                    doc.Arena=DungeonFiles.CompileArena(map,project);
                    dirty=true;
                    Status.Text=map.Name+" attached. Save the season. After editing the map, attach it again before publishing.";
                }catch(Exception ex){Status.Text=ex.Message;}
            };
            menu.Items.Add(item);
        }
        if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header="Create a map with Dungeon Editor → + Snowgrounds",IsEnabled=false});
        if(doc.Arena!=null){
            var remove=new MenuItem{Header="Detach "+doc.Arena.Title};
            remove.Click+=(_,_)=>{doc.Arena=null;dirty=true;Status.Text="Arena removed from this draft.";};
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
        private void NewArena()
        {
            try{
                StopPreview();
                var next=DungeonFiles.Snowgrounds(Project,artLibrary,images,Id());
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
            panel.Children.Add(owner.Hint("Use Tiles and Props to build the arena. Choose a match prop below, then click a free floor tile. Select it to move or delete it. You can repeat scoreboards and clocks."));
            var buttons=new WrapPanel();
            foreach(var (role,name) in DungeonFiles.ArenaProps)
                buttons.Children.Add(owner.Button(name,()=>{
                    arenaRole=role;
                    Mode(Tool.ArenaProp);
                    status.Text="Place "+name+" on a clear floor tile. Choose Select to stop.";
                }));
            panel.Children.Add(buttons);
            panel.Children.Add(owner.Hint("Use the village Frostlight 64 px sheet. The outer row is a closed boundary. IN and OUT are for local playtest. Save this draft and use Attach arena map in Seasonal Events."));
            foreach(var prop in typeof(ArenaRules).GetProperties().Where(p=>p.PropertyType==typeof(int))){
                var label=prop.Name switch{
                    "Seconds"=>"Round (s)", "Speed"=>"Throw (tiles/s)", "RunSpeed"=>"Run (tiles/s)", "Range"=>"Range (tiles)",
                    "RebuildSeconds"=>"Rebuild (s)", "Completion"=>"Tokens per round", "Win"=>"Win bonus", "First"=>"Daily bonus",
                    _=>System.Text.RegularExpressions.Regex.Replace(prop.Name,"([a-z])([A-Z])","$1 $2").Replace(" Ms"," (ms)")};
                panel.Children.Add(owner.Field(label,prop.Name));
            }
            return panel;
        }
        private void PlaceArenaProp(DungeonDefinition dungeon,DungeonCell cell)
        {
            var obj=DungeonFiles.MatchProp(arenaRole,cell,artLibrary.Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64).Asset.Id);
            if(!obj.CanPlaceAt(dungeon,cell)||obj.Footprint(cell).Any(c=>c.X is 0 or 31||c.Y is 0 or 23||dungeon.Objects.Any(o=>o.Covers(o.Cell,c)))){
                status.Text="Choose a clear interior tile. Each scoreboard needs two adjacent tiles.";
                return;
            }
            dungeon.Objects.Add(obj);
            Changed();
            RenderInspector();
        }
    }
}

internal static partial class DungeonFiles
{
    internal static readonly Dictionary<string,string> ArenaProps=new(){
        ["blue"]="Blue score",["clock"]="Round clock",["red"]="Red score",
        ["spawnA"]="Blue spawn",["spawnB"]="Red spawn",["pile"]="Snowballs",["wall"]="Gift barricade"
    };

    internal static DungeonObject MatchProp(string role,DungeonCell cell,string atlas)
    {
        bool board=role is "blue" or "red" or "clock";
        return new DungeonObject {
            Kind=DungeonObjectKind.Prop,Id=Guid.NewGuid().ToString("N"),Name=ArenaProps[role],Cell=cell,ArenaRole=role,
            BlocksMovement=board||role=="wall",AssetId=board||role=="wall"?atlas:null,
            SpriteIndex=board?103:175,SpriteTiles=board?[new(new(0,0),103),new(new(1,0),105)]:null
        };
    }

    internal static ArenaRules CompileArena(DungeonDefinition map,DungeonProject project)
    {
        if(map.Arena==null||map.Width!=32||map.Height!=24||map.MetersPerTile<=0)
            throw new InvalidDataException("Use a 32 × 24 arena and a positive tile size.");
        if(map.Zone!=null||map.Encounters.Count>0||map.Rules.Count>0||map.Objects.Any(o=>o.Kind!=DungeonObjectKind.Prop||o.Interactable||o.InteractionVisual!=null||o.Scale!=1))
            throw new InvalidDataException("Arena maps support terrain, regular props at 1× and match props. Remove adventure routes, interactions and encounters.");
        var assets=project.Assets.Where(a=>UsedArt(map).Contains(a.Id)).ToArray();
        if(assets.Length!=1||assets[0].Name!="Frostlight@64x64"||UsedArt(map).Any(id=>id!=assets[0].Id))
            throw new InvalidDataException("Use the Frostlight 64 px atlas already published with the village.");
        if(map.Tiles.Any(t=>!map.Contains(t.Cell)||t.AssetId==null||t.Index<0||t.Index>=assets[0].Count||t.Animation?.IsValid(assets[0].Count)==false)
            ||map.Objects.Any(o=>o.ArenaRole is not ("spawnA" or "spawnB" or "pile") &&
                (o.AssetId==null||o.SpriteIndex<0||o.SpriteIndex>=assets[0].Count||o.Animation?.IsValid(assets[0].Count)==false||
                o.SpriteTiles?.Any(p=>p.Index<0||p.Index>=assets[0].Count||p.Animation?.IsValid(assets[0].Count)==false)==true)))
            throw new InvalidDataException("Every visible tile and prop needs valid village artwork.");
        foreach(var role in new[]{"blue","red","clock"})
            if(!map.Objects.Any(o=>o.ArenaRole==role))throw new InvalidDataException("Place a "+ArenaProps[role]+" in the arena.");
        var cells=Enumerable.Range(0,768).Select(i=>i%32 is 0 or 31||i/32 is 0 or 23||!map.IsWalkable(new(i%32,i/32))?'#':'.').ToArray();
        var occupied=new HashSet<DungeonCell>();
        foreach(var o in map.Objects){
            if(!o.CanPlaceAt(map,o.Cell)||o.ArenaRole!=null&&!ArenaProps.ContainsKey(o.ArenaRole))
                throw new InvalidDataException("Check the placement of "+o.Name+" at "+o.Cell);
            if(o.ArenaRole!=null && (o.BlocksMovement!=(o.ArenaRole is "wall" or "blue" or "red" or "clock")||o.VerticalOffsetTiles!=0))
                throw new InvalidDataException("Restore default collision and offset on "+o.Name);
            foreach(var c in o.Footprint(o.Cell)){
                if(!occupied.Add(c))throw new InvalidDataException("Overlapping props at "+c);
                int i=c.Y*32+c.X;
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
            Rows=Enumerable.Range(0,24).Select(i=>new string(cells,i*32,32)).ToArray()};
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
