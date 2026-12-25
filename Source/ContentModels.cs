using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IRLMMO.GameEditor;

public abstract class ContentObject
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalFields { get; set; }
}

public abstract partial class ContentRecord : ContentObject, INotifyPropertyChanged
{
    private string name = "";
    public string Id { get; init; } = "";
    public string Name
    {
        get => name;
        set
        {
            if (name == value)
                return;
            name = value;
            NotifyPropertyChanged(nameof(Name));
            NotifyPropertyChanged(nameof(CatalogueName));
        }
    }

    [JsonIgnore]
    public virtual string CatalogueName => Name;

    protected void NotifyPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ContentSnapshot : ContentObject
{
    public int SchemaVersion { get; init; }
    public string Revision { get; init; } = "";
    public string Source { get; init; } = "";
    public string? AndroidRevision { get; init; }
    public string? ServerRevision { get; init; }
    public string? ServerBuild { get; init; }
    public IReadOnlyList<GameplayRule> Rules { get; init; } = [];
    public Dictionary<string, LookupOptionSet> Lookups { get; init; } = [];
    public ObservableCollection<Npc> Npcs { get; init; } = [];
    public ObservableCollection<Item> Items { get; init; } = [];
    public ObservableCollection<Quest> Quests { get; init; } = [];
    public ObservableCollection<StoryDialogue> StoryDialogues { get; init; } = [];
    public ObservableCollection<Enemy> Enemies { get; init; } = [];
    public ObservableCollection<PlayerClass> Classes { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ObservableCollection<ClassAbility>? ClassAbilities { get; set; }
    public ObservableCollection<Recipe> Recipes { get; init; } = [];
    public ObservableCollection<ServerSetting> ServerSettings { get; init; } = [];
    public Dictionary<string, string> Professions { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, EnemyCombatValues>? EnemyBaseStatsByLevel { get; init; }
    public Dictionary<string, string[]> SourceMap { get; init; } = [];
}

public abstract class DialogueScript : ContentRecord
{
    public string EntryDialogueId { get; set; } = "";
    public ObservableCollection<DialogueNode> Dialogue { get; init; } = [];
}

public sealed class StoryDialogue : DialogueScript
{
    public string Description { get; set; } = "";
    public string Trigger { get; set; } = "Manual";
    internal bool IsNpcChapter => Trigger == "Published chapter";
    public string EventKey { get; set; } = "";
}

public enum StoryBeatKind { Note, Quest, NpcDialogue, StoryDialogue }

public sealed class StoryBeat
{
    public string Id { get; init; } = "";
    public StoryBeatKind Kind { get; init; }
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public string RecordId { get; init; } = "";
    public string DialogueNodeId { get; set; } = "";
}

public sealed record StoryLink(string From, string To);

public sealed class Storyboard
{
    public ObservableCollection<StoryBeat> Beats { get; init; } = [];
    public ObservableCollection<StoryLink> Links { get; init; } = [];
}

public sealed partial class Npc : DialogueScript
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Type { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MentorKind { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ObservableCollection<NpcPlacement>? Placements { get; set; }

    [JsonIgnore]
    public string CatalogueType => CatalogueMetadata.NpcType(this);
    [JsonIgnore]
    public string CatalogueMentor => CatalogueMetadata.NpcMentor(this);
    public string Role { get; set; } = "";
    public string Description { get; set; } = "";
    public string Greeting { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public Appearance Appearance { get; init; } = new();
    public ObservableCollection<ShopOffer> Shop { get; init; } = [];
    public ObservableCollection<ContentLink> Quests { get; init; } = [];
}

public sealed class NpcPlacement : ContentObject
{
    public string Kind { get; set; } = "Description";
    public string Area { get; set; } = "";
    public string Anchor { get; set; } = "";
    public string Notes { get; set; } = "";
    [JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public double? Latitude { get; set; }
    [JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public double? Longitude { get; set; }
    [JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public double? LocalX { get; set; }
    [JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public double? LocalY { get; set; }
}

public sealed class Appearance : ContentObject
{
    public int SchemaVersion { get; init; } = 2;
    public int HairStyle { get; set; }
    public int BeardStyle { get; set; } = -1;
    public int EyesStyle { get; set; }
    public int BrowStyle { get; set; }
    public int MouthStyle { get; set; }
    public int EyewearStyle { get; set; } = -1;
    public int TopStyle { get; set; }
    public int BottomStyle { get; set; }
    public int GlovesStyle { get; set; }
    public int BootsStyle { get; set; }
    public int HelmetStyle { get; set; } = -1;
    public int BackStyle { get; set; } = -1;
    public int GearRightStyle { get; set; } = -1;
    public int GearLeftStyle { get; set; } = -1;
    public string SkinColor { get; set; } = "#E9B58E";
    public string HairColor { get; set; } = "#4A3023";
    public string BeardColor { get; set; } = "#4A3023";
    public string BrowColor { get; set; } = "#4A3023";

    public static readonly AppearanceField[] StyleFields =
    [
        new("Hair", nameof(HairStyle), "hair_short", 30),
        new("Beard", nameof(BeardStyle), "beard", 10, true),
        new("Eyes", nameof(EyesStyle), "eyes", 20),
        new("Brows", nameof(BrowStyle), "brow", 10),
        new("Mouth", nameof(MouthStyle), "mouth", 10),
        new("Eyewear", nameof(EyewearStyle), "eyewear", 30, true),
        new("Top", nameof(TopStyle), "top", 60),
        new("Bottom", nameof(BottomStyle), "bottom", 60),
        new("Gloves", nameof(GlovesStyle), "gloves", 40),
        new("Boots", nameof(BootsStyle), "boots", 30),
        new("Helmet", nameof(HelmetStyle), "helmet", 65, true),
        new("Back", nameof(BackStyle), "back", 45, true),
        new("Right hand", nameof(GearRightStyle), "gear_right", 66, true),
        new("Left hand", nameof(GearLeftStyle), "gear_left", 45, true)
    ];

    public static readonly (string Label, string Property, string[] Colors)[] TintFields =
    [
        ("Skin", nameof(SkinColor), ["#F4D3B5", "#E9B58E", "#D59468", "#B97652", "#91563D", "#6D3F2E", "#43281F"]),
        ("Hair colour", nameof(HairColor), HairPalette()),
        ("Beard colour", nameof(BeardColor), HairPalette()),
        ("Brow colour", nameof(BrowColor), HairPalette())
    ];

    private static string[] HairPalette() =>
        ["#221B18", "#4A3023", "#6A432A", "#8B5A32", "#B58B61", "#D0A45D",
         "#D8D1C3", "#8C8B8D", "#7B2E2E", "#35515C", "#5A3F72", "#3F5832"];
}

public sealed record AppearanceField(string Label, string Property, string Category, int Count, bool Optional = false)
{
    public int Read(Appearance appearance) => (int)typeof(Appearance).GetProperty(Property)!.GetValue(appearance)!;
    // Drafts remain readable without a connected atlas. Pack review verifies exact skin membership.
    internal bool IsCustom(int value) => value is >=1000 and <2000 && AvatarLayer.IsEquipment(Category);
    internal bool Supports(int value) => (value >= (Optional ? -1 : 0) && value < Count) || IsCustom(value);
}

public sealed class DialogueNode : ContentObject
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Speaker { get; set; }
    public string Id { get; init; } = "";
    public string Text { get; set; } = "";
    public ObservableCollection<DialogueChoice> Choices { get; init; } = [];
}

public sealed class DialogueChoice : ContentObject
{
    public string Id { get; init; } = "";
    public string Label { get; set; } = "";
    public string NextNodeId { get; set; } = "";
    public string Action { get; set; } = "";
    public string QuestId { get; set; } = "";
    public string Condition { get; set; } = "";
}

public sealed class ShopOffer : ContentObject
{
    // Existing gold offers may omit this field in old snapshots.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? CurrencyType { get;set; }
    [JsonIgnore]
    public string Tender { get=>CurrencyType??IRLMMO.Authoring.ShopRules.Gold; set=>CurrencyType=value; }
    public string Id { get; init; } = "";
    public string ItemId { get; set; } = "";
    public long Price { get; set; } = 1;
    public int Quantity { get; set; } = 1;
    public int MaximumPurchase { get; set; } = 1;
    public bool Enabled { get; set; } = true;
}

public sealed class ContentLink : ContentObject
{
    public string TargetId { get; set; } = "";
}

public sealed partial class Item : ContentRecord
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceNotes { get; set; }
    public string Description { get; set; } = "";
    public string IconKey { get; set; } = "";
    public string Category { get; set; } = "";
    public string EquipmentSlot { get; set; } = "";
    public int RequiredLevel { get; set; } = 1;
    public int MaximumStack { get; set; } = 1;
    public ObservableCollection<ContentRule> Stats { get; init; } = [];
    public ObservableCollection<ContentRule> Effects { get; init; } = [];
    public ObservableCollection<ItemAction> Actions { get; init; } = [];
}

public sealed class ItemAction : ContentObject
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string When { get; set; } = "";
}

public sealed class Quest : ContentRecord
{
    // Included in the record editor's normal save/revert copy only. Seasonal
    // records publish in settings, never as a duplicate world or map quest.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public SeasonalEdit? Festival {get;set;}
    private string? cadence;
    public string Cadence { get => cadence ?? "Once"; set => cadence = value; }
    [JsonIgnore]
    internal bool HasExplicitCadence => cadence is not null;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RotationGroup { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int MinimumActiveClassLevel { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MailOverflowRewards { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Type { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RelatedClass { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RelatedProfession { get; set; }

    [JsonIgnore]
    public string CatalogueType => CatalogueMetadata.QuestType(this);
    [JsonIgnore]
    public string CatalogueClass => CatalogueMetadata.QuestClass(this);
    [JsonIgnore]
    public string CatalogueProfession => CatalogueMetadata.QuestProfession(this);
    public string Description { get; set; } = "";
    public string OfferNpcId { get; set; } = "";
    public string TurnInNpcId { get; set; } = "";
    public long Experience { get; set; }
    public long Gold { get; set; }
    public ObservableCollection<ContentRule> Conditions { get; init; } = [];
    public ObservableCollection<ContentRule> Objectives { get; init; } = [];
    public ObservableCollection<ContentRule> Rewards { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<QuestFlowConnection>? Flow { get; set; }
}

public sealed class ContentRule : ContentObject, INotifyPropertyChanged
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlowId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DungeonId { get; set; }
    private string kind = "";
    private string target = "";
    private int amount = 1;

    public string Kind { get => kind; set => Set(ref kind, value, nameof(Kind)); }
    public string Target { get => target; set => Set(ref target, value, nameof(Target)); }
    public int Amount { get => amount; set => Set(ref amount, value, nameof(Amount)); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, string property)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}

public sealed record EditorDraft(int FormatVersion, ContentSnapshot Baseline, ContentSnapshot Working,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, Dictionary<string, GraphPosition>>? GraphLayouts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Storyboard? Storyboard = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    PendingRecordDraft? PendingRecord = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DungeonProject? Dungeons = null, List<IRLMMO.Authoring.Award>? Achievements = null);

public sealed record PendingRecordDraft(int Section, int Tab, JsonElement Record, string? LinkedNpcId, string? LinkedNpcTab);
public sealed record ChangeSet(
    int FormatVersion, string BaseRevision, string Source, string? ServerRevision,
    string? AndroidRevision, string BaselineSha256, string CreatedUtc,
    Dictionary<string, string[]> SourceMap, IReadOnlyList<RecordChange> Changes);
public sealed record RecordChange(string Category, string Id, string Operation, JsonElement? Before, JsonElement? After)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ChangeInstruction>? Instructions { get; init; }
}

public sealed record FieldChange(string Path, string Operation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Before,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? After);

public sealed record ChangeTarget(string Repository, string File, string Symbol,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Table = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Selector = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Column = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? JsonPath = null);

public sealed record ChangeInstruction(string Scope, ChangeTarget Target, string Apply, string Verify, IReadOnlyList<FieldChange> Fields);
