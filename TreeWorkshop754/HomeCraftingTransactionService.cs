using System.Text.Json;
using IRLMMO.Core.Constants;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Housing;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Crafting;

/// <summary>
/// Orchestrates Phase 7.3 crafting by composing the canonical Home access,
/// inventory, shared-storage, profession, idempotency, receipt, and provenance authorities.
/// </summary>
public sealed partial class HomeCraftingTransactionService(
    IrlmmoDbContext db,
    SerializableEconomyExecutor executor,
    EconomyOperationAuthority operationAuthority,
    EconomyRowLockService economyLocks,
    HomeRowLockService homeLocks,
    HomeRecipeCatalogueService catalogueService,
    HomeCraftingInteractionSessionAuthority craftingInteraction,
    InventoryCapacityAuthority inventoryCapacity,
    InventoryItemMutationAuthority inventoryMutation,
    ProfessionProgressionAuthority professionProgression,
    ObjectiveProgressService objectiveProgress,
    GuildProgressionService guildProgression,
    HomeFurnitureService homeFurniture,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<HomeOperationResult<HomeCraftOutcome>> CraftAsync(
        AuthenticatedCharacterContext context,
        HomeCraftCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.InstanceId == Guid.Empty
            || command.AnchorId == Guid.Empty
            || command.ClientActionId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.RecipeDefinitionId)
            || !CraftingTransactionPolicy.IsValidQuantity(command.Quantity)
            || command.ExpectedStationRowVersion <= 0
            || command.ExpectedRecipeRowVersion <= 0
            || command.ExpectedInventoryContentRevision <= 0)
        {
            return HomeOperationResult<HomeCraftOutcome>.Rejected(
                "craft_request_invalid",
                $"A Home instance, station, recipe, client action ID, current revision tokens, and quantity from 1 to {CraftingTransactionPolicy.MaximumCraftsPerRequest} are required.",
                StatusCodes.Status400BadRequest);
        }

        var normalized = command with
        {
            RecipeDefinitionId = CraftingTransactionPolicy.NormalizeRecipeId(command.RecipeDefinitionId),
            MaterialSource = CraftingTransactionPolicy.NormalizeMaterialSource(command.MaterialSource)
        };
        var requestHash = EconomyRequestHasher.Hash(normalized);

        return await executor.ExecuteAsync(
            CraftingTransactionPolicy.OperationType,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var replay = await operationAuthority.FindAsync(
                    context.UserId,
                    CraftingTransactionPolicy.OperationType,
                    normalized.ClientActionId,
                    requestHash,
                    ct);
                if (replay.Found)
                {
                    if (replay.HashMismatch)
                    {
                        return HomeOperationResult<HomeCraftOutcome>.Rejected(
                            "client_action_reused_with_different_request",
                            "This client action ID was already used for another crafting request.",
                            StatusCodes.Status409Conflict);
                    }

                    if (string.Equals(replay.Operation!.Status, EconomyPolicy.OperationCompleted, StringComparison.Ordinal))
                    {
                        var stored = Deserialize<HomeCraftOutcome>(replay.Operation.ResultSnapshot)
                            ?? throw new InvalidOperationException("The stored crafting result could not be replayed.");
                        return HomeOperationResult<HomeCraftOutcome>.Accepted(stored with { IsReplay = true });
                    }

                    var failure = Deserialize<CraftingFailureSnapshot>(replay.Operation.ResultSnapshot);
                    return HomeOperationResult<HomeCraftOutcome>.Rejected(
                        replay.Operation.ResultCode,
                        failure?.Message ?? "The original crafting request was rejected.",
                        failure?.StatusCode ?? StatusCodes.Status409Conflict);
                }

                var operation = operationAuthority.StageStarted(
                    Guid.NewGuid(),
                    new EconomyActor(context.UserId, context.SessionId, context.Character.Id),
                    CraftingTransactionPolicy.OperationType,
                    normalized.ClientActionId,
                    requestHash,
                    now);

                if (normalized.RecipeDefinitionId.StartsWith("recipe.season.", StringComparison.Ordinal)
                    && !(await catalogueService.SeasonalAsync(context.UserId, now, ct)).Contains(normalized.RecipeDefinitionId))
                    return Reject(operation, normalized.ClientActionId, "season_closed",
                        "That festival recipe is no longer active. Reopen the station.", StatusCodes.Status409Conflict, now);

                return await CraftAtStationAsync(context, normalized, operation, now, ct);
            },
            cancellationToken);
    }

    private HashSet<Guid> CurrentProvenanceIds(Guid operationId) =>
        db.ChangeTracker.Entries<ItemProvenanceEventEntity>()
            .Where(entry => entry.Entity.OperationId == operationId)
            .Select(entry => entry.Entity.Id)
            .ToHashSet();

    private void TagNewProvenance(
        Guid operationId,
        IReadOnlySet<Guid> previousIds,
        string eventType)
    {
        foreach (var entry in db.ChangeTracker.Entries<ItemProvenanceEventEntity>()
                     .Where(entry => entry.Entity.OperationId == operationId
                         && !previousIds.Contains(entry.Entity.Id)))
        {
            entry.Entity.EventType = eventType;
        }
    }

    private static HomeOperationResult<HomeCraftOutcome> Reject(
        EconomyOperationEntity operation,
        Guid clientActionId,
        string code,
        string message,
        int statusCode,
        DateTimeOffset now)
    {
        var failure = new CraftingFailureSnapshot(code, message, statusCode, clientActionId);
        EconomyOperationAuthority.Reject(
            operation,
            code,
            JsonSerializer.Serialize(failure, JsonOptions),
            now);
        return HomeOperationResult<HomeCraftOutcome>.Rejected(code, message, statusCode);
    }

    private static T? Deserialize<T>(string snapshot) =>
        JsonSerializer.Deserialize<T>(snapshot, JsonOptions);
}
