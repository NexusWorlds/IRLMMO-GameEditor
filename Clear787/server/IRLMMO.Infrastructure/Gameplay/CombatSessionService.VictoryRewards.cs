using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Party;
using IRLMMO.Core.Progression;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Dungeons;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class CombatSessionService
{
    private async Task<CombatOutcomeSnapshot> GrantVictoryRewardsAsync(
        CombatSessionEntity session, IReadOnlyList<CombatParticipantEntity> participants, int encounterLevel,
        DateTimeOffset now, CancellationToken cancellationToken, int? adventureLevel=null,
        Func<CombatParticipantEntity[],Task<AuthoredLoot>>? adventureDrops=null,decimal authoredDifficulty=1m)
    {
        var characters = participants
            .Where(item => item.Team == "players" && item.ParticipantKind == "character" && item.CharacterId.HasValue)
            .GroupBy(item => item.CharacterId!.Value).Select(group => group.First()).ToList();
        if (characters.Count == 0) return CombatOutcomeSnapshot.Empty(CombatSessionStatus.Victory, session.ResultCode);

        var enemySpawnId = participants.FirstOrDefault(item => item.Team == "enemies" && item.CreatureSpawnId.HasValue)?.CreatureSpawnId;
        var enemyContext = enemySpawnId.HasValue
            ? await (
                from spawn in db.CreatureSpawns.AsNoTracking()
                join definition in db.CreatureDefinitions.AsNoTracking() on spawn.CreatureDefinitionId equals definition.Id
                where spawn.Id == enemySpawnId.Value
                select definition)
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        var ritualDropSource = enemySpawnId is Guid ritualSpawn
            ? await ReadProceduralRitualDropSourceAsync(session.EncounterId, ritualSpawn, cancellationToken) : null;
        var enemySpawnIds = participants.Where(item => item.Team == "enemies" && item.CreatureSpawnId.HasValue)
            .Select(item => item.CreatureSpawnId!.Value).Distinct().ToList();
        var defeatedCreatureIds = enemySpawnIds.Count == 0 || !WorldObjectiveCatalog.StarterDefinitions.Any(q => q.TargetKind == "defeatEnemy")
            ? Array.Empty<string>()
            : await db.CreatureSpawns.AsNoTracking().Where(spawn => enemySpawnIds.Contains(spawn.Id))
                .Select(spawn => spawn.CreatureDefinitionId).ToArrayAsync(cancellationToken);
        var worldEventContext = enemySpawnIds.Count == 0 ? null : await (
            from binding in db.WorldEventCreatureBindings.AsNoTracking()
            join instance in db.WorldEventInstances.AsNoTracking() on binding.WorldEventInstanceId equals instance.Id
            where enemySpawnIds.Contains(binding.CreatureSpawnId)
            select new { binding.PhaseNumber, instance.EventDefinitionId })
            .FirstOrDefaultAsync(cancellationToken);
        var worldEventPhase = worldEventContext?.PhaseNumber ?? 0;
        var worldEventEnemyMultiplier = worldEventPhase == 2 ? Math.Max(1, enemySpawnIds.Count) : 1;
        var isWorldEventCombat = worldEventPhase > 0;
        var suppressRepeatingReassemblyCombatRewards = false;
        if (worldEventContext is not null)
        {
            var phaseDefinition = MinorWorldEventCatalog.Resolve(worldEventContext.EventDefinitionId).Phase(worldEventPhase);
            if (phaseDefinition.ReassemblyRepeatsWhileAnyAlive)
            {
                var enemySeeds = await db.CreatureSpawns.AsNoTracking()
                    .Where(item => enemySpawnIds.Contains(item.Id))
                    .Select(item => item.Seed)
                    .ToListAsync(cancellationToken);
                suppressRepeatingReassemblyCombatRewards = enemySeeds.Count > 0
                    && enemySeeds.All(seed => seed.Contains(
                        MinorWorldEventPolicy.ReassembledCreatureSeedMarker,
                        StringComparison.Ordinal));
            }
        }

        var creatureRank = enemyContext?.Rank?.Trim().ToLowerInvariant() ?? "standard";
        var rewardProfileId = enemyContext?.RewardProfileId?.Trim().ToLowerInvariant() ?? "standard_creature";
        var worldEventRewardTuning = MinorWorldEventCombatTuningPolicy.Resolve(enemyContext?.Id);
        // Ordinary world creatures still use their authored world level so a high-level player
        // cannot inflate low-level rewards. Slime Bloom is different by design: combat now locks
        // to the initiating encounter level, so its combat reward level must match that actual
        // Server-authoritative enemy level rather than the inherited green-slime authored level.
        var rewardCreatureLevel = isWorldEventCombat
            ? Math.Max(1, participants.Where(item => item.Team == "enemies").Select(item => item.EffectiveLevel).DefaultIfEmpty(encounterLevel).Max())
            : Math.Max(1, adventureLevel ?? enemyContext?.Level ?? encounterLevel);

        var petsByOwner = participants
            .Where(item => item.Team == "players" && item.ParticipantKind == "class_pet" && item.OwnerParticipantId.HasValue)
            .GroupBy(item => item.OwnerParticipantId!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());
        decimal WeightedFor(CombatParticipantEntity item) => CombatRewardPolicy.WeightedContribution(
            item.ContributionDamage, item.ContributionHealing, item.ContributionProtection, item.ContributionSupport);
        var teamContribution = characters.Sum(character =>
            WeightedFor(character) + (petsByOwner.TryGetValue(character.Id, out var pets) ? pets.Sum(WeightedFor) : 0m));

        var evaluations = new Dictionary<Guid, CombatContributionEvaluation>();
        foreach (var participant in characters)
        {
            IReadOnlyList<CombatParticipantEntity> pets = petsByOwner.TryGetValue(participant.Id, out var ownedPets)
                ? ownedPets
                : Array.Empty<CombatParticipantEntity>();
            evaluations[participant.Id] = CombatRewardPolicy.EvaluateContribution(
                participant.ContributionDamage, participant.ContributionHealing, participant.ContributionProtection, participant.ContributionSupport,
                pets.Sum(item => item.ContributionDamage), pets.Sum(item => item.ContributionHealing),
                pets.Sum(item => item.ContributionProtection), pets.Sum(item => item.ContributionSupport),
                teamContribution, characters.Count, participant.JoinedAt, session.StartedAt, now,
                participant.ActualLevel, participant.EffectiveLevel, participant.State);
        }

        var authoredLoot = suppressRepeatingReassemblyCombatRewards ? AuthoredLoot.Empty
            : adventureDrops!=null ? await adventureDrops(characters.Where(row=>evaluations[row.Id].RewardEligible).ToArray())
            : await PrepareWorldEnemyLootAsync(session, enemySpawnIds,
                characters.Where(row => evaluations[row.Id].RewardEligible), cancellationToken);

        var lootDefinition = await db.ItemDefinitions.FirstOrDefaultAsync(
            item => item.Id == CombatRewardPolicy.StarterLootItemDefinitionId && item.IsEnabled, cancellationToken);
        var boneFragmentDefinition = await db.ItemDefinitions.FirstOrDefaultAsync(
            item => item.Id == BlacksmithingContentCatalog.BoneFragmentItemDefinitionId && item.IsEnabled, cancellationToken);
        var combatCraftingMaterialDefinitions = await db.ItemDefinitions.AsNoTracking()
            .Where(item => CombatCraftingMaterialRewardPolicy.SupportedItemDefinitionIds.Contains(item.Id) && item.IsEnabled)
            .ToDictionaryAsync(item => item.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var necromancerRemainsDefinition = await db.ItemDefinitions.FirstOrDefaultAsync(
            item => item.Id == NecromancerUnlockContentPolicy.RitualRemainsItemDefinitionId && item.IsEnabled,
            cancellationToken);
        var thresholds = await db.ProgressionLevelThresholds.AsNoTracking().OrderBy(item => item.Level).ToListAsync(cancellationToken);
        var rewards = new List<CombatParticipantRewardSnapshot>(characters.Count);
        var worldBuffs = await WorldBuffStore.SnapshotAsync(db, cancellationToken);

        foreach (var participant in characters)
        {
            var characterId = participant.CharacterId!.Value;
            var evaluation = evaluations[participant.Id];
            var character = await db.Characters.FirstOrDefaultAsync(item => item.Id == characterId, cancellationToken);
            if (character is null) continue;
            var classId = CombatDefinitionCatalog.NormalizeClassId(participant.ClassId);
            var characterClass = await db.CharacterClasses.FirstOrDefaultAsync(
                item => item.CharacterId == characterId && item.ClassId == classId, cancellationToken);
            if (characterClass is null)
            {
                throw new InvalidOperationException(
                    $"The captured combat class progression row is missing for character {characterId:D} and class {classId}.");
            }

            var previousLevel = characterClass.Level;
            var progressionPointsAwarded = 0;
            var combatRewardEligible = evaluation.RewardEligible && !suppressRepeatingReassemblyCombatRewards;
            var rewardEligibilityCode = suppressRepeatingReassemblyCombatRewards
                ? "world_event_reassembly_no_repeat_rewards"
                : evaluation.EligibilityCode;
            var baseExperienceAward = combatRewardEligible
                ? MinorWorldEventCombatTuningPolicy.ScaleLongReward(
                    checked(CombatRewardPolicy.ScaleClassExperience(
                        rewardCreatureLevel,
                        participant.EffectiveLevel,
                        creatureRank,
                        evaluation) * worldEventEnemyMultiplier),
                    worldEventRewardTuning.ExperienceRewardMultiplier)
                : 0L;
            if(adventureLevel.HasValue)
                baseExperienceAward=IRLMMO.Core.Dungeons.EncounterPrize.Scale(baseExperienceAward,authoredDifficulty);
            var characterExperiencePerk = await guildProgression.ResolveCharacterExperienceAsync(characterId, cancellationToken);
            var experienceAward = GuildProgressionPolicy.ApplyCharacterExperienceBonus(
                baseExperienceAward,
                characterExperiencePerk.ValueBasisPoints);
            experienceAward = worldBuffs.ApplyExperience(experienceAward, WorldExperienceSource.EnemyKill);
            if (baseExperienceAward > 0)
            {
                await guildProgression.StageExperienceContributionAsync(
                    characterId,
                    baseExperienceAward,
                    "combat_session",
                    session.Id.ToString("D"),
                    session.Id,
                    now,
                    cancellationToken);
            }
            experienceAward=IRLMMO.Core.Dungeons.EncounterPrize.Personal(experienceAward,previousLevel,ProgressionPolicy.MaximumLevel);
            if (experienceAward > 0)
            {
                var progression = ProgressionCalculator.ApplyExperience(
                    characterClass.Level,
                    characterClass.Experience,
                    experienceAward,
                    thresholds,
                    ProgressionPolicy.MaximumLevel);
                characterClass.Level = progression.NewLevel;
                characterClass.Experience = progression.NewExperience;
                progressionPointsAwarded = progression.ProgressionPointsAwarded;
                characterClass.UnspentProgressionPoints = checked(characterClass.UnspentProgressionPoints + progression.ProgressionPointsAwarded);
                await classAbilityReconciliationService.ReconcileAsync(characterClass, cancellationToken);
                characterClass.LastPlayedAt = now;
                if (string.Equals(character.CurrentClassId, classId, StringComparison.OrdinalIgnoreCase))
                {
                    character.LevelSummary = JsonSerializer.Serialize(new
                    {
                        currentClassId = characterClass.ClassId, level = characterClass.Level,
                        experience = characterClass.Experience, unspentProgressionPoints = characterClass.UnspentProgressionPoints
                    }, JsonOptions);
                    character.UpdatedAt = now;
                }
            }

            var baseGoldAward = combatRewardEligible
                ? MinorWorldEventCombatTuningPolicy.ScaleLongReward(
                    checked(CombatRewardPolicy.ScaleGold(rewardCreatureLevel, creatureRank, evaluation) * worldEventEnemyMultiplier),
                    worldEventRewardTuning.GoldRewardMultiplier)
                : 0L;
            var goldPerk = await guildProgression.ResolveGoldEarnedAsync(characterId, cancellationToken);
            var goldAwarded = GuildProgressionPolicy.ApplyPositiveBonus(baseGoldAward, goldPerk.ValueBasisPoints);
            long goldBalanceAfter;
            if (goldAwarded > 0)
            {
                var goldMutation = await goldTransactionAuthority.CreditAsync(
                    characterId,
                    goldAwarded,
                    "combat_session",
                    session.Id.ToString("D"),
                    session.Id,
                    new
                    {
                        encounterLevel, creatureLevel = rewardCreatureLevel, creatureRank, rewardProfileId, evaluation.TeamShare, evaluation.ParticipationRatio,
                        baseGoldAward, guildPerkKey = goldPerk.PerkKey, guildPerkBasisPoints = goldPerk.ValueBasisPoints
                    },
                    now,
                    cancellationToken);
                if (!goldMutation.Success)
                {
                    throw new InvalidOperationException($"Combat Gold could not be credited safely: {goldMutation.ResultCode}.");
                }
                goldBalanceAfter = goldMutation.BalanceAfter;
            }
            else
            {
                goldBalanceAfter = await db.CharacterCurrencyBalances.AsNoTracking()
                    .Where(item => item.CharacterId == characterId
                        && item.CurrencyType == CombatRewardPolicy.GoldCurrencyType)
                    .Select(item => (long?)item.Balance)
                    .SingleOrDefaultAsync(cancellationToken) ?? 0L;
            }

            var delivery = new CombatLootDelivery(db, inventoryItemMutationAuthority, session.Id, character, now);
            await authoredLoot.DeliverAsync(characterId, delivery, cancellationToken);
            if (combatRewardEligible && isWorldEventCombat && TavernQuestPolicy.IngredientFor(enemyContext?.Id) is { } ingredient)
                await GrantTavernIngredientAsync(session, characterId, ingredient, delivery, cancellationToken);
            var baseLootQuantity = CombatRewardPolicy.ScaleLootQuantity(rewardCreatureLevel, creatureRank, evaluation);
            if (!combatRewardEligible)
            {
                baseLootQuantity = 0;
            }
            var lootQuantity = !combatRewardEligible
                ? 0
                : isWorldEventCombat
                    ? MinorWorldEventCombatTuningPolicy.ScaleLootReward(
                        baseLootQuantity, worldEventRewardTuning.LootRewardMultiplier, worldEventEnemyMultiplier)
                    : baseLootQuantity;
            if (lootDefinition is not null && lootQuantity > 0)
            {
                await delivery.GrantAsync(lootDefinition, lootQuantity, cancellationToken);
            }

            // Phase 10.7 ordinary crafting support drop. This is deliberately an
            // economy material, not a quest proof. It uses the existing combat
            // reward + inventory mutation authority and a deterministic per-
            // participant roll. Signature Graveiron elite/boss reagents are not
            // wired here; their future encounter sources remain explicitly deferred.
            if (boneFragmentDefinition is not null && lootQuantity > 0)
            {
                var boneRollBasisPoints = (int)(CombatResolutionPolicy.DeterministicUnit(
                    session.Id,
                    session.SimulationTick,
                    $"blacksmithing-bone-fragment:{characterId:N}") * 10_000m);
                if (boneRollBasisPoints < BlacksmithingContentCatalog.BoneFragmentChanceBasisPoints)
                {
                    await delivery.GrantAsync(boneFragmentDefinition, 1, cancellationToken);
                }
            }

            // Phase 10.9 general authored combat crafting-material salvage. The
            // creature's existing reward_profile_id selects the material profile;
            // ResourceYieldPolicy owns deterministic chance/quantity resolution.
            // Humanoid-like enemies therefore salvage woven Cloth through combat,
            // never through Skinning, and future creature content can extend the
            // same authority without adding Tailoring-specific reward services.
            if (lootQuantity > 0)
            {
                var authoredMaterialYields = ResourceYieldPolicy.Resolve(
                    CombatCraftingMaterialRewardPolicy.ResolveYieldDefinitions(rewardProfileId, rewardCreatureLevel),
                    $"combat-crafting-material:{session.Id:D}:{characterId:N}");
                foreach (var materialYield in authoredMaterialYields)
                {
                    if (!combatCraftingMaterialDefinitions.TryGetValue(materialYield.ItemDefinitionId, out var materialDefinition))
                    {
                        throw new InvalidOperationException(
                            $"Combat crafting-material reward '{materialYield.ItemDefinitionId}' is unavailable.");
                    }

                    await delivery.GrantAsync(materialDefinition, materialYield.Quantity, cancellationToken);
                }
            }

            var skinningRewardItems = new List<ResourceRewardItemSnapshot>();
            ProfessionEligibilityOutcome? skinningEligibility = null;
            ProfessionProgressionAwardSnapshot? skinningProgression = null;
            if (combatRewardEligible && enemyContext is { IsSkinnable: true })
            {
                skinningEligibility = await professionProgressionAuthority.EvaluateSkinningEligibilityAsync(
                    characterId,
                    enemyContext,
                    cancellationToken);
                if (skinningEligibility.Allowed)
                {
                    var skinningYieldLevel = skinningEligibility.ProfessionLevel
                        ?? (skinningEligibility.IsQuestException
                            ? Math.Max(1, enemyContext.SkinningRequiredLevel)
                            : 0);
                    var skinningYieldResolution = ResourceYieldPolicy.ResolveForProfession(
                        enemyContext.SkinningYieldProfileJson,
                        string.Empty,
                        0,
                        skinningYieldLevel,
                        Math.Max(1, enemyContext.SkinningRequiredLevel),
                        $"combat-skinning|{session.Id:D}|{characterId:D}|{enemyContext.Id}");
                    var skinningYields = skinningYieldResolution.Yields;
                    var skinningDefinitionIds = skinningYields
                        .Select(item => item.ItemDefinitionId)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    var skinningDefinitions = await db.ItemDefinitions
                        .AsNoTracking()
                        .Where(item => skinningDefinitionIds.Contains(item.Id) && item.IsEnabled)
                        .ToDictionaryAsync(item => item.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
                    if (skinningDefinitions.Count != skinningDefinitionIds.Count)
                    {
                        throw new InvalidOperationException("A configured Skinning reward item is unavailable.");
                    }

                    foreach (var skinningYield in skinningYields)
                    {
                        var skinningDefinition = skinningDefinitions[skinningYield.ItemDefinitionId];
                        skinningRewardItems.Add(await delivery.GrantAsync(
                            skinningDefinition, skinningYield.Quantity, cancellationToken, skinning: true));
                    }

                    if (skinningRewardItems.Count > 0)
                    {
                        var gatheringExperiencePerk = await guildProgression.ResolveGatheringExperienceAsync(
                            characterId,
                            cancellationToken);
                        skinningProgression = await professionProgressionAuthority.AwardExperienceAsync(
                            characterId,
                            ProfessionCatalog.Skinning,
                            enemyContext.SkinningExperienceReward,
                            skinningYieldResolution.EffectiveProfessionLevel,
                            now,
                            cancellationToken,
                            gatheringExperiencePerk.ValueBasisPoints,
                            worldSource: WorldExperienceSource.Gathering,
                            worldBuffs: worldBuffs);
                    }
                }
            }

            await GrantObjectiveTransientVictoryRewardAsync(
                characterId,
                enemySpawnId,
                delivery,
                cancellationToken);

            var objectiveCombatRewardItems = combatRewardEligible
                ? await GrantObjectiveCombatBonusRewardsAsync(
                    characterId,
                    session.Id,
                    delivery,
                    cancellationToken)
                : Array.Empty<ResourceRewardItemSnapshot>();

            if (combatRewardEligible)
            {
                await GrantClassEntryCombatBonusRewardsAsync(
                    characterId,
                    classId,
                    characterClass.Level,
                    session.Id,
                    delivery,
                    cancellationToken);

                await GrantDarkKnightQuestCombatReagentsAsync(
                    characterId,
                    enemyContext,
                    delivery,
                    now,
                    cancellationToken);
            }

            if (combatRewardEligible
                && necromancerRemainsDefinition is not null
                && await ShouldGrantNecromancerRemainsAsync(
                    participant,
                    evaluation,
                    characters,
                    evaluations,
                    characterId,
                    cancellationToken))
            {
                await delivery.GrantAsync(necromancerRemainsDefinition, 1, cancellationToken);
            }

            if (combatRewardEligible && ritualDropSource is not null)
                await GrantRitualLootAsync(session.EncounterId, characterId, [ritualDropSource], delivery, cancellationToken);
            delivery.StageOverflow();
            var loot = delivery.Loot;
            var skinningLoot = delivery.SkinningLoot;
            IReadOnlyList<ObjectiveProgressUpdateSnapshot> objectiveUpdates = combatRewardEligible
                ? await objectiveProgressService.ApplyCombatVictoryAsync(
                    characterId,
                    skinningRewardItems.Concat(objectiveCombatRewardItems).ToArray(),
                    now,
                    cancellationToken, defeatedCreatureIds)
                : Array.Empty<ObjectiveProgressUpdateSnapshot>();
            var allObjectiveUpdates = objectiveUpdates.ToList();
            if (combatRewardEligible)
            {
                allObjectiveUpdates.AddRange(await ApplyDarkKnightTrialCombatProgressAsync(
                    characterId,
                    enemySpawnId,
                    enemyContext,
                    now,
                    cancellationToken));
            }
            var objectiveSnapshots = allObjectiveUpdates.Select(update =>
            {
                WorldObjectiveCatalog.TryGet(update.ObjectiveDefinitionKey, out var definition);
                return new CombatObjectiveProgressSnapshot(
                    update.ObjectiveDefinitionKey, definition?.Title ?? update.ObjectiveDefinitionKey, update.Status,
                    update.ProgressCurrent, update.ProgressRequired, update.JustCompleted);
            }).ToList();

            var contribution = new CombatContributionSnapshot(
                evaluation.Damage, evaluation.Healing, evaluation.Protection, evaluation.Support,
                evaluation.PetDamage, evaluation.PetHealing, evaluation.PetProtection, evaluation.PetSupport,
                evaluation.WeightedScore, evaluation.TeamShare, evaluation.ParticipationRatio, evaluation.ParticipationSeconds);
            var reward = new CombatParticipantRewardSnapshot(
                characterId, character.Name, classId, combatRewardEligible, rewardEligibilityCode, participant.State,
                participant.State is CombatParticipantState.Downed or CombatParticipantState.Incapacitated,
                experienceAward, characterClass.Experience, previousLevel, characterClass.Level, progressionPointsAwarded,
                characterClass.UnspentProgressionPoints,
                goldAwarded,
                goldBalanceAfter,
                contribution,
                objectiveSnapshots,
                loot,
                skinningLoot,
                skinningProgression,
                skinningEligibility,
                BonusExperienceAwarded: experienceAward>0?ExperienceBreakdown.Bonus(experienceAward, baseExperienceAward):0);
            rewards.Add(reward);

            if (combatRewardEligible)
            {
                db.GameplayRewardEvents.Add(new GameplayRewardEventEntity
                {
                    Id = Guid.NewGuid(), CharacterId = characterId, SourceType = "combat_session",
                    SourceId = session.Id.ToString("D"), ClientActionId = session.Id,
                    ItemDefinitionId = loot.FirstOrDefault()?.ItemDefinitionId
                        ?? skinningLoot.FirstOrDefault()?.ItemDefinitionId
                        ?? CombatRewardPolicy.StarterLootItemDefinitionId,
                    ItemQuantity = loot.Sum(item => item.Quantity) + skinningLoot.Sum(item => item.Quantity),
                    ClassId = classId,
                    ClassExperienceAwarded = experienceAward,
                    ProfessionId = skinningProgression?.ProfessionId,
                    ProfessionExperienceAwarded = skinningProgression?.ExperienceAwarded ?? 0,
                    ResultSnapshot = JsonSerializer.Serialize(reward, JsonOptions), CreatedAt = now
                });
            }
        }

        return new CombatOutcomeSnapshot(
            CombatSessionStatus.Victory, session.ResultCode, creatureRank, rewardProfileId,
            rewards.Count(item => item.RewardEligible), decimal.Round(teamContribution, 2), rewards,
            GroupLootOffers: authoredLoot.GroupOffers);
    }


}
