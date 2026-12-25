using System.Data;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed record ObjectiveGrantOutcome(
    CharacterObjectiveEntity Objective,
    bool IsReplay,
    bool JustCompleted);

public sealed record ObjectiveRequiredItemProgressSnapshot(
    string ItemDefinitionId,
    string DisplayName,
    int CurrentQuantity,
    int RequiredQuantity,
    bool Satisfied);

public sealed partial class ObjectiveProgressService(IrlmmoDbContext db)
{
    // Phase 8.1 compatibility wording retained for historical source-shape regression:
    // "Unlock the required class before accepting this class quest".
    // The actual first-grant decision now lives in WorldObjectiveGrantPrerequisitePolicy so
    // NPC visibility and acceptance cannot disagree.
    public async Task<IReadOnlyList<CharacterObjectiveEntity>> LoadObjectivesAsync(
        Guid characterId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var existing = await db.CharacterObjectives
            .Where(item => item.CharacterId == characterId)
            .ToListAsync(cancellationToken);

        var current = existing.Where(item => IsInCurrentPeriod(item, now)).ToList();
        foreach (var expired in existing.Where(item => !IsInCurrentPeriod(item, now) && item.IsTracked))
            expired.IsTracked = false;

        var activeClassId = await LoadActiveClassIdAsync(characterId, cancellationToken);
        await SynchronizeInventoryBackedProgressAsync(characterId, current, activeClassId, now, cancellationToken);
        await SynchronizeStoryBackedProgressAsync(characterId, current, now, cancellationToken);
        await FestivalInvitation.Synchronize(db, characterId, current, now, cancellationToken);
        return current;
    }

    public async Task<(
        IReadOnlyList<WorldObjectiveDefinition> Definitions,
        IReadOnlyList<CharacterObjectiveEntity> Objectives,
        IReadOnlySet<string> GrantableKeys)> LoadNpcQuestStateAsync(
        Guid characterId, string npcDefinitionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var definitions = NpcQuestIndicatorPolicy.DefinitionsForNpc(npcDefinitionId);
        if (definitions.Count == 0)
            return (definitions, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var objectives = await LoadCurrentObjectiveRowsAsync(characterId, now, cancellationToken);
        var keys = definitions.Select(item => item.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var offered = objectives.Where(item => keys.Contains(item.ObjectiveDefinitionKey)).ToArray();
        var activeClassId = definitions.Any(item => !string.IsNullOrWhiteSpace(item.RequiredClassId))
            ? await LoadActiveClassIdAsync(characterId, cancellationToken)
            : string.Empty;
        // Project current bag progress without writing quest state from a marker or a dialogue preview.
        await SynchronizeInventoryBackedProgressAsync(characterId, offered, activeClassId, now, cancellationToken);
        var grantable = await LoadGrantableObjectiveKeysAsync(characterId, objectives, definitions, cancellationToken, now);
        if (npcDefinitionId == WorldObjectiveCatalog.MerryNpc)
            await FestivalInvitation.Synchronize(db,characterId,offered,now,cancellationToken);
        return (definitions, objectives, grantable);
    }

    public async Task<IReadOnlyList<CharacterObjectiveEntity>> LoadCurrentObjectiveRowsAsync(
        Guid characterId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var stored = await db.CharacterObjectives.AsNoTracking()
            .Where(item => item.CharacterId == characterId).ToListAsync(cancellationToken);
        return stored.Where(item => IsInCurrentPeriod(item, now)).ToArray();
    }

    private async Task<string> LoadActiveClassIdAsync(
        Guid characterId,
        CancellationToken cancellationToken)
    {
        var currentClassId = await db.Characters.AsNoTracking()
            .Where(item => item.Id == characterId)
            .Select(item => item.CurrentClassId)
            .FirstOrDefaultAsync(cancellationToken);
        return CharacterClassSwitchPolicy.NormalizeTarget(currentClassId);
    }

    private static bool IsRequiredClassActive(
        WorldObjectiveDefinition definition,
        string activeClassId) =>
        string.IsNullOrWhiteSpace(definition.RequiredClassId)
        || string.Equals(
            CharacterClassSwitchPolicy.NormalizeTarget(definition.RequiredClassId),
            activeClassId,
            StringComparison.Ordinal);
}
