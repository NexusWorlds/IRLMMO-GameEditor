using System.Text.Json.Serialization;

namespace IRLMMO.GameEditor;

public enum DungeonLayer { Floor = 0, Walls = 1, Props = 2, FloorOverlay = 3, Shadows = 4 }
public enum DungeonObjectKind { Enemy, Npc, Quest, Switch, Gate, Prop, Checkpoint, Teleport, Landing, Chest, Harvest, Rescue }
public enum DungeonDisposition { Friendly, Neutral, Hostile }
public enum DungeonTrigger { Interact, EnemyDefeated, GroupDefeated, EncounterDefeated, DialogueChoice, WalkOn }
public enum DungeonAction { Open, Close, Toggle, Move, SetDisposition, StartEncounter }
public enum DungeonEncounterStart { AggroOrEngage, RuleOnly }
public enum DungeonDifficulty { Medium, Easy, Hard, Elite, Nightmare, Boss }

internal enum DungeonTileAccess { Walkable, OutsideMap, MissingFloor, BlockedFloor, BlockedFloorOverlay, BlockedWall, BlockedProp }
internal sealed record DungeonPlacementBlocker(DungeonCell Cell, DungeonTileAccess Access);

public sealed class DungeonProject
{
    [JsonInclude] internal WorkspaceState? Workspace { get; set; }
    public List<DungeonDefinition> Dungeons { get; init; } = [];
    public List<DungeonDefinition> Prefabs { get; init; } = [];
    public List<DungeonAsset> Assets { get; init; } = [];
}

public sealed partial class DungeonDefinition
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonObject? Escort {get;set;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Authoring.MapStory[]? Stories {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int CombatLevel {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int FrostlightTokens {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? FirstClearItem {get;set;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Activities.ZoneEventSite[]? WorldEvents {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Activities.ProjectSite? ProjectSite { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Activities.ArenaRules? Arena { get; set; }
    public string Id { get; init; } = "";
    public string Name { get; set; } = "New map";
    public string Description { get; set; } = "";
    public string UnlockQuestId { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AdventureZone? Zone { get; set; }
    public bool ExplorationEnabled { get; set; }
    public int FogRadius { get; set; }
    public int Width { get; set; } = 80;
    public int Height { get; set; } = 60;
    public decimal MetersPerTile { get; set; } = 2m;
    public int MinimumRecommendedLevel { get; set; } = 10;
    public int MaximumRecommendedLevel { get; set; } = 15;
    public int RecommendedPartySize { get; set; } = 4;
    public IRLMMO.Authoring.PartyPolicy? PartyPolicy { get; set; }
    public int TargetMinutes { get; set; } = 50;
    public int RewardGold { get; set; }
    public int RewardExperience { get; set; }
    public List<DungeonReward> Rewards { get; init; } = [];
    public DungeonCell? Entrance { get; set; }
    public DungeonCell? Exit { get; set; }
    public List<DungeonTile> Tiles { get; init; } = [];
    public List<DungeonObject> Objects { get; init; } = [];
    public List<DungeonRule> Rules { get; init; } = [];
    public List<DungeonEncounter> Encounters { get; init; } = [];
    public List<DungeonEnemyPreset> EnemyPresets { get; init; } = [];
    public List<DungeonRoom> Rooms { get; init; } = [];

    private Dictionary<(DungeonCell, DungeonLayer), DungeonTile>? tileIndex;

    [JsonIgnore]
    internal IReadOnlyCollection<DungeonTile> IndexedTiles => Index.Values;

    private Dictionary<(DungeonCell, DungeonLayer), DungeonTile> Index =>
        tileIndex ??= Tiles.GroupBy(tile => (tile.Cell, tile.Layer)).ToDictionary(group => group.Key, group => group.Last());

    internal DungeonTile? GetTile(DungeonCell cell, DungeonLayer layer) => Index.GetValueOrDefault((cell, layer));

    internal void Paint(DungeonCell cell, DungeonLayer layer, DungeonTile? tile)
    {
        var index = Index;
        if (index.Remove((cell, layer), out var old))
            Tiles.Remove(old);
        if (tile is not null)
        {
            Tiles.Add(tile);
            index[(cell, layer)] = tile;
        }
    }

    internal void ReplaceTiles(IEnumerable<(DungeonCell Cell, DungeonLayer Layer)> remove, IReadOnlyList<DungeonTile> insert)
    {
        var keys = remove.Concat(insert.Select(tile => (tile.Cell, tile.Layer))).ToHashSet();
        Tiles.RemoveAll(tile => keys.Contains((tile.Cell, tile.Layer)));
        Tiles.AddRange(insert);
        tileIndex = null;
    }

    internal bool Contains(DungeonCell cell) => cell.X >= 0 && cell.Y >= 0 && cell.X < Width && cell.Y < Height;

    internal bool IsWalkable(DungeonCell cell) => TileAccess(cell) == DungeonTileAccess.Walkable;

    internal DungeonTileAccess TileAccess(DungeonCell cell)
    {
        if (!Contains(cell))
            return DungeonTileAccess.OutsideMap;
        if (GetTile(cell, DungeonLayer.Floor) is not { } floor)
            return DungeonTileAccess.MissingFloor;
        var overlay = GetTile(cell, DungeonLayer.FloorOverlay);
        var traversableFloor = !floor.BlocksMovement || (floor.CollisionOverride != true && overlay?.WalkableSurface == true);
        if (!traversableFloor)
            return DungeonTileAccess.BlockedFloor;
        if (overlay?.BlocksMovement == true)
            return DungeonTileAccess.BlockedFloorOverlay;
        if (GetTile(cell, DungeonLayer.Walls)?.BlocksMovement == true)
            return DungeonTileAccess.BlockedWall;
        return GetTile(cell, DungeonLayer.Props)?.BlocksMovement == true
            ? DungeonTileAccess.BlockedProp : DungeonTileAccess.Walkable;
    }
}

public sealed class DungeonReward
{
    public string ItemId { get; set; } = "";
    public int Quantity { get; set; } = 1;
}

public sealed record EncounterPrize(int Tokens,string? ItemId,int ChancePercent,int? BaseXp=null);

public sealed class DungeonEncounter
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public EncounterPrize? Victory { get; set; }
    public string Id { get; init; } = "";
    public string Name { get; set; } = "";
    public DungeonEncounterStart Start { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public string? AfterEncounter {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public string? AfterSwitch {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public string? Pattern {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Required {get;set;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RespawnSeconds { get; set; }
    [JsonIgnore] public int RespawnDelay { get => RespawnSeconds ?? 300; set => RespawnSeconds = value == 300 ? null : value; }
}

public sealed record DungeonEnemyPreset(string Id, string Name, DungeonObject Template);
public sealed record DungeonRoom(string Id, string Name, DungeonArea Area) { public string Music { get; set; } = "DUNGEON"; public bool NoFog { get; set; } }

public readonly record struct DungeonCell(int X, int Y)
{
    public override string ToString() => $"{X}, {Y}";
    internal int DistanceTo(DungeonCell other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
    internal DungeonCell Offset(DungeonCell delta) => new(X + delta.X, Y + delta.Y);
}

public readonly record struct DungeonArea(DungeonCell Start, DungeonCell End)
{
    internal static DungeonArea Between(DungeonCell first, DungeonCell second) => new(
        new(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y)),
        new(Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)));

    internal int Width => End.X - Start.X + 1;
    internal int Height => End.Y - Start.Y + 1;
    internal DungeonCell Center => new(Start.X + (Width - 1) / 2, Start.Y + (Height - 1) / 2);
    internal bool Contains(DungeonCell cell) => cell.X >= Start.X && cell.X <= End.X && cell.Y >= Start.Y && cell.Y <= End.Y;
    internal DungeonArea Offset(DungeonCell delta) => new(Start.Offset(delta), End.Offset(delta));
}

public sealed record DungeonAsset(string Id, string Name, string File, int TileWidth, int TileHeight, int Columns, int Rows, string Sha256)
{
    [JsonIgnore]
    internal int Count => Columns * Rows;
}

public sealed record DungeonAnimation(int FrameMilliseconds, int[] Frames)
{
    internal bool IsValid(int count) => FrameMilliseconds is >= 16 and <= 10000 &&
        Frames is { Length: >= 2 and <= 256 } && Frames.All(index => index >= 0 && index < count);

    internal int At(long milliseconds, int fallback) =>
        FrameMilliseconds <= 0 || Frames is not { Length: > 0 } || milliseconds < 0
            ? fallback
            : Frames[(int)(milliseconds / FrameMilliseconds % Frames.Length)];
}

public sealed class DungeonTile
{
    public DungeonCell Cell { get; init; }
    public DungeonLayer Layer { get; init; }
    public string? AssetId { get; init; }
    public int Index { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WallFamily { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonCell? WallFaceOf { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonAnimation? Animation { get; init; }
    public bool? CollisionOverride { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ImpassableTerrain { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WalkableSurface { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ShadowOverWalls { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool GeneratedShadow { get; init; }

    [JsonIgnore]
    internal bool BlocksByDefault => ImpassableTerrain || Layer is DungeonLayer.Walls or DungeonLayer.Props;
    [JsonIgnore]
    internal bool BlocksMovement => Layer != DungeonLayer.Shadows && (CollisionOverride ?? BlocksByDefault);
}

public sealed record DungeonSpriteTile(DungeonCell Offset, int Index,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DungeonAnimation? Animation = null);

public sealed record RescueDisplay(string Kind, string Id, Appearance? Look = null)
{
    internal static RescueDisplay RandomNpc()
    {
        var look = new Appearance();
        foreach (var field in Appearance.StyleFields)
        {
            if (field.Optional && !(field.Property == nameof(Appearance.BeardStyle) && Random.Shared.Next(4) == 0))
                continue;
            typeof(Appearance).GetProperty(field.Property)!.SetValue(look, Random.Shared.Next(field.Count));
        }
        string Tint(int index)
        {
            var palette = Appearance.TintFields[index].Colors;
            return palette[Random.Shared.Next(palette.Length)];
        }
        look.SkinColor = Tint(0);
        look.HairColor = look.BeardColor = look.BrowColor = Tint(1);
        return new("random", "", look);
    }

    internal ContentRecord? Resolve(ContentSnapshot data) => Kind switch
    {
        "npc" => data.Npcs.FirstOrDefault(x => x.Id == Id),
        "item" => data.Items.FirstOrDefault(x => x.Id == Id),
        _ => null
    };
}

public sealed record DungeonFinderService(string DungeonId,string Title,string Introduction,int MinimumLevel = 1);

public sealed class DungeonObject
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonFinderService? FinderService { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ArenaRole { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PatrolPlan? Patrol { get; set; }
    public string Id { get; init; } = "";
    public string Name { get; set; } = "";
    public DungeonObjectKind Kind { get; init; }
    public DungeonCell Cell { get; set; }
    public string? ContentId { get; init; }
    public string? DialogueNpcId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RescueDisplay? Display { get; set; }
    public string? AssetId { get; set; }
    public int SpriteIndex { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonSpriteTile[]? SpriteTiles { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonAnimation? Animation { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonInteractionVisual? InteractionVisual { get; set; }
    public bool BlocksMovement { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Passage? Passage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IRLMMO.Authoring.DungeonPrize? Prize { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Objective { get; set; }
    [JsonIgnore] internal bool IsReward => Kind is DungeonObjectKind.Chest or DungeonObjectKind.Harvest or DungeonObjectKind.Rescue;
    public bool StartsOpen { get; set; }
    public bool Interactable { get; set; }
    public bool RequiresLineOfSight { get; set; } = true;
    public DungeonDisposition StartsAs { get; set; } = DungeonDisposition.Hostile;
    public string Group { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EncounterId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DungeonDifficulty Difficulty { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RespawnSeconds { get; set; }
    [JsonIgnore] public int RespawnDelay { get => RespawnSeconds ?? 300; set => RespawnSeconds = value == 300 ? null : value; }
    public int Level { get; set; } = 10;
    public decimal AggroMeters { get; set; } = 5m;
    public decimal Scale { get; set; } = 1m;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public decimal VerticalOffsetTiles { get; set; }
    public decimal HealthMultiplier { get; set; } = 1m;
    public decimal AttackMultiplier { get; set; } = 1m;
    public decimal ArmorMultiplier { get; set; } = 1m;
    public decimal SpellPowerMultiplier { get; set; } = 1m;
    public decimal MagicResistanceMultiplier { get; set; } = 1m;

    internal bool HasInteractiveStates => IsReward || Kind is DungeonObjectKind.Gate or DungeonObjectKind.Switch or DungeonObjectKind.Prop;
    internal bool OpensCollision => Kind == DungeonObjectKind.Gate || InteractionVisual?.OpenClearsCollision == true;

    internal IEnumerable<DungeonCell> Footprint(DungeonCell anchor) => SpriteTiles is { Length: > 0 } tiles
        ? tiles.Select(tile => new DungeonCell(anchor.X + tile.Offset.X, anchor.Y + tile.Offset.Y))
        : [anchor];

    internal bool Covers(DungeonCell anchor, DungeonCell cell) => SpriteTiles is { Length: > 0 } tiles
        ? tiles.Any(tile => tile.Offset.X == cell.X - anchor.X && tile.Offset.Y == cell.Y - anchor.Y)
        : cell == anchor;

    internal int DistanceTo(DungeonCell anchor, DungeonCell cell) => SpriteTiles is { Length: > 0 }
        ? Footprint(anchor).Min(point => point.DistanceTo(cell)) : anchor.DistanceTo(cell);

    internal bool IsAnimated => Animation is not null || SpriteTiles?.Any(tile => tile.Animation is not null) == true;

    internal bool CanPlaceAt(DungeonDefinition dungeon, DungeonCell anchor) => PlacementBlocker(dungeon, anchor) is null;

    internal DungeonPlacementBlocker? PlacementBlocker(DungeonDefinition dungeon, DungeonCell anchor)
    {
        var onlyRequiresBounds = Kind == DungeonObjectKind.Prop && IsAnimated && !BlocksMovement;
        foreach (var cell in Footprint(anchor))
        {
            var access = onlyRequiresBounds
                ? (dungeon.Contains(cell) ? DungeonTileAccess.Walkable : DungeonTileAccess.OutsideMap)
                : dungeon.TileAccess(cell);
            if (access != DungeonTileAccess.Walkable)
                return new(cell, access);
        }
        return null;
    }

    internal DungeonObject CopyEnemy(string id, DungeonCell cell) => CopyPlacement(id, cell, null, "");

    internal DungeonObject CopyPlacement(string id, DungeonCell cell, string? encounterId, string group) => new()
    {
        Id = id, Name = Name, Kind = Kind, ContentId = ContentId, Cell = cell, ArenaRole = ArenaRole,
        Patrol = Patrol?.Shift(cell.X-Cell.X,cell.Y-Cell.Y),
        FinderService = FinderService, DialogueNpcId = DialogueNpcId, Display = Display is null ? null :
            System.Text.Json.JsonSerializer.Deserialize<RescueDisplay>(System.Text.Json.JsonSerializer.Serialize(Display)), AssetId = AssetId, SpriteIndex = SpriteIndex,
        SpriteTiles = SpriteTiles?.Select(tile => tile with { Animation = CopyAnimation(tile.Animation) }).ToArray(),
        Objective=Objective, Prize=Prize?.Copy(), Animation = CopyAnimation(Animation), InteractionVisual = InteractionVisual?.Copy(), Passage=Passage is null ? null : Passage with {},
        BlocksMovement = BlocksMovement, StartsOpen = StartsOpen, Interactable = Interactable, EncounterId = encounterId, Group = group,
        RequiresLineOfSight = RequiresLineOfSight, StartsAs = StartsAs, Difficulty = Difficulty, Level = Level, RespawnSeconds = RespawnSeconds,
        AggroMeters = AggroMeters, Scale = Scale, VerticalOffsetTiles = VerticalOffsetTiles,
        HealthMultiplier = HealthMultiplier, AttackMultiplier = AttackMultiplier,
        ArmorMultiplier = ArmorMultiplier, SpellPowerMultiplier = SpellPowerMultiplier, MagicResistanceMultiplier = MagicResistanceMultiplier
    };

    private static DungeonAnimation? CopyAnimation(DungeonAnimation? source) =>
        source is null ? null : source with { Frames = [.. source.Frames] };

    public override string ToString() => Kind == DungeonObjectKind.Rescue && Passage?.Style == "Pickup"
        ? (Name == "Quest item" ? Name : $"{Name} (Quest item)") : $"{Name} ({Kind})";
}

public sealed class DungeonRule
{
    public string Id { get; init; } = "";
    public DungeonTrigger Trigger { get; set; }
    public string SourceId { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DialogueScriptId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DialogueChoiceId { get; set; }
    public string Group { get; set; } = "";
    public string? RequiredSwitchId { get; set; }
    public DungeonAction Action { get; set; }
    public string TargetId { get; set; } = "";
    public DungeonCell Destination { get; set; }
    public DungeonDisposition Disposition { get; set; }
}
