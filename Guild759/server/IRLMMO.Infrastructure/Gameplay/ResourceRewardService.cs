using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Guilds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed class ResourceRewardService(
    IrlmmoDbContext db,
    ObjectiveProgressService objectiveProgressService,
    InventoryCapacityAuthority inventoryCapacityAuthority,
    InventoryItemMutationAuthority inventoryItemMutationAuthority,
    ProfessionProgressionAuthority professionProgressionAuthority,
    GuildProgressionService guildProgression,
    TimeProvider timeProvider,
    ILogger<ResourceRewardService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Historical tests constructed this service before the profession authority
    // existed. Keep that source-compatible path while runtime DI uses the complete
    // constructor above.
    public ResourceRewardService(
        IrlmmoDbContext db,
        ObjectiveProgressService objectiveProgressService,
        InventoryItemMutationAuthority inventoryItemMutationAuthority,
        TimeProvider timeProvider,
        ILogger<ResourceRewardService> logger)
        : this(
            db,
            objectiveProgressService,
            new InventoryCapacityAuthority(db),
            inventoryItemMutationAuthority,
            new ProfessionProgressionAuthority(db),
            new GuildProgressionService(db),
            timeProvider,
            logger)
    {
    }

    public Task<ResourceRewardGrantOutcome?> TryGetExistingOutcomeAsync(
        Guid characterId,
        Guid clientActionId,
        CancellationToken cancellationToken = default) =>
        LoadExistingOutcomeAsync(characterId, clientActionId, cancellationToken);

    public async Task<ResourceRewardGrantOutcome> GrantAsync(
        ResourceRewardGrantRequest request,
        CancellationToken cancellationToken = default)
    {
        const int maximumAttempts = 3;

        for (var attempt = 1; attempt <= maximumAttempts; attempt++)
        {
            try
            {
                return await GrantOnceAsync(request, cancellationToken);
            }
            catch (Exception exception) when (attempt < maximumAttempts && IsRetryableTransactionFailure(exception))
            {
                db.ChangeTracker.Clear();
                logger.LogWarning(
                    exception,
                    "Retrying gameplay reward after a transient PostgreSQL transaction conflict. characterId={CharacterId} resourceSpawnId={ResourceSpawnId} clientActionId={ClientActionId} attempt={Attempt}",
                    request.CharacterId,
                    request.ResourceSpawnId,
                    request.ClientActionId,
                    attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt), cancellationToken);
            }
        }

        throw new InvalidOperationException("The gameplay reward retry loop completed without a result.");
    }

    // The finder holds the run gate. It supplies a stable placement/charge identity, never a GPS spawn.
    // Its claim is persisted in this transaction. A failed finder transaction must reload before retry.
    public Task<ResourceRewardGrantOutcome> GrantDungeonAsync(
        ResourceRewardGrantRequest request, string resourceId, int minimumLevel, int respawnSeconds,
        Func<Task> saveClaim, CancellationToken cancellationToken)
    {
        if (request.InteractionScore == null || !GenericGatheringCatalog.IsGenericWorldResource(resourceId)
            || minimumLevel is < 1 or > 50 || respawnSeconds is < 0 or > 86400)
            return Task.FromResult(ResourceRewardGrantOutcome.Rejected("invalid_harvest", "Complete a valid gathering interaction."));
        return GrantOnceAsync(request, cancellationToken, new DungeonSource(resourceId, minimumLevel, respawnSeconds, saveClaim));
    }

    private sealed record DungeonSource(string ResourceId, int MinimumLevel, int RespawnSeconds, Func<Task> SaveClaim);

    private async Task<ResourceRewardGrantOutcome> GrantOnceAsync(
        ResourceRewardGrantRequest request,
        CancellationToken cancellationToken, DungeonSource? dungeon = null)
    {
        var replay = await LoadExistingOutcomeAsync(request.CharacterId, request.ClientActionId, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var character = await db.Characters
            .FirstOrDefaultAsync(x => x.Id == request.CharacterId, cancellationToken);
        if (character is null)
        {
            return ResourceRewardGrantOutcome.Rejected("character_not_found", "The character was not found.");
        }

        if (!string.Equals(character.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            return ResourceRewardGrantOutcome.Rejected("character_not_active", "Only active characters can receive gameplay rewards.");
        }

        var spawn = dungeon != null
            ? new ResourceSpawnEntity { Id = request.ResourceSpawnId, ResourceDefinitionId = dungeon.ResourceId, Seed = $"dungeon:{request.ResourceSpawnId:N}" }
            : await db.ResourceSpawns
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.ResourceSpawnId, cancellationToken);
        if (spawn is null || !spawn.IsEnabled)
        {
            return ResourceRewardGrantOutcome.Rejected("resource_spawn_unavailable", "The resource spawn is unavailable.");
        }

        var resourceDefinition = await db.ResourceDefinitions
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == spawn.ResourceDefinitionId, cancellationToken);
        if (resourceDefinition is null || !resourceDefinition.IsEnabled)
        {
            return ResourceRewardGrantOutcome.Rejected("resource_definition_unavailable", "The resource definition is unavailable.");
        }

        var deterministicSeed = $"resource|{request.CharacterId:D}|{request.ResourceSpawnId:D}|{request.ClientActionId:D}|{spawn.Seed}";
        var now = timeProvider.GetUtcNow();
        var availableAt = now.AddSeconds(dungeon?.RespawnSeconds ?? resourceDefinition.CooldownSeconds);
        IDbContextTransaction? transaction = null;

        try
        {
            if (db.Database.IsRelational())
            {
                transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            }

            replay = await LoadExistingOutcomeAsync(request.CharacterId, request.ClientActionId, cancellationToken);
            if (replay is not null)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                return replay;
            }

            var eligibility = await professionProgressionAuthority.EvaluateResourceEligibilityAsync(
                request.CharacterId,
                resourceDefinition,
                cancellationToken);
            if (!eligibility.Allowed)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return ResourceRewardGrantOutcome.Rejected(eligibility.ResultCode, eligibility.Message);
            }

            if (dungeon != null)
            {
                var expected = dungeon.ResourceId == GenericGatheringCatalog.OreDepositResourceDefinitionId
                    ? ProfessionCatalog.Mining : ProfessionCatalog.Herbalism;
                if (!string.Equals(expected, resourceDefinition.ProfessionId, StringComparison.OrdinalIgnoreCase)
                    || (eligibility.ProfessionLevel ?? (eligibility.IsQuestException ? 1 : 0)) < dungeon.MinimumLevel)
                    return ResourceRewardGrantOutcome.Rejected("profession_level_required", $"Requires {expected} level {dungeon.MinimumLevel}.");
            }

            var yieldProfessionLevel = string.IsNullOrWhiteSpace(resourceDefinition.ProfessionId)
                ? ProgressionPolicy.MaximumLevel
                : eligibility.ProfessionLevel
                    ?? (eligibility.IsQuestException
                        ? Math.Max(1, resourceDefinition.RequiredProfessionLevel)
                        : 0);
            var yieldResolution = ResourceYieldPolicy.ResolveForProfession(
                resourceDefinition.YieldProfileJson,
                resourceDefinition.RewardItemDefinitionId,
                resourceDefinition.RewardQuantity,
                yieldProfessionLevel,
                Math.Max(1, resourceDefinition.RequiredProfessionLevel),
                deterministicSeed);
            var yields = yieldResolution.Yields.ToList();
            if (yields.Count == 0)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return ResourceRewardGrantOutcome.Rejected(
                    "resource_yield_unavailable",
                    "The resource did not resolve a valid reward yield for the character's profession level.");
            }

            var objectiveBonusStates = await db.CharacterObjectives.AsNoTracking()
                .Where(item => item.CharacterId == request.CharacterId)
                .Select(item => new { item.ObjectiveDefinitionKey, item.Status })
                .ToListAsync(cancellationToken);
            foreach (var objectiveState in objectiveBonusStates)
            {
                if (!WorldObjectiveResourceGatherBonusPolicy.AllowsPreClaimBonus(objectiveState.Status)
                    || !WorldObjectiveCatalog.TryGet(objectiveState.ObjectiveDefinitionKey, out var objectiveDefinition))
                {
                    continue;
                }

                var bonus = WorldObjectiveResourceGatherBonusPolicy.Resolve(
                    objectiveDefinition,
                    resourceDefinition.ProfessionId,
                    deterministicSeed);
                if (bonus is null)
                {
                    continue;
                }

                var existingIndex = yields.FindIndex(item => string.Equals(
                    item.ItemDefinitionId,
                    bonus.ItemDefinitionId,
                    StringComparison.OrdinalIgnoreCase));
                if (existingIndex >= 0)
                {
                    yields[existingIndex] = yields[existingIndex] with
                    {
                        Quantity = checked(yields[existingIndex].Quantity + bonus.Quantity)
                    };
                }
                else
                {
                    yields.Add(bonus);
                }
            }

            var baseYields = yields.ToList();
            var interactionNormalMaterialBonusAwarded = 0;
            if (request.InteractionScore is not null
                && RollInteractionNormalMaterialBonus(
                    deterministicSeed,
                    resourceDefinition.ProfessionId ?? string.Empty,
                    request.InteractionScore.Score))
            {
                var primaryIndex = yields.FindIndex(item => string.Equals(
                    item.ItemDefinitionId,
                    resourceDefinition.RewardItemDefinitionId,
                    StringComparison.OrdinalIgnoreCase));
                if (primaryIndex >= 0)
                {
                    yields[primaryIndex] = yields[primaryIndex] with { Quantity = checked(yields[primaryIndex].Quantity + 1) };
                    interactionNormalMaterialBonusAwarded = 1;
                }
            }

            var yieldDefinitionIds = yields.Select(item => item.ItemDefinitionId)
                .Concat(baseYields.Select(item => item.ItemDefinitionId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var itemDefinitions = await db.ItemDefinitions
                .AsNoTracking()
                .Where(item => yieldDefinitionIds.Contains(item.Id) && item.IsEnabled)
                .ToDictionaryAsync(item => item.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
            if (itemDefinitions.Count != yieldDefinitionIds.Count)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return ResourceRewardGrantOutcome.Rejected(
                    "reward_item_unavailable",
                    "One or more configured reward items are unavailable.");
            }

            async Task<InventoryCapacitySimulation> SimulateAsync(IReadOnlyList<ResourceYieldResult> lines) =>
                await inventoryCapacityAuthority.SimulateIncomingAsync(
                    request.CharacterId,
                    lines.Select(item =>
                    {
                        var definition = itemDefinitions[item.ItemDefinitionId];
                        return new IncomingInventoryStack(
                            definition.Id,
                            EconomyPolicy.ResolveInitialBindingStatus(definition.BindingRule),
                            "{}",
                            item.Quantity,
                            definition.StackLimit);
                    }).ToList(),
                    now,
                    cancellationToken);

            var baseCapacity = await SimulateAsync(baseYields);
            if (!baseCapacity.Success)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return ResourceRewardGrantOutcome.Rejected(baseCapacity.ResultCode, baseCapacity.Message);
            }

            if (interactionNormalMaterialBonusAwarded > 0)
            {
                var bonusCapacity = await SimulateAsync(yields);
                if (!bonusCapacity.Success)
                {
                    // Playing well can never turn a valid base gather into inventory_full.
                    yields = baseYields;
                    interactionNormalMaterialBonusAwarded = 0;
                }
            }

            var cooldownClaimed = dungeon != null || await TryClaimCooldownAsync(
                request.CharacterId,
                request.ResourceSpawnId,
                now,
                availableAt,
                cancellationToken);

            if (!cooldownClaimed)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                db.ChangeTracker.Clear();
                replay = await LoadExistingOutcomeAsync(request.CharacterId, request.ClientActionId, cancellationToken);
                if (replay is not null)
                {
                    return replay;
                }

                var currentAvailability = await db.CharacterResourceStates
                    .AsNoTracking()
                    .Where(x => x.CharacterId == request.CharacterId && x.ResourceSpawnId == request.ResourceSpawnId)
                    .Select(x => (DateTimeOffset?)x.AvailableAt)
                    .FirstOrDefaultAsync(cancellationToken);

                return ResourceRewardGrantOutcome.Rejected(
                    "resource_cooldown_active",
                    "This resource is still cooling down for the character.",
                    currentAvailability);
            }

            var rewardItems = new List<ResourceRewardItemSnapshot>();
            foreach (var yield in yields)
            {
                var itemDefinition = itemDefinitions[yield.ItemDefinitionId];
                var addition = await inventoryItemMutationAuthority.AddAsync(
                    request.CharacterId,
                    itemDefinition,
                    yield.Quantity,
                    now,
                    cancellationToken: cancellationToken);
                if (!addition.Success)
                {
                    if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                    db.ChangeTracker.Clear();
                    return ResourceRewardGrantOutcome.Rejected(addition.ResultCode, addition.Message);
                }

                rewardItems.Add(new ResourceRewardItemSnapshot(
                    itemDefinition.Id,
                    yield.Quantity,
                    addition.TotalQuantity));
            }

            var gatheringExperiencePerk = await guildProgression.ResolveGatheringExperienceAsync(
                request.CharacterId,
                cancellationToken);
            var professionActionDifficultyLevel = (GenericGatheringCatalog.IsGenericWorldResource(resourceDefinition.Id)
                && eligibility.ProfessionLevel.HasValue)
                    ? eligibility.ProfessionLevel.Value
                    : yieldResolution.EffectiveProfessionLevel;
            await guildProgression.StageExperienceContributionAsync(request.CharacterId,
                Math.Max(5L,resourceDefinition.ProfessionExperienceReward),"gather",resourceDefinition.Id,
                GuildProgressionService.DeterministicOperationId(request.CharacterId,"gather",request.ClientActionId.ToString()),now,cancellationToken);
            var professionProgression = await professionProgressionAuthority.AwardExperienceAsync(
                request.CharacterId,
                resourceDefinition.ProfessionId,
                resourceDefinition.ProfessionExperienceReward,
                professionActionDifficultyLevel,
                now,
                cancellationToken,
                checked(gatheringExperiencePerk.ValueBasisPoints + (request.InteractionScore?.ProfessionExperienceBonusBasisPoints ?? 0)),
                worldSource: WorldExperienceSource.Gathering);

            var objectiveUpdates = await objectiveProgressService.ApplyResourceGatherAsync(
                request.CharacterId,
                resourceDefinition.Id,
                rewardItems,
                now,
                cancellationToken);

            var primary = rewardItems[0];
            var rewardEventId = Guid.NewGuid();
            var snapshot = new ResourceRewardSnapshot(
                rewardEventId,
                request.CharacterId,
                request.ResourceSpawnId,
                request.ClientActionId,
                primary.ItemDefinitionId,
                primary.QuantityAwarded,
                primary.InventoryQuantity,
                string.Empty,
                0,
                0,
                0,
                0,
                0,
                0,
                null,
                availableAt,
                now,
                objectiveUpdates,
                rewardItems,
                professionProgression,
                eligibility,
                request.InteractionScore);

            db.GameplayRewardEvents.Add(new GameplayRewardEventEntity
            {
                Id = rewardEventId,
                CharacterId = request.CharacterId,
                SourceType = "resource_spawn",
                SourceId = request.ResourceSpawnId.ToString("D"),
                ClientActionId = request.ClientActionId,
                ItemDefinitionId = primary.ItemDefinitionId,
                ItemQuantity = primary.QuantityAwarded,
                // Gathering awards no combat-class XP, but the legacy reward journal schema
                // still requires a valid class_id FK. Record the active class only as
                // provenance; the player-facing snapshot above intentionally remains
                // ClassId=string.Empty and ClassExperienceAwarded=0.
                ClassId = character.CurrentClassId,
                ClassExperienceAwarded = 0,
                ProfessionId = professionProgression?.ProfessionId,
                ProfessionExperienceAwarded = professionProgression?.ExperienceAwarded ?? 0,
                ResultSnapshot = JsonSerializer.Serialize(snapshot, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            if (dungeon != null) await dungeon.SaveClaim();
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            logger.LogInformation(
                "Gathering reward granted without combat-class XP. characterId={CharacterId} resourceSpawnId={ResourceSpawnId} clientActionId={ClientActionId} yieldCount={YieldCount} professionId={ProfessionId} professionExperience={ProfessionExperience} availableAt={AvailableAt}",
                request.CharacterId,
                request.ResourceSpawnId,
                request.ClientActionId,
                rewardItems.Count,
                professionProgression?.ProfessionId,
                professionProgression?.ExperienceAwarded ?? 0,
                availableAt);

            return ResourceRewardGrantOutcome.Granted(snapshot);
        }
        catch (DbUpdateException exception) when (dungeon == null)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            db.ChangeTracker.Clear();
            replay = await LoadExistingOutcomeAsync(request.CharacterId, request.ClientActionId, cancellationToken);
            if (replay is not null)
            {
                logger.LogInformation(
                    "Duplicate gameplay reward action replayed after a database uniqueness race. characterId={CharacterId} clientActionId={ClientActionId}",
                    request.CharacterId,
                    request.ClientActionId);
                return replay;
            }

            logger.LogError(
                exception,
                "Gameplay reward transaction failed. characterId={CharacterId} resourceSpawnId={ResourceSpawnId} clientActionId={ClientActionId}",
                request.CharacterId,
                request.ResourceSpawnId,
                request.ClientActionId);
            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private async Task<bool> TryClaimCooldownAsync(
        Guid characterId,
        Guid resourceSpawnId,
        DateTimeOffset now,
        DateTimeOffset availableAt,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            var affectedRows = await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO character_resource_states (
                    character_id,
                    resource_spawn_id,
                    available_at,
                    last_gathered_at,
                    times_gathered,
                    updated_at,
                    row_version
                )
                VALUES (
                    {characterId},
                    {resourceSpawnId},
                    {availableAt},
                    {now},
                    1,
                    {now},
                    1
                )
                ON CONFLICT (character_id, resource_spawn_id) DO UPDATE SET
                    available_at = EXCLUDED.available_at,
                    last_gathered_at = EXCLUDED.last_gathered_at,
                    times_gathered = character_resource_states.times_gathered + 1,
                    updated_at = EXCLUDED.updated_at,
                    row_version = character_resource_states.row_version + 1
                WHERE character_resource_states.available_at <= {now};
                """,
                cancellationToken);
            return affectedRows == 1;
        }

        var state = await db.CharacterResourceStates
            .FirstOrDefaultAsync(
                x => x.CharacterId == characterId && x.ResourceSpawnId == resourceSpawnId,
                cancellationToken);

        if (state is null)
        {
            db.CharacterResourceStates.Add(new CharacterResourceStateEntity
            {
                CharacterId = characterId,
                ResourceSpawnId = resourceSpawnId,
                AvailableAt = availableAt,
                LastGatheredAt = now,
                TimesGathered = 1,
                UpdatedAt = now,
                RowVersion = 1
            });
            return true;
        }

        if (state.AvailableAt > now)
        {
            return false;
        }

        state.AvailableAt = availableAt;
        state.LastGatheredAt = now;
        state.TimesGathered = checked(state.TimesGathered + 1);
        state.UpdatedAt = now;
        state.RowVersion = checked(state.RowVersion + 1);
        return true;
    }

    private static bool RollInteractionNormalMaterialBonus(string deterministicSeed, string professionId, int score)
    {
        // Phase 11.1/11.2 tuning: linear 0..20% chance for +1 core/ordinary material.
        // Keep profession-specific salts so extending Mining cannot perturb accepted Herbalism rolls.
        var salt = professionId.ToLowerInvariant() switch
        {
            ProfessionCatalog.Herbalism => "herbalism-performance-material-v1",
            ProfessionCatalog.Mining => "mining-performance-material-v1",
            _ => null
        };
        if (salt is null) return false;

        var chanceBasisPoints = Math.Clamp(score, 0, 100) * 20;
        if (chanceBasisPoints <= 0) return false;
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{deterministicSeed}|{salt}"));
        var roll = ((bytes[0] << 8) | bytes[1]) % 10_000;
        return roll < chanceBasisPoints;
    }

    private static bool IsRetryableTransactionFailure(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgresException
                && postgresException.SqlState is "40001" or "40P01" or "23505")
            {
                return true;
            }
        }

        return false;
    }

    private async Task<ResourceRewardGrantOutcome?> LoadExistingOutcomeAsync(
        Guid characterId,
        Guid clientActionId,
        CancellationToken cancellationToken)
    {
        var existing = await db.GameplayRewardEvents
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.CharacterId == characterId && x.ClientActionId == clientActionId,
                cancellationToken);
        if (existing is null)
        {
            return null;
        }

        var snapshot = JsonSerializer.Deserialize<ResourceRewardSnapshot>(existing.ResultSnapshot, JsonOptions);
        if (snapshot is null)
        {
            throw new InvalidOperationException($"Reward event {existing.Id} has an invalid result snapshot.");
        }

        return ResourceRewardGrantOutcome.Granted(snapshot, isReplay: true);
    }
}
