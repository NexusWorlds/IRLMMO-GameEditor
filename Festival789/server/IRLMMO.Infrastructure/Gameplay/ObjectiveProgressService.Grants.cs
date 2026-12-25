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
    public async Task<IReadOnlySet<string>> LoadGrantableObjectiveKeysAsync(
        Guid characterId,
        IReadOnlyCollection<CharacterObjectiveEntity> objectives,
        IEnumerable<WorldObjectiveDefinition> definitions,
        CancellationToken cancellationToken = default,
        DateTimeOffset? now = null)
    {
        var candidates = definitions
            .Where(definition => objectives.All(item => !string.Equals(
                item.ObjectiveDefinitionKey,
                definition.Key,
                StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (candidates.Count == 0)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var claimedObjectiveKeys = objectives
            .Where(item => string.Equals(item.Status, "claimed", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.ObjectiveDefinitionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var requiredClassIds = candidates
            .SelectMany(definition =>
            {
                var values = new List<string>(2);
                if (!string.IsNullOrWhiteSpace(definition.RequiredClassId))
                {
                    values.Add(CharacterClassSwitchPolicy.NormalizeTarget(definition.RequiredClassId));
                }
                if (definition.GrantClassPrerequisite is not null)
                {
                    values.Add(CharacterClassSwitchPolicy.NormalizeTarget(definition.GrantClassPrerequisite.ClassId));
                }
                return values;
            })
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var requiresAllOwnedClassLevels = candidates.Any(definition =>
            definition.GrantAnyOwnedClassPrerequisite is not null);
        Dictionary<string, int> classLevels;
        if (requiresAllOwnedClassLevels)
        {
            classLevels = (await db.CharacterClasses.AsNoTracking()
                .Where(item => item.CharacterId == characterId)
                .Select(item => new { item.ClassId, item.Level })
                .ToListAsync(cancellationToken))
                .ToDictionary(
                    item => CharacterClassSwitchPolicy.NormalizeTarget(item.ClassId),
                    item => item.Level,
                    StringComparer.Ordinal);
        }
        else if (requiredClassIds.Count == 0)
        {
            classLevels = new Dictionary<string, int>(StringComparer.Ordinal);
        }
        else
        {
            classLevels = (await db.CharacterClasses.AsNoTracking()
                .Where(item => item.CharacterId == characterId && requiredClassIds.Contains(item.ClassId))
                .Select(item => new { item.ClassId, item.Level })
                .ToListAsync(cancellationToken))
                .ToDictionary(
                    item => CharacterClassSwitchPolicy.NormalizeTarget(item.ClassId),
                    item => item.Level,
                    StringComparer.Ordinal);
        }

        var requiredProfessionIds = candidates
            .Where(definition => definition.GrantProfessionPrerequisite is not null)
            .Select(definition => definition.GrantProfessionPrerequisite!.ProfessionId.Trim().ToLowerInvariant())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var professionLevels = requiredProfessionIds.Count == 0
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : (await db.CharacterProfessions.AsNoTracking()
                .Where(item => item.CharacterId == characterId && requiredProfessionIds.Contains(item.ProfessionId))
                .Select(item => new { item.ProfessionId, item.Level })
                .ToListAsync(cancellationToken))
                .ToDictionary(
                    item => item.ProfessionId.Trim().ToLowerInvariant(),
                    item => item.Level,
                    StringComparer.Ordinal);

        var requiresActiveClass = candidates.Any(definition =>
            !string.IsNullOrWhiteSpace(definition.RequiredClassId)
            || definition.GrantClassPrerequisite?.RequireActiveClassOnGrant == true);
        var needsLevel = candidates.Any(x=>x.Schedule!=null || x.MinimumActiveClassLevel>0);
        var batch = needsLevel || requiresActiveClass
            ? await ReadOfferCharacterAsync(characterId,cancellationToken) : null;
        var activeClassId = requiresActiveClass
            ? CharacterClassSwitchPolicy.NormalizeTarget(batch?.CurrentClassId) : string.Empty;

        var grantable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var offerTime = now ?? DateTimeOffset.UtcNow;
        // Sibling routes share one acceptance and payment window. Reuse only for
        // this read, and always run the authoritative check again on acceptance.
        Dictionary<string, bool>? routeWindows = null;
        foreach (var definition in candidates)
        {
            if (definition.Key == AdamantiumContent.Quest && !await DiscoveredNpcAuthority.DiscoveredAsync(
                db, characterId, AdamantiumContent.Smith, cancellationToken)) continue;
            var decision = WorldObjectiveGrantPrerequisitePolicy.Evaluate(
                definition,
                claimedObjectiveKeys,
                classLevels,
                activeClassId,
                professionLevels);
            if (!decision.Allowed) continue;
            bool available;
            if (definition.TargetKind == "festival_activity")
            {
                var route = FestivalInvitation.Route(definition.Key, offerTime);
                if (route is null) continue;
                routeWindows ??= new(StringComparer.Ordinal);
                if (!routeWindows.TryGetValue(route.Cadence, out available))
                {
                    available = await CanOfferScheduledQuestAsync(
                        characterId, definition, offerTime, false, cancellationToken, batch);
                    routeWindows.Add(route.Cadence, available);
                }
            }
            else
            {
                available = await CanOfferScheduledQuestAsync(
                    characterId, definition, offerTime, false, cancellationToken, batch);
            }
            if (available) grantable.Add(definition.Key);
        }

        return grantable;
    }

    public async Task<ObjectiveGrantOutcome> GrantObjectiveAsync(
        Guid characterId,
        string objectiveDefinitionKey,
        DateTimeOffset now,
        CancellationToken cancellationToken = default,
        VeilkeeperVisit? visit = null)
    {
        if (!WorldObjectiveCatalog.TryGet(objectiveDefinitionKey, out var definition) || PublishedWorld.Current.Withdrawn.Contains(definition.Key))
        {
            throw new KeyNotFoundException("The objective definition is unavailable.");
        }

        const int maximumAttempts = 3;
        for (var attempt = 1; attempt <= maximumAttempts; attempt++)
        {
            try
            {
                return await GrantOnceAsync(characterId, definition, now, cancellationToken, visit);
            }
            catch (Exception exception) when (attempt < maximumAttempts && IsRetryableTransactionFailure(exception))
            {
                db.ChangeTracker.Clear();
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt), cancellationToken);
            }
        }

        throw new InvalidOperationException("The objective grant retry loop completed without a result.");
    }

    private async Task<ObjectiveGrantOutcome> GrantOnceAsync(
        Guid characterId,
        WorldObjectiveDefinition definition,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        VeilkeeperVisit? visit)
    {
        IDbContextTransaction? transaction = null;
        try
        {
            if (db.Database.IsRelational())
            {
                transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            }

            if (definition.Key == VeilkeeperLanternQuest.Key)
                await VeilkeeperVisit.RequireAsync(visit, characterId, now, cancellationToken);

            if (definition.Key == AdamantiumContent.Quest && !await DiscoveredNpcAuthority.DiscoveredAsync(
                db, characterId, AdamantiumContent.Smith, cancellationToken))
                throw new ObjectiveNotGrantedException("Show an Adamantium Fragment to Merrick first.");

            var objectives = (await LoadObjectivesAsync(characterId, now, cancellationToken)).ToList();
            var existing = objectives.FirstOrDefault(item => string.Equals(
                item.ObjectiveDefinitionKey,
                definition.Key,
                StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                await db.SaveChangesAsync(cancellationToken);
                if (transaction is not null) await transaction.CommitAsync(cancellationToken);
                return new ObjectiveGrantOutcome(existing, true, existing.Status == "completed");
            }

            await ValidateGrantOnlyPrerequisitesAsync(
                characterId,
                definition,
                objectives,
                cancellationToken);
            if (!await CanOfferScheduledQuestAsync(characterId, definition, now, true, cancellationToken))
                throw new ObjectiveNotGrantedException(
                    "This quest is not offered to this character during the current reset period.");

            // Release slots held by expired objectives before the tracking-limit trigger checks this grant.
            if (db.ChangeTracker.Entries<CharacterObjectiveEntity>()
                .Any(entry => entry.Property(item => item.IsTracked).IsModified && !entry.Entity.IsTracked))
                await db.SaveChangesAsync(cancellationToken);

            // New objectives remain convenient without displacing the player's existing
            // selections. Once five objectives are already tracked, the grant still succeeds
            // but the new objective starts untracked.
            var shouldTrack = WorldObjectiveTrackingPolicy.HasCapacity(
                objectives.Count(item => item.IsTracked));

            var completesOnTrainingDialogue = string.Equals(
                definition.TargetKind,
                "profession_training",
                StringComparison.OrdinalIgnoreCase);
            var entity = definition.Schedule is null && definition.Key != WorldObjectiveCatalog.FestivalInvitationKey ? null
                : await db.CharacterObjectives.SingleOrDefaultAsync(row => row.CharacterId == characterId
                    && row.ObjectiveDefinitionKey == definition.Key, cancellationToken);
            if (entity is null)
            {
                entity = new CharacterObjectiveEntity
                {
                    Id = Guid.NewGuid(),
                    CharacterId = characterId,
                    ObjectiveDefinitionKey = definition.Key
                };
                db.CharacterObjectives.Add(entity);
            }
            entity.Status = completesOnTrainingDialogue ? "completed" : "active";
            entity.ProgressRequired = WorldObjectiveInventoryRequirementPolicy.ResolveRequiredProgress(definition);
            entity.ProgressCurrent = completesOnTrainingDialogue ? entity.ProgressRequired : 0;
            entity.IsTracked = shouldTrack;
            entity.ClaimResultSnapshot = definition.Key == WorldObjectiveCatalog.FestivalInvitationKey
                ? FestivalInvitation.Stamp("{}", FestivalInvitation.Edition(now)
                    ?? throw new ObjectiveNotGrantedException("The festival is closed."))
                : definition.TargetKind == "festival_activity"
                ? FestivalInvitation.Stamp("{}", FestivalJournal.Open(now)?.Edition
                    ?? throw new ObjectiveNotGrantedException("The festival is closed."),
                    FestivalInvitation.Route(definition.Key, now)?.Tokens
                    ?? throw new ObjectiveNotGrantedException("This quest has closed."))
                : "{}";
            entity.CreatedAt = now;
            entity.UpdatedAt = now;
            entity.CompletedAt = completesOnTrainingDialogue ? now : null;
            entity.ClaimedAt = null;
            objectives.Add(entity);
            var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
            await SynchronizeInventoryBackedProgressAsync(characterId, objectives, activeClassId, now, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);

            return new ObjectiveGrantOutcome(entity, false, entity.Status == "completed");
        }
        finally
        {
            if (transaction is not null) await transaction.DisposeAsync();
        }
    }

    private async Task ValidateGrantOnlyPrerequisitesAsync(
        Guid characterId,
        WorldObjectiveDefinition definition,
        IReadOnlyList<CharacterObjectiveEntity> objectives,
        CancellationToken cancellationToken)
    {
        var claimedObjectiveKeys = objectives
            .Where(item => string.Equals(item.Status, "claimed", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.ObjectiveDefinitionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var requiredClassIds = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(definition.RequiredClassId))
        {
            requiredClassIds.Add(CharacterClassSwitchPolicy.NormalizeTarget(definition.RequiredClassId));
        }
        if (definition.GrantClassPrerequisite is not null)
        {
            requiredClassIds.Add(CharacterClassSwitchPolicy.NormalizeTarget(
                definition.GrantClassPrerequisite.ClassId));
        }
        requiredClassIds.RemoveWhere(string.IsNullOrWhiteSpace);

        var requiresAllOwnedClassLevels = definition.GrantAnyOwnedClassPrerequisite is not null;
        Dictionary<string, int> classLevels;
        if (requiresAllOwnedClassLevels)
        {
            classLevels = (await db.CharacterClasses.AsNoTracking()
                .Where(item => item.CharacterId == characterId)
                .Select(item => new { item.ClassId, item.Level })
                .ToListAsync(cancellationToken))
                .ToDictionary(
                    item => CharacterClassSwitchPolicy.NormalizeTarget(item.ClassId),
                    item => item.Level,
                    StringComparer.Ordinal);
        }
        else if (requiredClassIds.Count == 0)
        {
            classLevels = new Dictionary<string, int>(StringComparer.Ordinal);
        }
        else
        {
            classLevels = (await db.CharacterClasses.AsNoTracking()
                .Where(item => item.CharacterId == characterId && requiredClassIds.Contains(item.ClassId))
                .Select(item => new { item.ClassId, item.Level })
                .ToListAsync(cancellationToken))
                .ToDictionary(
                    item => CharacterClassSwitchPolicy.NormalizeTarget(item.ClassId),
                    item => item.Level,
                    StringComparer.Ordinal);
        }

        var professionLevels = new Dictionary<string, int>(StringComparer.Ordinal);
        if (definition.GrantProfessionPrerequisite is not null)
        {
            var professionId = definition.GrantProfessionPrerequisite.ProfessionId.Trim().ToLowerInvariant();
            var profession = await db.CharacterProfessions.AsNoTracking()
                .Where(item => item.CharacterId == characterId && item.ProfessionId == professionId)
                .Select(item => new { item.ProfessionId, item.Level })
                .SingleOrDefaultAsync(cancellationToken);
            if (profession is not null)
            {
                professionLevels[profession.ProfessionId.Trim().ToLowerInvariant()] = profession.Level;
            }
        }

        var requiresActiveClass = !string.IsNullOrWhiteSpace(definition.RequiredClassId)
            || definition.GrantClassPrerequisite?.RequireActiveClassOnGrant == true;
        var activeClassId = requiresActiveClass
            ? await LoadActiveClassIdAsync(characterId, cancellationToken)
            : string.Empty;
        var decision = WorldObjectiveGrantPrerequisitePolicy.Evaluate(
            definition,
            claimedObjectiveKeys,
            classLevels,
            activeClassId,
            professionLevels);
        if (!decision.Allowed)
        {
            throw new ObjectiveNotGrantedException(decision.Message);
        }
    }

    private static bool IsRetryableTransactionFailure(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgresException
                && (postgresException.SqlState is "40001" or "40P01" or "23505"
                    || (string.Equals(
                            postgresException.SqlState,
                            PostgresErrorCodes.CheckViolation,
                            StringComparison.Ordinal)
                        && string.Equals(
                            postgresException.ConstraintName,
                            WorldObjectiveTrackingPolicy.TrackingLimitConstraintName,
                            StringComparison.Ordinal))))
            {
                return true;
            }
        }
        return false;
    }
}
