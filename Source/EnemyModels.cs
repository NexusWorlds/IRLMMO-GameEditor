using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace IRLMMO.GameEditor;

public sealed class Enemy : ContentRecord
{
    private string encounterKey = "";

    public string Description { get; set; } = "";
    public string SpeciesKey { get; set; } = "";
    public string VariantKey { get; set; } = "";
    public string FactionKey { get; set; } = "";
    public string Rank { get; set; } = "standard";
    public string DefaultDisposition { get; set; } = "hostile";
    public string VisualAssetKey { get; set; } = "";
    public string EncounterArchetypeId { get; set; } = "brawler";
    public string DifficultyProfileId { get; set; } = "standard_open_world";
    public string RewardProfileId { get; set; } = "standard_creature";
    public string AffixPoolId { get; set; } = "none";
    public string EncounterKey
    {
        get => encounterKey;
        set
        {
            if (encounterKey == value)
                return;
            encounterKey = value;
            NotifyPropertyChanged(nameof(EncounterKey));
            NotifyPropertyChanged(nameof(CatalogueName));
        }
    }

    [JsonIgnore]
    public override string CatalogueName => EncounterKey switch
    {
        "cinderback" => "Cinderback, the Walking Caldera",
        "hollow_marshal" => "The Hollow Marshal",
        "angel" => "Angel, Keeper of the Shattered Sky",
        _ => Name
    };

    [JsonIgnore]
    public string CatalogueRank => Rank != "world_boss" ? Rank :
        string.IsNullOrEmpty(EncounterKey) ? "World Boss" : "World Boss Raid";
    public string CreatureDefinitionId { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public bool IsWorldSpawnEligible { get; set; } = true;
    public EnemyStats Stats { get; init; } = new();
    public EnemyMovement Movement { get; init; } = new();
    public ObservableCollection<NpcPlacement> Placements { get; init; } = [];
    public ObservableCollection<EnemyAbility> Abilities { get; init; } = [];
    public ObservableCollection<EnemyPhase> Phases { get; init; } = [];
    public ObservableCollection<EnemyMechanic> Mechanics { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<EnemyMechanicReference>? ServerMechanics { get; init; }
    public ObservableCollection<EnemyLoot> Loot { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WorldBossLootSettings? WorldBossLoot { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EnemyRewardPreview? CombatRewards { get; init; }
    public long Experience { get; set; }
    public long Gold { get; set; }
}

public sealed record EnemyRewardPreview(int ReferenceLevel, long Experience, long Gold,
    string? EssenceItemId, int EssenceQuantity, bool UsesEncounterLevel);

public sealed class EnemyStats : ContentObject
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EnemyScaling? Scaling { get; set; }
    public int? Level { get; set; } = 1;
    public int MinimumEncounterLevel { get; set; } = 1;
    public int MaximumEncounterLevel { get; set; } = 1000;
    public int? MaxHealth { get; set; }
    public decimal? AttackPower { get; set; }
    public decimal? SpellPower { get; set; }
    public decimal? Armor { get; set; }
    public decimal? MagicResistance { get; set; }
    public decimal? AttackPowerMultiplier { get; set; }
    public decimal? ArmorMultiplier { get; set; }
    public decimal? HealthPerAdditionalPlayerPercent { get; set; }
    public decimal? DamagePerAdditionalPlayerPercent { get; set; }
    public ObservableCollection<ContentRule> Modifiers { get; init; } = [];
}

public sealed class EnemyMovement : ContentObject
{
    public decimal DetectionRadiusMeters { get; set; }
    public decimal InteractionRadiusMeters { get; set; }
    public decimal AggroRadiusMeters { get; set; }
    public decimal EncounterTriggerRadiusMeters { get; set; }
    public decimal LeashRadiusMeters { get; set; }
    public decimal PursuitSpeedMetersPerSecond { get; set; }
    public decimal ReturnSpeedMetersPerSecond { get; set; }
    public decimal AlertSeconds { get; set; }
    public int RespawnSeconds { get; set; }
    public int SpawnWeight { get; set; } = 1;
}

public sealed class EnemyAbility : ContentRecord
{
    public string AbilityKey { get; set; } = "";
    public string Description { get; set; } = "";
    public string TargetRule { get; set; } = "enemy_single";
    public string Telegraph { get; set; } = "";
    public int CommitmentMilliseconds { get; set; }
    public int CooldownMilliseconds { get; set; }
    public decimal RangeMeters { get; set; }
    public int Priority { get; set; }
    public bool CanBeInterrupted { get; set; }
    public bool CanBeDodged { get; set; } = true;
    public bool CanCritical { get; set; } = true;
    public ObservableCollection<EnemyEffect> Effects { get; init; } = [];
}

public sealed class EnemyEffect : ContentObject
{
    public string Kind { get; set; } = "damage";
    public string EffectKey { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? BaseValue { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? Coefficient { get; set; }
    public decimal Amount { get; set; }
    public int DurationMilliseconds { get; set; }
    public int TickIntervalMilliseconds { get; set; }
}

public sealed class EnemyPhase : ContentRecord
{
    public decimal StartsAtHealthPercent { get; set; } = 100;
    public string Notes { get; set; } = "";
}

public sealed class EnemyMechanic : ContentRecord
{
    public string Trigger { get; set; } = "Encounter start";
    public decimal Threshold { get; set; }
    public string PhaseId { get; set; } = "";
    public bool Once { get; set; } = true;
    public ObservableCollection<EnemyCondition> Conditions { get; init; } = [];
    public ObservableCollection<EnemyAction> Actions { get; init; } = [];
}

public sealed record EnemyMechanicReference(string Name, string Trigger, string Description);

public sealed class EnemyCondition : ContentObject
{
    public string Field { get; set; } = "Player count";
    public string Comparison { get; set; } = "At least";
    public string Value { get; set; } = "";
}

public sealed class EnemyAction : ContentObject
{
    public string Kind { get; set; } = "Cast ability";
    public string AbilityId { get; set; } = "";
    public string PhaseId { get; set; } = "";
    public string TargetKey { get; set; } = "";
    public decimal Amount { get; set; }
    public int DurationMilliseconds { get; set; }
}

public sealed class EnemyLoot : ContentObject
{
    public const string GroupRoll = "groupRoll";
    public const string Everyone = "everyone";

    public string ItemId { get; set; } = "";
    public string Distribution { get; set; } = GroupRoll;
    public string? RequiredQuestId { get; set; }
    public decimal ChancePercent { get; set; } = 100;
    public int MinimumQuantity { get; set; } = 1;
    public int MaximumQuantity { get; set; } = 1;
}
