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

public sealed partial class ObjectiveClaimService(
    IrlmmoDbContext db,
    ObjectiveProgressService progressService,
    InventoryCapacityAuthority inventoryCapacityAuthority,
    InventoryItemMutationAuthority inventoryItemMutationAuthority,
    ProfessionProgressionAuthority professionProgressionAuthority,
    GuildProgressionService guildProgression,
    ClassAbilityReconciliationService classAbilityReconciliationService,
    RecipeUnlockAuthority recipeUnlockAuthority,
    ClassUnlockRewardAuthority classUnlockRewardAuthority,
    HomeFurnitureService? homeFurnitureService,
    TimeProvider timeProvider,
    ILogger<ObjectiveClaimService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Retains source compatibility for historical unit tests and isolated service
    // construction. Runtime DI resolves the complete constructor above.
    public ObjectiveClaimService(
        IrlmmoDbContext db,
        ObjectiveProgressService progressService,
        TimeProvider timeProvider,
        ILogger<ObjectiveClaimService> logger)
        : this(
            db,
            progressService,
            new InventoryCapacityAuthority(db),
            new InventoryItemMutationAuthority(db, new InventoryCapacityAuthority(db)),
            new ProfessionProgressionAuthority(db),
            new GuildProgressionService(db),
            new ClassAbilityReconciliationService(db),
            new RecipeUnlockAuthority(db),
            new ClassUnlockRewardAuthority(
                db,
                new InventoryItemMutationAuthority(db, new InventoryCapacityAuthority(db))),
            null,
            timeProvider,
            logger)
    {
    }

    // Only the validated public village talk endpoint supplies this hand-in.
    public async Task<bool> ReportToSantaAsync(Guid characterId, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        if (FestivalInvitation.Edition(now) is null) return false;
        var snapshot = await db.CharacterObjectives.AsNoTracking()
            .Where(x => x.CharacterId == characterId && x.ObjectiveDefinitionKey == WorldObjectiveCatalog.FestivalInvitationKey
                && x.Status == "active").Select(x => x.ClaimResultSnapshot).SingleOrDefaultAsync(ct);
        if (snapshot == null || !FestivalInvitation.Current(snapshot, now)) return false;
        try
        {
            var result = await ClaimWithRetryAsync(characterId, WorldObjectiveCatalog.FestivalInvitationKey,
                null, ct, santa: true);
            return result.Success && !result.IsReplay;
        }
        catch (ObjectiveNotGrantedException) { return false; }
    }

    public Task<ObjectiveClaimOutcome> ClaimAsync(
        Guid characterId,
        string objectiveDefinitionKey,
        CancellationToken cancellationToken = default,
        VeilkeeperVisit? visit = null) =>
        objectiveDefinitionKey.Equals(FrostlightDaily,StringComparison.OrdinalIgnoreCase)
            ? Task.FromResult(new ObjectiveClaimOutcome(false,false,"visit_santa","Visit Santa in Frostlight Village.",new(),null))
            : ClaimWithRetryAsync(characterId, objectiveDefinitionKey, null, cancellationToken, visit);

    private const string FrostlightDaily="adventure.frostlight_bellrunner.heart_of_frostlight";
    // The NPC endpoint verifies map, access, range and line of sight before entering the ordinary claim flow.
    public Task<ObjectiveClaimOutcome> ClaimFromGiverAsync(Guid characterId,string key,CancellationToken ct) =>
        key!=FrostlightDaily ? ClaimAsync(characterId,key,ct) :
        !IRLMMO.Core.Gameplay.Frostlight.Active(timeProvider.GetUtcNow(),true)
            ? Task.FromResult(new ObjectiveClaimOutcome(false,false,"season_closed","Frostlight has ended.",new(),null))
            : ClaimWithRetryAsync(characterId,key,null,ct);

    public Task<ObjectiveClaimOutcome> ClaimTrainingAsync(TrainingState finished, CancellationToken cancellationToken)
    {
        if (!CombatTraining.CanClaim(finished) || CombatTraining.Find(finished.ClassId) is not { } course)
            throw new InvalidOperationException("Finish the class lesson before claiming it.");
        return ClaimWithRetryAsync(finished.CharacterId, course.Key, finished.ObjectiveId, cancellationToken);
    }

    private async Task<ObjectiveClaimOutcome> ClaimWithRetryAsync(
        Guid characterId, string objectiveDefinitionKey, Guid? completedTrainingId, CancellationToken cancellationToken,
        VeilkeeperVisit? visit = null, bool santa = false)
    {
        const int maximumAttempts = 3;
        for (var attempt = 1; attempt <= maximumAttempts; attempt++)
        {
            try
            {
                return await ClaimOnceAsync(characterId, objectiveDefinitionKey, completedTrainingId, cancellationToken, visit, santa);
            }
            catch (Exception exception) when (attempt < maximumAttempts && IsRetryableTransactionFailure(exception))
            {
                db.ChangeTracker.Clear();
                logger.LogWarning(exception,
                    "Retrying objective claim after a transient transaction conflict. characterId={CharacterId} objective={Objective} attempt={Attempt}",
                    characterId, objectiveDefinitionKey, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt), cancellationToken);
            }
        }

        throw new InvalidOperationException("The objective claim retry loop completed without a result.");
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
}
