using System.Data;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class ObjectiveProgressService
{
    public Task<IReadOnlyList<ObjectiveProgressUpdateSnapshot>> ApplyResourceGatherAsync(
        Guid characterId,
        string resourceDefinitionId,
        string rewardItemDefinitionId,
        int rewardQuantity,
        int inventoryQuantityAfterReward,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ApplyResourceGatherAsync(
            characterId,
            resourceDefinitionId,
            [new ResourceRewardItemSnapshot(rewardItemDefinitionId, rewardQuantity, inventoryQuantityAfterReward)],
            now,
            cancellationToken);

    public async Task<IReadOnlyList<ObjectiveProgressUpdateSnapshot>> ApplyResourceGatherAsync(
        Guid characterId,
        string resourceDefinitionId,
        IReadOnlyList<ResourceRewardItemSnapshot> rewards,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var objectives = await LoadObjectivesAsync(characterId, now, cancellationToken);
        var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
        var updates = new List<ObjectiveProgressUpdateSnapshot>();

        foreach (var objective in objectives)
        {
            if (!WorldObjectiveCatalog.TryGet(objective.ObjectiveDefinitionKey, out var definition)
                || !IsRequiredClassActive(definition, activeClassId)
                || definition.TargetKind is "defeatEnemy" or "crafting_recipe"
                || !string.Equals(definition.TargetResourceDefinitionId, resourceDefinitionId, StringComparison.OrdinalIgnoreCase)
                || objective.Status is "completed" or "claimed")
            {
                continue;
            }

            var targetRewards = rewards
                .Where(item => string.IsNullOrWhiteSpace(definition.TargetItemDefinitionId)
                    || string.Equals(item.ItemDefinitionId, definition.TargetItemDefinitionId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var gatheredQuantity = targetRewards.Sum(item => Math.Max(0, item.QuantityAwarded));
            var inventoryProgress = definition.CountsInventory
                ? targetRewards.Select(item => item.InventoryQuantity).DefaultIfEmpty(0).Max()
                : 0;
            var gatheredProgress = checked(objective.ProgressCurrent + gatheredQuantity);
            objective.ProgressCurrent = WorldObjectiveInventoryRequirementPolicy.UsesLiveInventoryProgress(definition)
                ? Math.Min(objective.ProgressRequired, inventoryProgress)
                : Math.Min(
                    objective.ProgressRequired,
                    Math.Max(gatheredProgress, inventoryProgress));
            var justCompleted = objective.ProgressCurrent >= objective.ProgressRequired;
            if (justCompleted)
            {
                objective.Status = "completed";
                objective.CompletedAt ??= now;
            }
            objective.UpdatedAt = now;

            updates.Add(new ObjectiveProgressUpdateSnapshot(
                objective.ObjectiveDefinitionKey,
                objective.Status,
                objective.ProgressCurrent,
                objective.ProgressRequired,
                objective.IsTracked,
                justCompleted));
        }

        return updates;
    }


    public async Task<IReadOnlyList<ObjectiveProgressUpdateSnapshot>> ApplyItemUseAsync(
        Guid characterId,
        string itemDefinitionId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var objectives = await LoadObjectivesAsync(characterId, now, cancellationToken);
        var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
        var updates = new List<ObjectiveProgressUpdateSnapshot>();

        foreach (var objective in objectives)
        {
            if (!WorldObjectiveCatalog.TryGet(objective.ObjectiveDefinitionKey, out var definition)
                || !IsRequiredClassActive(definition, activeClassId)
                || !string.Equals(definition.TargetKind, "quest_item_use", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(definition.TargetItemDefinitionId, itemDefinitionId, StringComparison.OrdinalIgnoreCase)
                || objective.Status is "completed" or "claimed")
            {
                continue;
            }

            objective.ProgressCurrent = Math.Min(
                objective.ProgressRequired,
                checked(objective.ProgressCurrent + 1));
            var justCompleted = objective.ProgressCurrent >= objective.ProgressRequired;
            if (justCompleted)
            {
                objective.Status = "completed";
                objective.CompletedAt ??= now;
            }
            objective.UpdatedAt = now;
            updates.Add(new ObjectiveProgressUpdateSnapshot(
                objective.ObjectiveDefinitionKey,
                objective.Status,
                objective.ProgressCurrent,
                objective.ProgressRequired,
                objective.IsTracked,
                justCompleted));
        }

        return updates;
    }

    /// <summary>
    /// Advances existing quest objectives from the canonical successful crafting transaction.
    /// The recipe ID is reused as the objective target identity; no second crafting journal or
    /// quest-progress store is introduced.
    /// </summary>
    public async Task<IReadOnlyList<ObjectiveProgressUpdateSnapshot>> ApplyCraftingRecipeAsync(
        Guid characterId,
        string recipeDefinitionId,
        int craftQuantity,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(recipeDefinitionId) || craftQuantity <= 0)
            return Array.Empty<ObjectiveProgressUpdateSnapshot>();

        var objectives = await LoadObjectivesAsync(characterId, now, cancellationToken);
        var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
        var updates = new List<ObjectiveProgressUpdateSnapshot>();
        var normalizedRecipeId = recipeDefinitionId.Trim();

        foreach (var objective in objectives)
        {
            if (!WorldObjectiveCatalog.TryGet(objective.ObjectiveDefinitionKey, out var definition)
                || !IsRequiredClassActive(definition, activeClassId)
                || !string.Equals(definition.TargetKind, "crafting_recipe", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(definition.TargetItemDefinitionId, normalizedRecipeId, StringComparison.OrdinalIgnoreCase)
                || objective.Status is "completed" or "claimed")
            {
                continue;
            }

            objective.ProgressCurrent = Math.Min(
                objective.ProgressRequired,
                checked(objective.ProgressCurrent + craftQuantity));
            var justCompleted = objective.ProgressCurrent >= objective.ProgressRequired;
            if (justCompleted)
            {
                objective.Status = "completed";
                objective.CompletedAt ??= now;
            }
            objective.UpdatedAt = now;
            updates.Add(new ObjectiveProgressUpdateSnapshot(
                objective.ObjectiveDefinitionKey,
                objective.Status,
                objective.ProgressCurrent,
                objective.ProgressRequired,
                objective.IsTracked,
                justCompleted));
        }

        return updates;
    }

    public async Task<ObjectiveProgressUpdateSnapshot?> ApplyCustomProgressAsync(
        Guid characterId,
        string objectiveDefinitionKey,
        string expectedTargetKind,
        int progressIncrease,
        int maximumProgress,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (progressIncrease <= 0 || maximumProgress <= 0
            || !WorldObjectiveCatalog.TryGet(objectiveDefinitionKey, out var definition)
            || !string.Equals(definition.TargetKind, expectedTargetKind, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
        if (!IsRequiredClassActive(definition, activeClassId))
        {
            return null;
        }

        var objective = await db.CharacterObjectives.FirstOrDefaultAsync(
            item => item.CharacterId == characterId
                && item.ObjectiveDefinitionKey == objectiveDefinitionKey,
            cancellationToken);
        if (objective is null || objective.Status is "completed" or "claimed")
        {
            return null;
        }

        var cap = Math.Min(objective.ProgressRequired, Math.Max(1, maximumProgress));
        objective.ProgressCurrent = Math.Min(
            cap,
            checked(objective.ProgressCurrent + progressIncrease));
        var justCompleted = objective.ProgressCurrent >= objective.ProgressRequired;
        if (justCompleted)
        {
            objective.Status = "completed";
            objective.CompletedAt ??= now;
        }
        objective.UpdatedAt = now;
        return new ObjectiveProgressUpdateSnapshot(
            objective.ObjectiveDefinitionKey,
            objective.Status,
            objective.ProgressCurrent,
            objective.ProgressRequired,
            objective.IsTracked,
            justCompleted);
    }

    public Task<IReadOnlyList<ObjectiveProgressUpdateSnapshot>> ApplyCombatVictoryAsync(
        Guid characterId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ApplyCombatVictoryAsync(
            characterId,
            Array.Empty<ResourceRewardItemSnapshot>(),
            now,
            cancellationToken);

    public async Task<IReadOnlyList<ObjectiveProgressUpdateSnapshot>> ApplyCombatVictoryAsync(
        Guid characterId,
        IReadOnlyList<ResourceRewardItemSnapshot> combatRewards,
        DateTimeOffset now,
        CancellationToken cancellationToken = default,
        IReadOnlyList<string>? defeatedCreatureIds = null)
    {
        var objectives = await LoadObjectivesAsync(characterId, now, cancellationToken);
        var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
        var updates = new List<ObjectiveProgressUpdateSnapshot>();

        foreach (var objective in objectives)
        {
            if (!WorldObjectiveCatalog.TryGet(objective.ObjectiveDefinitionKey, out var definition)
                || !IsRequiredClassActive(definition, activeClassId)
                || objective.Status is "completed" or "claimed")
            {
                continue;
            }

            int progressIncrease;
            // LoadObjectivesAsync has already synchronized any inventory-backed objective from
            // committed bag state. Preserve that value when this victory did not award a matching
            // item; a miss must never reset previously collected quest progress.
            var inventoryProgress = objective.ProgressCurrent;
            if (definition.TargetKind == "defeatEnemy")
            {
                progressIncrease = defeatedCreatureIds?.Count(id => id == definition.TargetResourceDefinitionId) ?? 0;
                if (progressIncrease == 0) continue;
            }
            else if (string.Equals(definition.TargetKind, "combat_victory", StringComparison.OrdinalIgnoreCase))
            {
                progressIncrease = 1;
            }
            else if (string.Equals(definition.TargetKind, "combat_skinning", StringComparison.OrdinalIgnoreCase)
                || string.Equals(definition.TargetKind, "combat_reward_item", StringComparison.OrdinalIgnoreCase))
            {
                var matching = combatRewards
                    .Where(item => string.IsNullOrWhiteSpace(definition.TargetItemDefinitionId)
                        || string.Equals(item.ItemDefinitionId, definition.TargetItemDefinitionId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                progressIncrease = matching.Sum(item => Math.Max(0, item.QuantityAwarded));
                inventoryProgress = definition.CountsInventory
                    || WorldObjectiveInventoryRequirementPolicy.UsesLiveInventoryProgress(definition)
                    ? matching.Select(item => item.InventoryQuantity).DefaultIfEmpty(inventoryProgress).Max()
                    : 0;
            }
            else
            {
                continue;
            }

            objective.ProgressCurrent = WorldObjectiveInventoryRequirementPolicy.UsesLiveInventoryProgress(definition)
                ? Math.Min(objective.ProgressRequired, inventoryProgress)
                : Math.Min(
                    objective.ProgressRequired,
                    Math.Max(
                        checked(objective.ProgressCurrent + progressIncrease),
                        inventoryProgress));
            var justCompleted = objective.ProgressCurrent >= objective.ProgressRequired;
            if (justCompleted)
            {
                objective.Status = "completed";
                objective.CompletedAt ??= now;
            }
            objective.UpdatedAt = now;
            updates.Add(new ObjectiveProgressUpdateSnapshot(
                objective.ObjectiveDefinitionKey,
                objective.Status,
                objective.ProgressCurrent,
                objective.ProgressRequired,
                objective.IsTracked,
                justCompleted));
        }

        return updates;
    }
}
