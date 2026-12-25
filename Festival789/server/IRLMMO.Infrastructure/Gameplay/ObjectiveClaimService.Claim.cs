using System.Data;
using System.Text.Json;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Infrastructure.Crafting;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Housing;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Core.Housing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class ObjectiveClaimService
{
    private async Task<ObjectiveClaimOutcome> ClaimOnceAsync(
        Guid characterId,
        string objectiveDefinitionKey,
        Guid? completedTrainingId,
        CancellationToken cancellationToken,
        VeilkeeperVisit? visit, bool atGiver)
    {
        if (!WorldObjectiveCatalog.TryGet(objectiveDefinitionKey, out var definition))
        {
            throw new KeyNotFoundException("The objective definition is unavailable.");
        }

        var invitation = definition.Key == WorldObjectiveCatalog.FestivalInvitationKey;
        var festival = invitation || definition.TargetKind == "festival_activity";
        if (festival && !atGiver)
            return new ObjectiveClaimOutcome(false, false, "visit_giver", $"Return to {definition.TurnInDisplayName}.", new(), null);
        var now = timeProvider.GetUtcNow();
        var route = festival && !invitation ? FestivalInvitation.Route(definition.Key, now) : null;
        var edition = invitation ? FestivalInvitation.Edition(now) : FestivalJournal.Open(now)?.Edition;
        if (festival && (edition == null || (!invitation && route == null)))
            throw new ObjectiveNotGrantedException("This festival quest has closed.");
        IDbContextTransaction? transaction = null;
        try
        {
            if (db.Database.IsRelational())
            {
                transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            }

            if (definition.Key == VeilkeeperLanternQuest.Key)
                await VeilkeeperVisit.RequireAsync(visit, characterId, now, cancellationToken);

            var objectives = await progressService.LoadObjectivesAsync(characterId, now, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            var objective = objectives.FirstOrDefault(item => string.Equals(
                item.ObjectiveDefinitionKey,
                definition.Key,
                StringComparison.OrdinalIgnoreCase));
            if (objective is null)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                throw new ObjectiveNotGrantedException("The objective has not been granted to this character.");
            }

            if (objective.Status == "claimed")
            {
                var replay = JsonSerializer.Deserialize<ObjectiveClaimRewardSnapshot>(
                    objective.ClaimResultSnapshot, JsonOptions);
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return new ObjectiveClaimOutcome(
                    true,
                    true,
                    "objective_claim_replayed",
                    "The existing objective reward result was returned. Claimed rewards are not regenerated.",
                    objective,
                    replay);
            }

            var training = definition.TargetKind == CombatTraining.TargetKind;
            if (training
                ? completedTrainingId != objective.Id || objective.Status != "active"
                : objective.Status != "completed" || objective.ProgressCurrent < objective.ProgressRequired)
            {
                if (transaction is not null) await transaction.CommitAsync(cancellationToken);
                return new ObjectiveClaimOutcome(false, false, "objective_not_complete",
                    "Complete the objective before claiming its reward.", objective, null);
            }

            var character = db.Database.IsRelational()
                ? await db.Characters.FromSqlInterpolated($$"""
                    SELECT * FROM characters WHERE id = {{characterId}} FOR UPDATE
                    """).SingleOrDefaultAsync(cancellationToken)
                : await db.Characters.FirstOrDefaultAsync(item => item.Id == characterId, cancellationToken);
            if (character is null)
            {
                throw new InvalidOperationException("The objective character was not found.");
            }
            var activeClassId = CharacterClassSwitchPolicy.NormalizeTarget(character.CurrentClassId);
            if (string.IsNullOrWhiteSpace(activeClassId))
            {
                throw new InvalidOperationException("The character does not have a current class.");
            }
            if (!string.IsNullOrWhiteSpace(definition.RequiredClassId)
                && !string.Equals(activeClassId, definition.RequiredClassId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                if (transaction is not null) await transaction.CommitAsync(cancellationToken);
                return new ObjectiveClaimOutcome(
                    false,
                    false,
                    "objective_required_class_inactive",
                    $"Activate {definition.RequiredClassId} before claiming this class quest.",
                    objective,
                    null);
            }

            var (itemPlan, itemPreparationError) = await PrepareClaimItemsAsync(
                characterId, definition, objective, transaction, now, cancellationToken);
            if (itemPreparationError is not null) return itemPreparationError;

            var (professionPlan, professionPreparationError) = await PrepareProfessionRewardsAsync(
                characterId, definition, objective, transaction, now, cancellationToken);
            if (professionPreparationError is not null) return professionPreparationError;

            var characterClass = db.Database.IsRelational()
                ? await db.CharacterClasses.FromSqlInterpolated($$"""
                    SELECT * FROM character_classes
                    WHERE character_id = {{characterId}} AND class_id = {{activeClassId}}
                    FOR UPDATE
                    """).SingleOrDefaultAsync(cancellationToken)
                : await db.CharacterClasses.FirstOrDefaultAsync(
                    item => item.CharacterId == characterId && item.ClassId == activeClassId,
                    cancellationToken);
            if (characterClass is null)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return new ObjectiveClaimOutcome(
                    false,
                    false,
                    CharacterClassSwitchPolicy.CurrentClassProgressionMissing,
                    "The active class progression record is missing; the quest reward was not claimed.",
                    objective,
                    null);
            }

            if (characterClass.Level < definition.MinimumActiveClassLevel)
            {
                if (transaction is not null) await transaction.CommitAsync(cancellationToken);
                return new ObjectiveClaimOutcome(false, false, "objective_level_required",
                    $"Reach level {definition.MinimumActiveClassLevel} on your active class to turn in this quest.",
                    objective, null);
            }

            var (consumedItems, grantedItems, itemGrantError, itemRewardsMailed) = await StageClaimItemsAsync(
                character, itemPlan!, objective, transaction, now, cancellationToken);
            if (itemGrantError is not null) return itemGrantError;

            var firstRitual = await StageFirstRitualRewardAsync(definition, character, activeClassId, now, cancellationToken);
            if (firstRitual is not null)
                definition = definition with { RewardClassExperience = firstRitual.ClassExperienceAwarded };
            var (classExperienceAwarded, progression) = await ApplyClaimExperienceAsync(
                characterId, definition, character, characterClass, now, cancellationToken);
            if (firstRitual is not null) firstRitual.ClassExperienceAwarded = classExperienceAwarded;

            var (professionUnlock, starterRecipeUnlocks, questRecipeUnlocks, professionGrantError) =
                await UnlockProfessionRewardsAsync(
                    characterId, definition, professionPlan!, objective, transaction, now, cancellationToken);
            if (professionGrantError is not null) return professionGrantError;

            if (definition.Key == VeilkeeperLanternQuest.Key &&
                !questRecipeUnlocks.Any(recipe => recipe.RecipeDefinitionId == VeilkeeperLanternQuest.Recipe))
                throw new ObjectiveNotGrantedException("The lantern recipe is unavailable. Your materials have been kept.");

            var workstationGrants = await StageWorkstationRewardsAsync(
                characterId, professionPlan!, now, cancellationToken);

            ClassUnlockRewardResult? classUnlockReward = null;
            if (!string.IsNullOrWhiteSpace(definition.UnlockClassId))
            {
                classUnlockReward = await classUnlockRewardAuthority.StageAsync(
                    character,
                    definition,
                    now,
                    cancellationToken);
            }

            var classCompanionGrantId = await StageClassCompanionRewardAsync(
                characterId, definition, activeClassId, cancellationToken);

            if (training)
            {
                // The quest row, class EXP and ledger are committed in this same serializable transaction.
                var gold = await new GoldTransactionAuthority(db).CreditAsync(
                    characterId, CombatTraining.Gold, CombatTraining.TargetKind, definition.Key,
                    GuildProgressionService.DeterministicOperationId(characterId, CombatTraining.TargetKind, definition.Key),
                    new { objective.Id, activeClassId }, now, cancellationToken);
                if (!gold.Success || gold.ResultCode == "gold_mutation_replayed")
                    throw new InvalidOperationException($"Training gold failed: {gold.ResultCode}.");
                objective.ProgressCurrent = objective.ProgressRequired;
                objective.CompletedAt = now;
            }

            var reward = new ObjectiveClaimRewardSnapshot(
                definition.Key,
                characterClass.ClassId,
                classExperienceAwarded,
                characterClass.Experience,
                progression.PreviousLevel,
                progression.NewLevel,
                progression.ProgressionPointsAwarded,
                characterClass.UnspentProgressionPoints,
                progression.ExperienceRequiredForNextLevel,
                now,
                professionUnlock,
                starterRecipeUnlocks.Count == 0 ? null : starterRecipeUnlocks,
                workstationGrants.Count == 0 ? null : workstationGrants,
                definition.RequiredClassId,
                activeClassId,
                classUnlockReward?.ClassUnlock,
                classUnlockReward?.StarterEquipment,
                classUnlockReward?.OverflowMailId,
                classCompanionGrantId,
                consumedItems.Count == 0 ? null : consumedItems,
                grantedItems.Count == 0 ? null : grantedItems,
                QuestRecipeUnlocks: questRecipeUnlocks.Count == 0 ? null : questRecipeUnlocks,
                BonusExperienceAwarded: ExperienceBreakdown.Bonus(classExperienceAwarded, definition.RewardClassExperience),
                GoldAwarded: training ? CombatTraining.Gold : firstRitual is not null ? WorldBossRitualCatalog.FirstGold : 0,
                ItemRewardsMailed: itemRewardsMailed);

            if (festival)
            {
                if (!await FestivalInvitation.Credit(db, characterId, edition!, now, cancellationToken, route))
                {
                    if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                    db.ChangeTracker.Clear();
                    return new ObjectiveClaimOutcome(false, false, "quest_unavailable",
                        "The quest reward is no longer available.", objective, null);
                }
            }
            objective.Status = "claimed";
            objective.IsTracked = false;
            objective.ClaimedAt = now;
            objective.UpdatedAt = now;
            objective.ClaimResultSnapshot = JsonSerializer.Serialize(reward, JsonOptions);
            if (festival) objective.ClaimResultSnapshot = FestivalInvitation.Stamp(objective.ClaimResultSnapshot, edition!, route?.Tokens ?? WorldObjectiveCatalog.InvitationTokens);

            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);

            logger.LogInformation(
                "Objective reward claimed. characterId={CharacterId} objective={Objective} classId={ClassId} xp={Experience} professionId={ProfessionId}",
                characterId,
                definition.Key,
                characterClass.ClassId,
                classExperienceAwarded,
                professionUnlock?.ProfessionId);
            return new ObjectiveClaimOutcome(true, false, "objective_reward_claimed",
                professionUnlock is not null
                    ? starterRecipeUnlocks.Count == 0
                        ? $"{professionUnlock.ProfessionName} was unlocked and its basic tool was added to the character bag."
                        : workstationGrants.Count == 0
                            ? $"{professionUnlock.ProfessionName}, its basic tool, and {starterRecipeUnlocks.Count} starter recipes were unlocked."
                            : $"{professionUnlock.ProfessionName}, its basic tool, {starterRecipeUnlocks.Count} starter recipes, and {workstationGrants.Count} Home workstation item(s) were granted."
                    : questRecipeUnlocks.Count > 0
                        ? $"The objective reward was claimed and {questRecipeUnlocks.Count} new recipe(s) were unlocked."
                        : "The objective reward was claimed.",
                objective,
                reward);
        }
        finally
        {
            if (transaction is not null) await transaction.DisposeAsync();
        }
    }
}
