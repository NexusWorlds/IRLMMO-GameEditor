
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonLayout
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static TestDungeonLayout Instance { get; } = Load();

    private TestDungeonLayout(Package package, Dictionary<string, JsonElement> content, QuestDefinition quest, string sha256, Outside[] outside)
    {
        Map = package.Dungeon;
        foreach (var guide in Map.Objects)
            if (guide.FinderService is { } service && (Map.Zone == null || guide.Kind != 1 || !guide.Interactable ||
                string.IsNullOrWhiteSpace(guide.ContentId) || !service.Valid(Map.Id)))
                throw new InvalidDataException("Invalid Dungeon Finder service on "+guide.Id);
        IRLMMO.Authoring.MapStory.Validate(Map.Stories,Map.Width,Map.Height,Map.Zone!=null,
            key=>Map.Objects.FirstOrDefault(o=>o.Id==key)?.Kind);
        if (package.FormatVersion == 10 &&
            (Map.Width > 256 || Map.Height > 256 || Map.Tiles.Length > 24576 || Map.Objects.Length > 512))
            throw new InvalidDataException("Linked map exceeds the format 10 size limits.");
        if (Map.Zone != null || Map.Objects.Any(o => o.Passage?.ToMap != null))
        {
            if (package.FormatVersion != 10 || !Map.ExplorationEnabled ||
                Map.Zone is { } z && (z.HardCap is < 5 or > 50 || z.SoftCap < 1 || z.SoftCap > z.HardCap))
                throw new InvalidDataException("Invalid linked map version or population settings.");
        }
        if(Map.PartyPolicy?.Error() is {} problem) throw new InvalidDataException(problem);
        Content = content;
        ValidateWaves();
        Quest = quest;
        if (quest.Id.Length > 0 && (!content.TryGetValue(quest.OfferNpcId, out var npc) || quest.OfferNpcId != quest.TurnInNpcId ||
            !npc.GetProperty("quests").EnumerateArray().Any(row => row.GetProperty("targetId").GetString() == quest.Id) ||
            !Map.Objects.Any(obj => obj.Kind == 1 && obj.ContentId == quest.OfferNpcId)))
            throw new InvalidDataException("The authored dungeon quest has unresolved local references.");
        Sha256 = sha256;
        Floors = Map.Tiles.GroupBy(tile => tile.Cell).ToDictionary(group => group.Key,
            group => group.ToDictionary(tile => tile.Layer));
        if (Map.Zone != null && !Map.EventMap)
        {
            RespawnDelays = new(StringComparer.Ordinal);
            var timers = (Map.Encounters ?? []).ToDictionary(e => e.Id, e => e.RespawnSeconds ?? 300);
            foreach (var enemy in Map.Objects.Where(o => o.IsHostileEnemy))
            {
                int seconds = enemy.EncounterId is { Length: > 0 } key
                    ? timers.GetValueOrDefault(key, 300) : enemy.RespawnSeconds ?? 300;
                if (seconds is < 0 or > 86400)
                    throw new InvalidDataException("Enemy respawn delay must be between 0 and 86400 seconds.");
                RespawnDelays.Add(enemy.Id, seconds);
            }
        }
        if(Map.WorldEvents is {Length:>0} sites){
            if(Map.Zone==null||Map.EventMap||Map.Objects.Any(o=>o.Id.StartsWith("@event/",StringComparison.Ordinal)))
                throw new InvalidDataException("Invalid adventure zone event placement.");
            IRLMMO.Activities.ZoneEventSite.Validate(sites,Map.Width,Map.Height,Map.Zone.HardCap);
            var blocked=Map.Objects.SelectMany(o=>o.Footprint()).ToHashSet();
            var empty=new HashSet<string>();
            var catalogue=IRLMMO.Core.Gameplay.MinorWorldEventCatalog.All.Where(e=>e.NaturalSchedulingEnabled).ToArray();
            foreach(var s in sites){
                if(s.Contains(Map.Entrance.X,Map.Entrance.Y)||s.Contains(Map.Exit.X,Map.Exit.Y)||
                   Map.Objects.Any(o=>(o.Interactable||o.Kind!=5)&&o.Footprint().Any(c=>s.Contains(c.X,c.Y)))||
                   Map.ProjectSite is {} tree&&tree.X<s.X+s.Width&&tree.X+tree.Width>s.X&&tree.Y<s.Y+s.Height&&tree.Y+tree.Height>s.Y)
                    throw new InvalidDataException("Event site overlaps an entrance, exit or gameplay object.");
                var cells=s.Clearing(Map.Width,Map.Height,(x,y)=>!blocked.Contains(new(x,y))&&CanWalk(new(x,y),empty));
                if(s.Events?.Any(id=>!catalogue.Any(e=>e.EventDefinitionId==id&&e.MaximumRequiredCreatureCount<=cells.Length/4))==true)
                    throw new InvalidDataException("Missing or oversized world event.");
                Clearings.Add(s.Id,cells);
            }
        }
        Difficulty = (package.EnemyDifficultyProfiles ?? [new DifficultyProfile(0, 1, 1, 1, 1, 1)]).ToDictionary(row => row.Id);
        Explore = package.FormatVersion>=7;
        if(package.FormatVersion<8 && Map.Objects.Any(o=>o.Kind>=9||o.Objective||o.Prize!=null))throw new InvalidDataException("Rewards need format 8.");
        if(package.FormatVersion>=8 && Map.Objects.Any(o=>o.Kind>=9||o.Objective||o.Prize!=null)) ValidatePrizes();
        if(Map.ProjectSite is {} site&&(!site.Valid(Map.Width,Map.Height)||!Explore||
            site.Blocks(Map.Entrance.X,Map.Entrance.Y)||site.Blocks(Map.Exit.X,Map.Exit.Y)||
            Map.Objects.Any(o=>o.Footprint().Any(c=>site.Blocks(c.X,c.Y)))))
            throw new InvalidDataException("Invalid project marker or blocked entry.");
        foreach(var actor in Map.Objects)ValidateStops(actor);
        AmbientNpcs=Map.Objects.Where(o=>o.PatrolLeader!=null||o.WalkPath!=null||o.SayLines!=null||o.WalkTimes!=null||o.SayEvery!=null).ToArray();
        if(Map.Escort is {} escort){
            if(Map.Zone!=null||Map.EventMap||escort.Kind!=1||escort.WalkPath==null||escort.PatrolLeader!=null||
                escort.BlocksMovement||escort.Interactable||escort.FinderService!=null||escort.SayLines!=null||
                string.IsNullOrWhiteSpace(escort.Id)||escort.Id.Length>80||Map.Objects.Any(o=>o.Id==escort.Id)||
                Map.Stories?.Any(s=>s.Book==escort.Group)!=true)
                throw new InvalidDataException("Invalid story escort.");
            ValidateStops(escort);
            AmbientNpcs=[..AmbientNpcs,escort];
        }
        if(AmbientNpcs.Length>32)throw new InvalidDataException("At most 32 moving or speaking actors per map.");
        var closed=new HashSet<string>();
        foreach(var o in AmbientNpcs){
            if(o.Kind==0){
                if(!o.IsHostileEnemy||o.BlocksMovement||o.SayLines!=null||o.SayEvery!=null||
                   Map.Encounters?.Any(e=>e.Id==o.EncounterId&&e.Start!=0)==true)
                    throw new InvalidDataException("Invalid enemy patrol.");
                if(o.PatrolLeader!=null && (o.WalkPath!=null||string.IsNullOrEmpty(o.EncounterId)||
                   !AmbientNpcs.Any(m=>m.Id==o.PatrolLeader&&m.Kind==0&&m.WalkPath!=null&&m.EncounterId==o.EncounterId)))
                    throw new InvalidDataException("Missing patrol leader.");
                if(o.PatrolLeader==null && (o.WalkPath==null||o.EncounterId!=null&&Map.Objects.Any(m=>
                    m.Kind==0&&m.Id!=o.Id&&m.EncounterId==o.EncounterId&&m.PatrolLeader!=o.Id)))
                    throw new InvalidDataException("A combat group must have one patrol route.");
            }
            if(o.Kind is not (0 or 1)||o.Kind==1&&o.PatrolLeader!=null||o.SayLines is { } lines&&(lines.Length is <1 or >64||lines.Any(s=>string.IsNullOrWhiteSpace(s)||s.Length>160||s.Any(char.IsControl))))
                throw new InvalidDataException("Invalid NPC speech.");
            if(o.SayEvery is <5 or >600 || o.SayEvery!=null && o.SayLines==null)
                throw new InvalidDataException("Invalid NPC speech interval.");
            if(o.WalkTimes is {} times && (times.Length!=o.WalkPath?.Length || times.Any(ms=>ms is <500 or >4000)))
                throw new InvalidDataException("Invalid NPC walking speed.");
            if(o.WalkPath is not {} route)continue;
            if(o.BlocksMovement||route.Length is <2 or >512||route[0]!=o.Cell)
                throw new InvalidDataException("Invalid NPC route.");
            if(ReferenceEquals(o,Map.Escort)){
                var allowed=new HashSet<string>();
                for(int i=0;i<route.Length;i++){
                    var cell=route[i];
                    if(!CanWalk(cell,allowed)||Map.Objects.Any(g=>g.Kind==4&&g.Covers(cell)&&!allowed.Contains(g.Id))||
                        i>0&&Math.Abs((long)cell.X-route[i-1].X)+Math.Abs((long)cell.Y-route[i-1].Y)!=1)
                        throw new InvalidDataException("Escort needs an open path and a wait before each gate.");
                    if(o.WalkStops?.FirstOrDefault(stop=>stop.Index==i)?.Wait.Gate is {} gate)allowed.Add(gate);
                }
                continue;
            }
            for(int i=0;i<route.Length;i++){
                var a=route[i];var next=route[(i+1)%route.Length];
                if(!CanWalk(a,closed)||Math.Abs((long)a.X-next.X)+Math.Abs((long)a.Y-next.Y)!=1 ||
                    Map.Objects.Any(other=>other.Kind==4&&other.Covers(a)))
                    throw new InvalidDataException("Blocked or disconnected NPC route.");
            }
        }
        LoadGoals(outside);
        if(Explore)ValidateExploration();
        if (package.FormatVersion is < 2 or > 10 || Map.RewardGold != 0 || Map.RewardExperience != 0 ||
            Map.Rewards.Length != 0 || Map.Rules.Any(rule => rule.Trigger is not (0 or 1 or 2 or 3 or 5) || rule.Action is <0 or >2) ||
            (Map.Encounters?.Any(encounter => encounter.Start != 0) == true) ||
            !Explore && Map.Objects.Any(obj => obj.InteractionVisual.ValueKind != JsonValueKind.Undefined))
            throw new InvalidDataException("The staff test package uses unsupported content.");
    }

    internal readonly Dictionary<string,Encounter> WaveByEnemy=new(StringComparer.Ordinal);
    private void ValidateWaves(){
        var fights=Map.Encounters??[];
        bool enabled=fights.Any(f=>f.Victory!=null||f.Required||f.Pattern!=null||f.AfterEncounter!=null||f.AfterSwitch!=null);
        if(!enabled&&Map.CombatLevel==0&&Map.FrostlightTokens==0&&string.IsNullOrEmpty(Map.FirstClearItem))return;
        if(Map.Zone!=null||Map.EventMap||Map.FrostlightTokens<0||Map.CombatLevel is <0 or >50||
            !string.IsNullOrEmpty(Map.FirstClearItem)&&!Content.ContainsKey(Map.FirstClearItem))
            throw new InvalidDataException("Invalid dungeon sync or first-clear reward.");
        if(!enabled)return;
        if(fights.Any(f=>string.IsNullOrWhiteSpace(f.Id))||fights.Select(f=>f.Id).Distinct().Count()!=fights.Length)
            throw new InvalidDataException("Invalid encounter identity.");
        var index=fights.ToDictionary(f=>f.Id);
        foreach(var f in fights){
            if(f.Victory is {} prize&&(!prize.Valid()||prize.ItemId is {} item&&
               (item==Map.FirstClearItem||!Content.ContainsKey(item))))
                throw new InvalidDataException("Invalid personal victory reward.");
            var members=Map.Objects.Where(o=>o.EncounterId==f.Id&&o.Kind==0).ToArray();
            if(members.Length==0||members.Any(o=>!o.IsHostileEnemy)||
               (f.Pattern!=null&&(f.Pattern is not ("repair" or "winter" or "barrage")||members.Length!=1))||
               (f.AfterSwitch!=null&&!Map.Objects.Any(o=>o.Kind==3&&o.Id==f.AfterSwitch&&o.Interactable)))
                throw new InvalidDataException("Invalid wave, rotation or switch.");
            var seen=new HashSet<string>{f.Id};
            var key=f.AfterEncounter;
            while(key!=null){
                if(!seen.Add(key)||!index.TryGetValue(key,out var prior))
                    throw new InvalidDataException("Missing or circular wave.");
                key=prior.AfterEncounter;
            }
            foreach(var member in members)WaveByEnemy.Add(member.Id,f);
        }
    }
    internal readonly Dictionary<string,int>? RespawnDelays;
    internal readonly Dictionary<string,(int X,int Y)[]> Clearings=[];
    internal Placement[] AmbientNpcs {get;}
    public Layout Map { get; }
    public QuestDefinition Quest { get; }
    private double TileCm => Map.MetersPerTile * 100;
    public double CenterX(Cell cell) => (cell.X + 0.5) * TileCm;
    public double CenterY(Cell cell) => -(cell.Y + 0.5) * TileCm;
    public Cell CellAt(double x, double y) => new((int)Math.Floor(x / TileCm), (int)Math.Floor(-y / TileCm));

    public bool QualifiesForQuest(string placementId) => LocalSteps.Any(s=>s.Kind=="killEnemy"&&s.Matches.Contains(placementId));
    public Dictionary<string, JsonElement> Content { get; }
    public string Sha256 { get; }
    private Dictionary<Cell, Dictionary<int, Tile>> Floors { get; }
    public Dictionary<int, DifficultyProfile> Difficulty { get; }

    public bool CanWalk(Cell cell, IReadOnlySet<string> open)
    {
        if (cell.X < 0 || cell.X >= Map.Width || cell.Y < 0 || cell.Y >= Map.Height ||
            !Floors.TryGetValue(cell, out var layers) || !layers.TryGetValue(0, out var floor))
            return false;
        var overlay = layers.GetValueOrDefault(3);
        var walkable = !floor.Blocks || (floor.CollisionOverride != true && overlay?.WalkableSurface == true);
        return !(SeasonPublication.SolidTree(Map.Id) && Map.ProjectSite is {} projectSite && projectSite.Blocks(cell.X,cell.Y) && ProjectService.Active(projectSite,DateTimeOffset.UtcNow)) && walkable && overlay?.Blocks != true && layers.GetValueOrDefault(1)?.Blocks != true &&
            layers.GetValueOrDefault(2)?.Blocks != true &&
            !Map.Objects.Any(obj => obj.BlocksMovement && !open.Contains(obj.Id) && obj.Covers(cell));
    }

    public bool WithinReach(Cell from, Placement placement, double metres, IReadOnlySet<string> open) =>
        WithinReach(CenterX(from), CenterY(from), placement, metres, open);

    public bool WithinReach(double x, double y, Placement placement, double metres, IReadOnlySet<string> open) =>
        placement.Footprint().Any(to =>
            Math.Sqrt(Math.Pow(CenterX(to) - x, 2) + Math.Pow(CenterY(to) - y, 2)) <= metres * 100 &&
            (!placement.RequiresLineOfSight || HasLineOfSight(CellAt(x, y), to, open)));

    internal bool HasLineOfSight(Cell from, Cell to, IReadOnlySet<string> open)
    {
        // Sample every crossed grid boundary. A ray through a corner needs both side cells clear.
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var steps = Math.Max(Math.Abs(dx), Math.Abs(dy)) * 4;
        var previous = from;
        for (var i = 1; i <= steps; i++)
        {
            var cell = new Cell((int)Math.Floor(from.X + 0.5 + dx * (double)i / steps),
                (int)Math.Floor(from.Y + 0.5 + dy * (double)i / steps));
            if (cell == previous) continue;
            if (cell.X != previous.X && cell.Y != previous.Y &&
                (!CanWalk(new(cell.X, previous.Y), open) || !CanWalk(new(previous.X, cell.Y), open)))
                return false;
            if (cell!=to && !CanWalk(cell, open)) return false;
            previous = cell;
        }
        return true;
    }

    private static TestDungeonLayout Load()
    {
        var assembly = typeof(TestDungeonLayout).Assembly;
        static byte[] Read(System.Reflection.Assembly assembly, string name)
        {
            using var source = assembly.GetManifestResourceStream("IRLMMO.Api.TestDungeonContent." + name)
                ?? throw new InvalidDataException($"Missing staff test dungeon resource {name}.");
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            return bytes.ToArray();
        }

        return ReadPackage(Read(assembly, "dungeon.json"), Read(assembly, "linked-content.json"),
            JsonSerializer.Deserialize<QuestDefinition>(Read(assembly, "quest-content.json"), Json));
    }

    public static TestDungeonLayout ReadPackage(byte[] layout, byte[] linked, QuestDefinition? quest = null)
    {
        var package = JsonSerializer.Deserialize<Package>(layout, Json) ?? throw new InvalidDataException("Missing dungeon layout.");
        using var content = JsonDocument.Parse(linked);
        var definitions = content.RootElement.GetProperty("definitions").EnumerateArray().ToDictionary(
            row => row.GetProperty("id").GetString()!, row => row.GetProperty("record").Clone());
        if (quest is null)
        {
            var placedNpcIds = package.Dungeon.Objects.Where(obj => obj.Kind == 1).Select(obj => obj.ContentId).ToHashSet();
            var localQuests = definitions.Values.Where(record => record.TryGetProperty("offerNpcId", out var npc)
                && placedNpcIds.Contains(npc.GetString())).Select(record => record.Deserialize<QuestDefinition>(Json)!)
                .ToArray();
            if (localQuests.Length > 1) throw new InvalidDataException("This dungeon runtime supports one local quest per map.");
            quest = localQuests.SingleOrDefault() ?? new("", "", "", "", "", []);
        }
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(layout).ReplaceLineEndings("\r\n"))));
        var outside=content.RootElement.TryGetProperty("worldDungeonQuests",out var tasks)?tasks.Deserialize<Outside[]>(Json)??[]:[];
        return new TestDungeonLayout(package, definitions, quest, hash, outside);
    }

    private sealed record Package(int FormatVersion, Layout Dungeon, DifficultyProfile[]? EnemyDifficultyProfiles);
    public sealed record Layout(int Width, int Height, double MetersPerTile, Cell Entrance, Cell Exit, Tile[] Tiles,
        Placement[] Objects, Rule[] Rules, Encounter[]? Encounters, int RewardGold, int RewardExperience, JsonElement[] Rewards,
        string Id = "", string Name = "", string Description = "", string UnlockQuestId = "",
        int MinimumRecommendedLevel = 1, int MaximumRecommendedLevel = 1, int TargetMinutes = 0, IRLMMO.Authoring.PartyPolicy? PartyPolicy = null, bool ExplorationEnabled=false,int FogRadius=0,Room[]? Rooms=null, AdventureZone? Zone=null, IRLMMO.Activities.ProjectSite? ProjectSite=null,bool EventMap=false,IRLMMO.Activities.ZoneEventSite[]? WorldEvents=null, IRLMMO.Authoring.MapStory[]? Stories=null, int CombatLevel=0,string? FirstClearItem=null,int FrostlightTokens=0,Placement? Escort=null);
    public readonly record struct Cell(int X, int Y);
    public sealed record Tile(Cell Cell, int Layer, bool? CollisionOverride, bool ImpassableTerrain, bool WalkableSurface)
    {
        public bool Blocks => CollisionOverride ?? (ImpassableTerrain || Layer is 1 or 2);
    }
    public sealed record FinderLink(string DungeonId, string Title, string Introduction, int MinimumLevel = 1)
    {
        public bool Valid(string source) => !string.IsNullOrWhiteSpace(DungeonId) && DungeonId != source &&
            !string.IsNullOrWhiteSpace(Title) && Title.Length <= 60 && !string.IsNullOrWhiteSpace(Introduction) &&
            Introduction.Length <= 600 && MinimumLevel is >= 1 and <= 50;

        public bool Accepts(string? target, IEnumerable<int> levels) =>
            target == DungeonId && levels.Any() && levels.All(level => level >= MinimumLevel);
    }
    public sealed record Placement(string Id, string Name, int Kind, Cell Cell, string? ContentId, bool BlocksMovement,
        bool StartsOpen, bool Interactable, bool RequiresLineOfSight, int StartsAs, string? EncounterId,
        int Level, double AggroMeters, int Difficulty, FootprintTile[]? SpriteTiles, JsonElement InteractionVisual,
        decimal HealthMultiplier = 1, decimal AttackMultiplier = 1, decimal ArmorMultiplier = 1,
        decimal SpellPowerMultiplier = 1, decimal MagicResistanceMultiplier = 1, Passage? Passage=null, string? AssetId=null,int SpriteIndex=0, string Group="",double VerticalOffsetTiles=0, double Scale=1,JsonElement Animation=default, IRLMMO.Authoring.DungeonPrize? Prize=null, bool Objective=false, Cell[]? WalkPath=null, string[]? SayLines=null, int[]? WalkTimes=null, int? SayEvery=null, string? PatrolLeader=null,int? RespawnSeconds=null, FinderLink? FinderService=null,WalkStop[]? WalkStops=null)
    {
        public bool IsHostileEnemy => Kind == 0 && StartsAs == 2;
        public IEnumerable<Cell> Footprint() => SpriteTiles is { Length: > 0 }
            ? SpriteTiles.Select(tile => new Cell(Cell.X + tile.Offset.X, Cell.Y + tile.Offset.Y)) : [Cell];
        public bool Covers(Cell cell) => Footprint().Contains(cell);
    }
    public sealed record FootprintTile(Cell Offset,int Index=0);
    public sealed record Rule(int Trigger, string SourceId, string TargetId, string? RequiredSwitchId, int Action, string Group="");
    public sealed record Encounter(string Id, int Start, int? RespawnSeconds=null,string? AfterEncounter=null,
        string? AfterSwitch=null,string? Pattern=null,bool Required=false,IRLMMO.Core.Dungeons.EncounterPrize? Victory=null);
    public sealed record QuestDefinition(string Id, string Name, string Description, string OfferNpcId,
        string TurnInNpcId, IRLMMO.Authoring.DungeonGoal[] Objectives);
    public sealed record DifficultyProfile(int Id, decimal Health, decimal AttackPower, decimal SpellPower,
        decimal Armor, decimal MagicResistance, string? Name = null);
}
