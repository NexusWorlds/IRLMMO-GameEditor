using System.Text.Json.Serialization;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Core.Combat;

public sealed record CombatRewardRankProfile(decimal ExperienceMultiplier, decimal GoldMultiplier, decimal LootMultiplier);

public sealed record CombatExperienceDifficultyProfile(string Code, int LevelDifference, decimal Multiplier);

public sealed record CombatContributionEvaluation(
    decimal Damage, decimal Healing, decimal Protection, decimal Support,
    decimal PetDamage, decimal PetHealing, decimal PetProtection, decimal PetSupport,
    decimal WeightedScore, decimal TeamShare, decimal ParticipationRatio, int ParticipationSeconds,
    bool RewardEligible, string EligibilityCode, decimal RewardMultiplier, decimal MentorProgressionMultiplier);

public static class CombatRewardPolicy
{
    public const string StarterLootItemDefinitionId = "creature_essence";
    public const string GoldCurrencyType = "gold";
    public static long MinimumBaseGold => (long)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_gold_floor", 3L);
    public static long FlatBaseGold => (long)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_gold_base", 4L);
    public static long GoldPerEncounterLevel => (long)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_gold_per_level", 2L);

    public const int TooEasyMaximumLevelDifference = -6;
    public const int EasyMaximumLevelDifference = -2;
    public const int BalancedMaximumLevelDifference = 1;
    public const int ToughMaximumLevelDifference = 4;
    public static decimal TooEasyExperienceMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_xp_too_easy", 0m);
    public static decimal EasyExperienceMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_xp_easy", 0.50m);
    public static decimal BalancedExperienceMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_xp_balanced", 1m);
    public static decimal ToughExperienceMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_xp_tough", 1.50m);
    public static decimal ImpossibleExperienceMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("combat_xp_impossible", 2m);

    public static long BaseClassExperienceForEncounterLevel(int encounterLevel) =>
        ProgressionPolicy.CombatClassExperienceBase;

    public static int BaseLootQuantityForEncounterLevel(int encounterLevel) =>
        Math.Clamp(1 + Math.Max(0, encounterLevel - 1) / 10, 1, 5);

    public static long BaseGoldForEncounterLevel(int encounterLevel) =>
        Math.Max(MinimumBaseGold, FlatBaseGold + Math.Max(1, encounterLevel) * GoldPerEncounterLevel);

    public static long ClassExperienceForEncounterLevel(int encounterLevel) => BaseClassExperienceForEncounterLevel(encounterLevel);
    public static int LootQuantityForEncounterLevel(int encounterLevel) => BaseLootQuantityForEncounterLevel(encounterLevel);

    public static CombatRewardRankProfile RankProfile(string? rank) => (rank ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "elite" => new(1.35m, 1.45m, 1.5m),
        "rare" => new(1.55m, 1.7m, 1.75m),
        "rare_elite" or "rare elite" => new(1.9m, 2.1m, 2.25m),
        "champion" => new(2.5m, 3m, 3m),
        "world_boss" or "world boss" => new(4m, 5m, 5m),
        _ => new(1m, 1m, 1m)
    };

    public static decimal WeightedContribution(decimal damage, decimal healing, decimal protection, decimal support) =>
        Math.Max(0m, damage) + Math.Max(0m, healing) * 1.10m + Math.Max(0m, protection) * 0.85m + Math.Max(0m, support);

    public static CombatContributionEvaluation EvaluateContribution(
        decimal damage, decimal healing, decimal protection, decimal support,
        decimal petDamage, decimal petHealing, decimal petProtection, decimal petSupport,
        decimal teamWeightedScore, int teamCharacterCount, DateTimeOffset joinedAt,
        DateTimeOffset startedAt, DateTimeOffset closedAt, int actualLevel, int effectiveLevel, string participantState)
    {
        var score = WeightedContribution(damage, healing, protection, support)
            + WeightedContribution(petDamage, petHealing, petProtection, petSupport);
        var teamScore = Math.Max(0m, teamWeightedScore);
        var share = teamScore > 0m ? Math.Clamp(score / teamScore, 0m, 1m) : (teamCharacterCount == 1 ? 1m : 0m);
        var fullDuration = Math.Max(1d, (closedAt - startedAt).TotalSeconds);
        var effectiveJoinedAt = joinedAt < startedAt ? startedAt : joinedAt;
        var participated = Math.Clamp((closedAt - effectiveJoinedAt).TotalSeconds, 0d, fullDuration);
        var participationRatio = (decimal)Math.Clamp(participated / fullDuration, 0d, 1d);
        var participationSeconds = (int)Math.Floor(participated);
        var excludedState = participantState is "retreated" or "withdrawn";
        var meaningful = teamCharacterCount <= 1 || score > 0m;
        var enoughTime = teamCharacterCount <= 1 || participationRatio >= 0.15m || participationSeconds >= 8;
        var enoughShare = teamCharacterCount <= 1 || share >= 0.03m;
        var eligible = !excludedState && meaningful && enoughTime && enoughShare;
        var eligibilityCode = excludedState ? "left_encounter"
            : !meaningful ? "no_meaningful_contribution"
            : !enoughTime ? "participation_too_brief"
            : !enoughShare ? "contribution_below_threshold"
            : participantState is "downed" or "incapacitated" ? "downed_contribution_counted"
            : "eligible";

        var equalShare = 1m / Math.Max(1, teamCharacterCount);
        var relativeShare = equalShare > 0m ? share / equalShare : 1m;
        var contributionMultiplier = Math.Clamp(0.75m + 0.25m * (decimal)Math.Sqrt((double)Math.Max(0m, relativeShare)), 0.65m, 1.25m);
        var participationMultiplier = Math.Clamp(0.65m + 0.35m * participationRatio, 0.75m, 1m);
        var rewardMultiplier = eligible ? contributionMultiplier * participationMultiplier : 0m;
        var mentorMultiplier = actualLevel > effectiveLevel
            ? Math.Clamp((decimal)Math.Max(1, effectiveLevel) / Math.Max(1, actualLevel), 0.25m, 1m)
            : 1m;

        return new CombatContributionEvaluation(
            damage, healing, protection, support, petDamage, petHealing, petProtection, petSupport,
            decimal.Round(score, 2), decimal.Round(share, 4), decimal.Round(participationRatio, 4), participationSeconds,
            eligible, eligibilityCode, decimal.Round(rewardMultiplier, 4), decimal.Round(mentorMultiplier, 4));
    }

    public static CombatExperienceDifficultyProfile ExperienceDifficulty(
        int encounterLevel,
        int participantEffectiveClassLevel)
    {
        var normalizedEncounterLevel = Math.Max(1, encounterLevel);
        var normalizedParticipantLevel = Math.Max(1, participantEffectiveClassLevel);
        var levelDifference = normalizedEncounterLevel - normalizedParticipantLevel;

        return levelDifference switch
        {
            <= TooEasyMaximumLevelDifference => new("too_easy", levelDifference, TooEasyExperienceMultiplier),
            <= EasyMaximumLevelDifference => new("easy", levelDifference, EasyExperienceMultiplier),
            <= BalancedMaximumLevelDifference => new("balanced", levelDifference, BalancedExperienceMultiplier),
            <= ToughMaximumLevelDifference => new("tough", levelDifference, ToughExperienceMultiplier),
            _ => new("impossible", levelDifference, ImpossibleExperienceMultiplier)
        };
    }

    public static long ScaleClassExperience(
        int encounterLevel,
        int participantEffectiveClassLevel,
        string rank,
        CombatContributionEvaluation evaluation)
    {
        if (!evaluation.RewardEligible)
        {
            return 0;
        }

        var difficulty = ExperienceDifficulty(encounterLevel, participantEffectiveClassLevel);
        if (difficulty.Multiplier <= 0m)
        {
            return 0;
        }

        var amount = ProgressionPolicy.CombatClassExperienceBase
            * difficulty.Multiplier
            * RankProfile(rank).ExperienceMultiplier
            * evaluation.RewardMultiplier
            * evaluation.MentorProgressionMultiplier;
        return Math.Max(1L, (long)Math.Round(amount, MidpointRounding.AwayFromZero));
    }

    // Retained for isolated historical callers. Production combat always supplies the
    // participant's Server-captured effective class level to the overload above.
    public static long ScaleClassExperience(
        int encounterLevel,
        string rank,
        CombatContributionEvaluation evaluation) =>
        ScaleClassExperience(encounterLevel, encounterLevel, rank, evaluation);

    public static long ScaleGold(int encounterLevel, string rank, CombatContributionEvaluation evaluation)
    {
        if (!evaluation.RewardEligible) return 0;
        var mentorCurrencyMultiplier = (decimal)Math.Sqrt((double)evaluation.MentorProgressionMultiplier);
        var amount = BaseGoldForEncounterLevel(encounterLevel)
            * RankProfile(rank).GoldMultiplier * evaluation.RewardMultiplier * mentorCurrencyMultiplier;
        return Math.Max(1L, (long)Math.Round(amount, MidpointRounding.AwayFromZero));
    }

    public static int ScaleLootQuantity(int encounterLevel, string rank, CombatContributionEvaluation evaluation)
    {
        if (!evaluation.RewardEligible) return 0;
        var amount = BaseLootQuantityForEncounterLevel(encounterLevel)
            * RankProfile(rank).LootMultiplier * Math.Clamp(evaluation.RewardMultiplier, 0.75m, 1.15m);
        return Math.Clamp((int)Math.Round(amount, MidpointRounding.AwayFromZero), 1, 25);
    }
}

public static class CombatCraftingMaterialRewardPolicy
{
    // Existing creature_definitions.reward_profile_id is the authored per-creature
    // selector. Keep these profiles general to combat crafting-material salvage;
    // Tailoring consumes the results but does not own the reward system.
    public const string HumanoidClothHeavyProfileId = "humanoid_cloth_heavy";
    public const string HumanoidClothStandardProfileId = "humanoid_cloth_standard";
    public const string HumanoidClothRobedProfileId = "humanoid_cloth_robed";
    public const string HumanoidClothTextileHeavyProfileId = "humanoid_cloth_textile_heavy";

    public const int HeavyClothChanceBasisPoints = 2_000;
    public const int StandardClothChanceBasisPoints = 3_500;
    public const int RobedClothChanceBasisPoints = 5_500;
    public const int TextileHeavyClothChanceBasisPoints = 7_500;

    public static IReadOnlyList<string> SupportedItemDefinitionIds { get; } =
    [
        RecipeCatalog.LinenClothItemDefinitionId,
        TailoringContentCatalog.WoolClothItemDefinitionId,
        TailoringContentCatalog.SilkClothItemDefinitionId,
        TailoringContentCatalog.GossamerClothItemDefinitionId,
        TailoringContentCatalog.BrocadeClothItemDefinitionId
    ];

    public static IReadOnlyList<ResourceYieldDefinition> ResolveYieldDefinitions(
        string? rewardProfileId,
        int creatureLevel)
    {
        var chanceBasisPoints = (rewardProfileId ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            HumanoidClothHeavyProfileId => HeavyClothChanceBasisPoints,
            HumanoidClothStandardProfileId => StandardClothChanceBasisPoints,
            HumanoidClothRobedProfileId => RobedClothChanceBasisPoints,
            HumanoidClothTextileHeavyProfileId => TextileHeavyClothChanceBasisPoints,
            _ => 0
        };

        if (chanceBasisPoints <= 0)
        {
            return Array.Empty<ResourceYieldDefinition>();
        }

        return
        [
            new ResourceYieldDefinition(
                ResolveClothItemDefinitionId(creatureLevel),
                MinimumQuantity: 1,
                MaximumQuantity: 1,
                ChanceBasisPoints: chanceBasisPoints,
                MinimumProfessionLevel: 1)
        ];
    }

    public static string ResolveClothItemDefinitionId(int creatureLevel) => Math.Max(1, creatureLevel) switch
    {
        <= 10 => RecipeCatalog.LinenClothItemDefinitionId,
        <= 20 => TailoringContentCatalog.WoolClothItemDefinitionId,
        <= 30 => TailoringContentCatalog.SilkClothItemDefinitionId,
        <= 40 => TailoringContentCatalog.GossamerClothItemDefinitionId,
        _ => TailoringContentCatalog.BrocadeClothItemDefinitionId
    };
}

public sealed record CombatRewardItemSnapshot(
    string ItemDefinitionId, string DisplayName, string IconKey, string Rarity, int Quantity, bool SentToMail = false);

public sealed record CombatContributionSnapshot(
    decimal Damage, decimal Healing, decimal Protection, decimal Support,
    decimal PetDamage, decimal PetHealing, decimal PetProtection, decimal PetSupport,
    decimal WeightedScore, decimal TeamShare, decimal ParticipationRatio, int ParticipationSeconds);

public sealed record CombatObjectiveProgressSnapshot(
    string ObjectiveDefinitionKey, string Title, string Status, int ProgressCurrent, int ProgressRequired, bool JustCompleted);

public sealed record CombatParticipantRewardSnapshot(
    Guid CharacterId, string CharacterName, string ClassId, bool RewardEligible, string EligibilityCode,
    string ParticipantState, bool WasDownedAtVictory, long ClassExperienceAwarded, long ClassExperienceAfter,
    int PreviousLevel, int NewLevel, int ProgressionPointsAwarded, int UnspentProgressionPoints,
    long GoldAwarded, long GoldBalanceAfter, CombatContributionSnapshot Contribution,
    IReadOnlyList<CombatObjectiveProgressSnapshot> ObjectiveUpdates, IReadOnlyList<CombatRewardItemSnapshot> Loot,
    IReadOnlyList<CombatRewardItemSnapshot>? SkinningLoot = null,
    ProfessionProgressionAwardSnapshot? SkinningProgression = null,
    ProfessionEligibilityOutcome? SkinningEligibility = null,
    long BonusExperienceAwarded = 0);

public sealed record CombatOutcomeSnapshot(
    string Status, string ResultCode, string CreatureRank, string RewardProfileId,
    int EligibleParticipantCount, decimal TeamContributionScore, IReadOnlyList<CombatParticipantRewardSnapshot> ParticipantRewards,
    IReadOnlyList<RaidHonor>? RaidHonors = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<EnemyLootRollOutcome>? DungeonLootRolls = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<GroupLootOffer>? GroupLootOffers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BossName = null)
{
    public static CombatOutcomeSnapshot Empty(string status, string resultCode) =>
        new(status, resultCode, string.Empty, string.Empty, 0, 0m, Array.Empty<CombatParticipantRewardSnapshot>());
}
