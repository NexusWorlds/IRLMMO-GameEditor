using System.Text.Json;
using static IRLMMO.Api.Endpoints.TestDungeonLayout;
namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonLayout
{
    public bool Explore {get;}
    public sealed record Room(string Name,Region Area,string Music="DUNGEON",bool NoFog=false);
    public sealed record Region(Cell Start,Cell End)
    {
        public bool Contains(Cell c)=>c.X>=Start.X&&c.Y>=Start.Y&&c.X<=End.X&&c.Y<=End.Y;
    }
    public sealed record Passage(string Landing="",bool ReturnTrip=false,bool Automatic=false,string Key="",string Quest="",
        string Switch="",string Encounter="",bool HideUntilReady=false,int DiscoverTiles=0,int CloseSeconds=0,string Style="Custom",string Sound="OPEN",int Facing=-1,int RespawnSeconds=0,string? ToMap=null);
    public static bool Dynamic(int kind,bool configured)=>kind is 3 or 4 or 6 or 7 or 8 or 9 or 10 or 11 || kind==5&&configured;
    public static readonly Cell[] Cross=[new(0,0),new(0,-1),new(1,0),new(0,1),new(-1,0)];
    public readonly Dictionary<string,Placement> Markers=[];
    public readonly Dictionary<string,Placement> Reverse=[];
    internal int Facing(Placement o){
        if(o.Kind!=4||o.Passage?.Style=="Trapdoor")return 0;
        if(o.Passage is {Facing:>=0 and <=3} p)return p.Facing;
        bool Wall(int x,int y)=>Floors.GetValueOrDefault(new Cell(o.Cell.X+x,o.Cell.Y+y))?.ContainsKey(1)==true;
        return (Wall(0,1)||Wall(0,-1))&&!Wall(1,0)&&!Wall(-1,0)?1:0;
    }
    public Cell Spawn(int slot)=>new(Map.Entrance.X+Cross[slot].X,Map.Entrance.Y+Cross[slot].Y);
    internal Placement[] HarvestNodes { get; private set; } = [];
    private readonly Dictionary<Cell,List<string>> sightGates = [];
    internal bool WallAt(Cell cell) => Floors.TryGetValue(cell,out var layers) && layers.ContainsKey(1);
    internal bool GateAt(Cell cell) => sightGates.ContainsKey(cell);
    internal bool BlocksSight(Cell cell, IReadOnlySet<string> open)
    {
        if (!Floors.TryGetValue(cell,out var layers) || !layers.ContainsKey(0) ||
            layers.GetValueOrDefault(1)?.Blocks == true) return true;
        if (sightGates.TryGetValue(cell,out var gates))
            foreach (var id in gates) if (!open.Contains(id)) return true;
        return false;
    }
    private void ValidateExploration()
    {
        if(Map.Width is <1 or >1024||Map.Height is <1 or >1024||Map.FogRadius is <0 or >24||
           Map.MetersPerTile is <=0.6 or >100||Map.Objects.Select(o=>o.Id).Distinct().Count()!=Map.Objects.Length)
            throw new InvalidDataException("Invalid exploration geometry or placement IDs.");
        foreach (var room in Map.Rooms ?? [])
            if (room.NoFog && (room.Area is not {} zone || zone.Start.X < 0 || zone.Start.Y < 0 ||
                zone.End.X >= Map.Width || zone.End.Y >= Map.Height || !zone.Contains(zone.Start)))
                throw new InvalidDataException("Invalid fog-free room bounds.");
        HarvestNodes=Map.Objects.Where(o=>o.Kind==10).ToArray();
        var open=Map.Objects.Where(o=>o.StartsOpen).Select(o=>o.Id).ToHashSet();
        foreach(var o in Map.Objects)
        {
            if (o.Kind == 4) foreach (var tile in o.Footprint())
            {
                if (!sightGates.TryGetValue(tile,out var gates)) sightGates[tile]=gates=[];
                gates.Add(o.Id);
            }
            if(Dynamic(o.Kind,o.Passage!=null||o.InteractionVisual.ValueKind==JsonValueKind.Object))Markers.Add(o.Id,o);
            if(o.Kind is 6 or 7 or 8 && (o.Cell==Map.Exit||!CanWalk(o.Cell,open)||Map.Objects.Any(x=>x!=o&&x.Covers(o.Cell)&&(x.BlocksMovement||x.Kind is 7 or 8))))
                throw new InvalidDataException("Unsafe marker "+o.Name);
            if(o.Kind==7)
            {
                var p=o.Passage??throw new InvalidDataException("Missing portal settings.");
                if(p.ToMap!=null)
                {
                    if(p.ToMap==Map.Id || string.IsNullOrWhiteSpace(p.ToMap) || string.IsNullOrWhiteSpace(p.Landing) ||
                       p.ReturnTrip || p.Automatic || !o.Interactable)
                        throw new InvalidDataException("Invalid linked destination "+o.Name);
                }
                else if(!Map.Objects.Any(x=>x.Id==p.Landing&&x.Kind==8)||p.ReturnTrip&&!Reverse.TryAdd(p.Landing,o))
                    throw new InvalidDataException("Invalid or ambiguous landing "+o.Name);
            }
            if(o.Passage is {} path && (path.RespawnSeconds is <0 or >86400 || path.RespawnSeconds!=0&&o.Kind!=11 || path.DiscoverTiles is <0 or >12 || path.CloseSeconds is <0 or >3600 ||
                !string.IsNullOrEmpty(path.Switch)&&!Map.Objects.Any(x=>x.Id==path.Switch&&x.Kind==3&&x!=o) ||
                !string.IsNullOrEmpty(path.Encounter)&&!Map.Objects.Any(x=>x.EncounterId==path.Encounter&&x.Kind==0)))
                throw new InvalidDataException("Invalid passage condition "+o.Name);
        }
        if(!Map.ExplorationEnabled)return;
        for(int i=0;i<5;i++){
            var cell=Spawn(i);
            if(!CanWalk(cell,open)||cell==Map.Exit||Map.Objects.Any(o=>o.Covers(cell)&&(o.BlocksMovement||o.Kind==7||
                Map.Rules.Any(r=>r.Trigger==5&&r.SourceId==o.Id)) || o.IsHostileEnemy&&WithinReach(cell,o,o.AggroMeters,open)))
                throw new InvalidDataException("Unsafe entrance formation at "+cell);
        }
    }
}

internal sealed partial class TestDungeonRun
{
    private long tick;
    private IEnumerable<TestDungeonRun> party=[];
    internal HashSet<string> Keys=[], Quests=[];
    internal int Warp {get;private set;}
    private bool Won(string id)=>!layout.Map.Objects.Any(o=>o.EncounterId==id&&o.Kind==0&&!Defeated.Contains(o.Id));
    private bool Ready(Placement o)=>o.Passage is not {} p||
        ((string.IsNullOrEmpty(p.Key)||Keys.Contains(p.Key)) &&
         (string.IsNullOrEmpty(p.Quest)||Quests.Contains(p.Quest)||p.Quest==layout.Quest.Id&&QuestTurnedIn) &&
         (string.IsNullOrEmpty(p.Switch)||progress.Activated.Contains(p.Switch)) &&
         (string.IsNullOrEmpty(p.Encounter)||Won(p.Encounter)));
    internal bool Formation(int slot,IEnumerable<TestDungeonRun> others)
    {
        if(slot is <0 or >=5)return false;
        var cell=layout.Spawn(slot);
        double x=layout.CenterX(cell),y=layout.CenterY(cell);
        if(!CanOccupy(x,y)||others.Any(r=>Math.Pow(r.XCm-x,2)+Math.Pow(r.YCm-y,2)<3600)||
           layout.Map.Objects.Any(o=>o.IsHostileEnemy&&!EnemyGone(o.Id)&&layout.WithinReach(cell,o,o.AggroMeters,Open)))return false;
        XCm=x;YCm=y;return true;
    }
    private static int Distance(Cell a,Cell b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
    private Cell? sightFrom;
    private long sightRevision = -1;
    private bool Opaque(Cell c) => layout.BlocksSight(c,Open);
    private bool Remember(Cell target)
    {
        if (!progress.Seen.TryGetValue(target.Y,out var row)) progress.Seen[target.Y]=row=[];
        if (!row.Add(target.X)) return false;
        progress.CachedSpans=null;
        DungeonSight.WallArt(target,layout.WallAt(target) || layout.GateAt(target),layout.WallAt,c=>{
                if(!progress.WallArt.TryGetValue(c.Y,out var art))progress.WallArt[c.Y]=art=[];
                if(art.Add(c.X))progress.WallSpans=null;
            });
        return true;
    }
    private void Reveal()
    {
        var cell=Position;
        int r=layout.Map.FogRadius;
        if (r>0 && (sightFrom!=cell || sightRevision!=progress.GateRevision))
        {
            bool expanded=false;
            var bounds=layout.Map.Rooms?.Where(room=>room.Area.Contains(cell))
                .OrderBy(room=>(room.Area.End.X-room.Area.Start.X+1)*(room.Area.End.Y-room.Area.Start.Y+1))
                .FirstOrDefault()?.Area;
            DungeonSight.Circle(cell,r,layout.Map.Width,layout.Map.Height,Opaque,
                c=>bounds?.Contains(c)??true,c=>layout.GateAt(c) && !Opaque(c),c=>expanded|=Remember(c));
            if (expanded) {
                if (!progress.Sight.TryGetValue(cell.Y,out var origins)) progress.Sight[cell.Y]=origins=[];
                if (origins.Add(cell.X)) progress.SightSpans=null;
            }
            if (layout.Map.Rooms is {} rooms) foreach (var room in rooms) {
                var area=room.Area;
                if (!room.NoFog || !area.Contains(cell)) continue;
                if (sightRevision==progress.GateRevision && sightFrom is {} last &&
                    area.Contains(last) && Distance(last,cell)==1 && !Opaque(last)) continue;
                progress.ClearRooms.Add(area);
                DungeonSight.Room(cell,area.Start,area.End,Opaque,c=>Remember(c));
            }
            sightFrom=cell;
            sightRevision=progress.GateRevision;
        }
        foreach(var o in layout.Markers.Values)
            if(o.Passage is {DiscoverTiles:>0} p && Distance(cell,o.Cell)<=p.DiscoverTiles &&
               (r==0 || DungeonSight.Clear(cell,o.Cell,Opaque)) && (!p.HideUntilReady||Ready(o)))
                progress.Secrets.Add(o.Id);
    }
    private bool Visible(Placement o)=>Included(o)&&
        (!layout.Reverse.TryGetValue(o.Id,out var source)||source.Passage is not {} route||
            ((route.DiscoverTiles==0||progress.Secrets.Contains(source.Id))&&(!route.HideUntilReady||Ready(source)))) &&
        (layout.Map.FogRadius==0||progress.Seen.GetValueOrDefault(o.Cell.Y)?.Contains(o.Cell.X)==true)
        && (o.Passage is not {} p || (p.DiscoverTiles==0||progress.Secrets.Contains(o.Id))&&(!p.HideUntilReady||Ready(o)));
    // Match NPCs, objects and resource nodes in tile units. Automatic triggers continue to require entry.
    internal bool InInteractionRange(Placement o) => CanReach(o, layout.Map.MetersPerTile * 2);
    private bool Travel(Placement o)
    {
        var source=o.Kind==7?o:layout.Reverse.GetValueOrDefault(o.Id);
        if(source?.Passage is not {} p||!Ready(source)||!Visible(o)||p.DiscoverTiles>0&&!progress.Secrets.Contains(source.Id))return false;
        if(p.ToMap!=null)return false;
        var cell=o==source?layout.Markers[p.Landing].Cell:source.Cell;
        double x=layout.CenterX(cell),y=layout.CenterY(cell);
        if(!CanOccupy(x,y))return false;
        XCm=x;YCm=y;Warp++;movementBudgetMs=0;Reveal();return true;
    }
    private static int Number(Placement o,string key,int fallback=0)=>o.InteractionVisual.ValueKind==JsonValueKind.Object&&
        o.InteractionVisual.TryGetProperty(key,out var field)&&field.TryGetInt32(out int n)?n:fallback;
    private bool Desired(Placement o)=>progress.Doors.TryGetValue(o.Id,out var motion)?motion.Open:Open.Contains(o.Id);
    private bool Occupied(Placement o)=>party.Append(this).Any(r=>!r.Completed&&o.Footprint().Any(c=>
        Math.Abs(r.XCm-layout.CenterX(c))<layout.Map.MetersPerTile*50+30 &&
        Math.Abs(r.YCm-layout.CenterY(c))<layout.Map.MetersPerTile*50+30));
    private void Change(Placement o,bool open)
    {
        if(!layout.Markers.ContainsKey(o.Id)||!open&&o.BlocksMovement&&Occupied(o))return;
        var duration=Number(o,"transition")==0?0:Math.Clamp(Number(o,"durationMilliseconds"),0,10000);
        var from=progress.Doors.TryGetValue(o.Id,out var motion)?motion.Amount(tick):Open.Contains(o.Id)?1d:0d;
        var delay=o.Passage?.CloseSeconds??0;
        progress.Doors[o.Id]=new(open,tick,duration,from,open&&delay>0?tick+duration+delay*1000L:0);
        
        Collision(o);
    }
    private void Collision(Placement o)
    {
        var motion=progress.Doors[o.Id];
        var clears=o.Kind==4||!o.BlocksMovement||o.InteractionVisual.ValueKind==JsonValueKind.Object&&
            o.InteractionVisual.TryGetProperty("openClearsCollision",out var flag)&&flag.ValueKind==JsonValueKind.True;
        bool passable=clears&&motion.Open&&motion.Amount(tick)*100>=Number(o,"passableAtPercent",100);
        bool changed=passable ? Open.Add(o.Id) : Open.Remove(o.Id);
        if (changed && o.Kind==4 && layout.Map.FogRadius>0) {
            progress.GateRevision++;
            if (passable) {
                Reveal();
                foreach (var member in party)
                    if (member!=this && member.progress==progress && !member.Completed) member.Reveal();
            }
        }
    }
    internal void UpdateExploration(DateTimeOffset now,IEnumerable<TestDungeonRun> players)
    {
        if(!layout.Explore)return;
        tick=now.ToUnixTimeMilliseconds();party=players;
        foreach(var o in layout.Markers.Values)
        {
            if(!progress.Doors.TryGetValue(o.Id,out var motion)){
                if(o.StartsOpen&&o.Passage?.CloseSeconds>0)Change(o,true);
                continue;
            }
            if(motion.CloseAt>0&&tick>=motion.CloseAt&&!Occupied(o))Change(o,false);
            else Collision(o);
        }
        Reveal();
    }
    private bool Usable(Placement o)=>InInteractionRange(o)&&Visible(o)&&(o.Kind switch{
        9 or 10 or 11=>Available(o),7=>o.Passage?.Automatic!=true,8=>layout.Reverse.ContainsKey(o.Id),3=>true,4=>o.Interactable&&(!layout.Map.Rules.Any(r=>r.TargetId==o.Id)||layout.Map.Rules.Any(r=>r.Trigger==0&&r.SourceId==o.Id)),5=>o.Interactable,_=>false});
    internal bool Use(string? id)
    {
        if(!layout.Explore||Completed||CombatEncounterId!=null||id==null||!layout.Markers.TryGetValue(id,out var o)||o.Kind>=9||!Usable(o)||!Ready(o))return false;
        if(o.Kind is 7 or 8)return Travel(o);
        progress.Activated.Add(o.Id);
        if(o.Kind==3)Record(o.Id);
        if(!layout.Map.Rules.Any(r=>r.Trigger==0&&r.SourceId==id&&(r.TargetId==id||o.Kind==4)))
            Change(o,o.Kind==3||!Desired(o));
        ApplyRules(0,o.Id);
        return true;
    }
    internal bool Recall()
    {
        if(progress.Checkpoint is not {} cell||CombatEncounterId!=null||Completed)return false;
        var x=layout.CenterX(cell);var y=layout.CenterY(cell);
        if(!CanOccupy(x,y)||layout.Map.Objects.Any(o=>o.IsHostileEnemy&&!EnemyGone(o.Id)&&layout.WithinReach(cell,o,o.AggroMeters,Open)))return false;
        XCm=x;YCm=y;Warp++;movementBudgetMs=0;Reveal();return true;
    }
    internal string[] PublicOpen()=>Open.Where(id=>!layout.Markers.TryGetValue(id,out var o)||Visible(o)).ToArray();
    private static object? Art(Placement o)
    {
        if(o.InteractionVisual.ValueKind!=JsonValueKind.Object)return null;
        return o.InteractionVisual.EnumerateObject().Where(p=>p.Name is "transition" or "hideWhenOpen" or "openAssetId" or "openSpriteIndex" or "frames" or "frameAssetId")
            .ToDictionary(p=>p.Name,p=>p.Value);
    }
    private static IEnumerable<int[]> Spans(Dictionary<int,SortedSet<int>> cells)
    {
        foreach(var (y,row) in cells){
            int first=-1,last=-2;
            foreach(var x in row){
                if(x!=last+1){if(first>=0)yield return [y,first,last];first=x;}
                last=x;
            }
            if(first>=0)yield return [y,first,last];
        }
    }
    internal object? ExplorationState()
    {
        if(!layout.Explore)return null;
        var radar=HarvestContacts();
        var area=layout.Map.Rooms?.Where(r=>r.Area.Contains(Position)).OrderBy(r=>(r.Area.End.X-r.Area.Start.X+1)*(r.Area.End.Y-r.Area.Start.Y+1)).FirstOrDefault();
        return new {
            reward=RewardView(),area=area?.Name??layout.Map.Name,music=area?.Music??"DUNGEON",warp=Warp,checkpoint=progress.Checkpoint!=null,
            fog=layout.Map.FogRadius>0,seen=(progress.CachedSpans??=Spans(progress.Seen).ToArray()),here=Position,
            wallArt=(progress.WallSpans??=Spans(progress.WallArt).ToArray()),
            fogRadius=layout.Map.FogRadius, sight=(progress.SightSpans??=Spans(progress.Sight).ToArray()),
            clearRooms=progress.ClearRooms.Select(a=>new[]{a.Start.X,a.Start.Y,a.End.X,a.End.Y}).ToArray(),
            markers=layout.Markers.Values.Where(o=>Visible(o) && (o.Kind!=10 || Available(o))).Select(o=>{
                var m=o.Kind>=9?ClaimMotion(o):progress.Doors.GetValueOrDefault(o.Id);
                return new {o.Id,o.Cell,o.Kind,o.Name,o.AssetId,o.SpriteIndex,o.SpriteTiles,o.Scale,o.VerticalOffsetTiles,
                    visual=Art(o),radar=radar?.GetValueOrDefault(o.Id),
                    route=o.Kind==7 && o.Passage is { ToMap: not null, Automatic: false },
                    animation=o.Animation.ValueKind==JsonValueKind.Object?(JsonElement?)o.Animation:null,
                    objective=o.Objective&&!progress.Claims.Done.Contains(o.Id),facing=layout.Facing(o),style=o.Passage?.Style,sound=o.Passage?.Sound??"OPEN",use=Usable(o),locked=!Ready(layout.Reverse.GetValueOrDefault(o.Id)??o),
                    blocked=o.BlocksMovement&&!Open.Contains(o.Id),opening=m?.Open??Desired(o),revision=m?.At??0,
                    amount=m?.Amount(tick)??(o.StartsOpen?1d:0d),remaining=m==null?0:Math.Max(0,m.At+m.Duration-tick)};
            }).ToArray()
        };
    }
}
