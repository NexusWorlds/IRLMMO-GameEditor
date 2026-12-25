using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Economy;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class ObjectiveProgressService
{
    public async Task<string> LoadScheduledNpcIndicatorAsync(
        Guid characterId, string npcId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (definitions, objectives, grantable) = await LoadNpcQuestStateAsync(
            characterId, npcId, now, cancellationToken);
        var keys = definitions.Where(item => item.Schedule is not null || item.Key == WorldObjectiveCatalog.FestivalInvitationKey).Select(item => item.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return NpcQuestIndicatorPolicy.Resolve(npcId,
            objectives.Where(item => keys.Contains(item.ObjectiveDefinitionKey)).ToArray(),
            grantable.Where(keys.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private static bool IsInCurrentPeriod(CharacterObjectiveEntity objective, DateTimeOffset now) =>
        objective.ObjectiveDefinitionKey == WorldObjectiveCatalog.FestivalInvitationKey
        ? FestivalInvitation.Current(objective.ClaimResultSnapshot, now)
        : objective.ObjectiveDefinitionKey.StartsWith("festival.", StringComparison.Ordinal)
        ? FestivalInvitation.CurrentRoute(objective, now)
        : !WorldObjectiveCatalog.TryGet(objective.ObjectiveDefinitionKey, out var definition)
        || definition.Schedule is null || objective.CreatedAt >= definition.Schedule.PeriodStart(now);

    private sealed record OfferCharacter(Guid UserId,string? CurrentClassId,int? Level);

    private Task<OfferCharacter?> ReadOfferCharacterAsync(Guid characterId,CancellationToken ct) =>
        (from owner in db.Characters.AsNoTracking()
         where owner.Id==characterId
         join progress in db.CharacterClasses.AsNoTracking() on
             new { CharacterId=owner.Id, ClassId=owner.CurrentClassId } equals
             new { progress.CharacterId, progress.ClassId } into levels
         from progress in levels.DefaultIfEmpty()
         select new OfferCharacter(owner.UserId,owner.CurrentClassId,progress==null ? (int?)null : progress.Level))
            .SingleOrDefaultAsync(ct);

    private async Task<bool> CanOfferScheduledQuestAsync(
        Guid characterId, WorldObjectiveDefinition definition, DateTimeOffset now,
        bool lockAccount, CancellationToken cancellationToken, OfferCharacter? batch=null)
    {
        if (definition.Key == WorldObjectiveCatalog.FestivalInvitationKey)
            return FestivalInvitation.Edition(now) is { } edition
                && !await FestivalInvitation.Paid(db, characterId, edition, cancellationToken);
        if (definition.TargetKind == "festival_activity")
            return await FestivalInvitation.CanOffer(db, characterId, definition, now, cancellationToken);
        var schedule = definition.Schedule;
        if (schedule is null && definition.MinimumActiveClassLevel <= 0) return true;

        // Only the read-only list call supplies a batch. Authoritative grants still refresh.
        var character = !lockAccount && batch != null ? batch :
            await ReadOfferCharacterAsync(characterId,cancellationToken);
        if (character==null || (definition.MinimumActiveClassLevel>0 &&
            (character.Level??0)<definition.MinimumActiveClassLevel)) return false;
        if (schedule?.RotationGroup is null) return true;

        if (lockAccount && db.Database.IsRelational())
            await new EconomyRowLockService(db).LockTradeParticipantUsersAsync([character.UserId], cancellationToken);

        var keys = WorldObjectiveCatalog.StarterDefinitions
            .Where(item => schedule.HasSameRotation(item.Schedule))
            .Select(item => item.Key).Order(StringComparer.Ordinal).ToArray();
        var start = schedule.PeriodStart(now);
        var accepted = await (from objective in db.CharacterObjectives.AsNoTracking()
            join owner in db.Characters.AsNoTracking() on objective.CharacterId equals owner.Id
            where owner.UserId == character.UserId && keys.Contains(objective.ObjectiveDefinitionKey)
                && objective.CreatedAt >= start
            select new { objective.CharacterId, objective.ObjectiveDefinitionKey }).FirstOrDefaultAsync(cancellationToken);
        if (accepted is not null)
            return accepted.CharacterId == characterId && accepted.ObjectiveDefinitionKey == definition.Key;

        if (schedule.RotationGroup == WorldObjectiveCatalog.BrambleRitualRotation)
        {
            // Carry over accepted and completed rituals from the original quest endpoint.
            var key = FormattableString.Invariant($"{character.UserId:N}:{start:yyyy-MM-dd}");
            var history = await db.GameplayRewardEvents.AsNoTracking().Where(row => row.SourceId == key
                && (row.SourceType == "world_boss_ritual_turn_in" || row.SourceType == "world_boss_ritual_accept"))
                .Select(row => new { row.SourceType, row.CharacterId, row.ItemDefinitionId }).ToArrayAsync(cancellationToken);
            if (history.Any(row => row.SourceType == "world_boss_ritual_turn_in")) return false;
            var legacyAccept = history.FirstOrDefault(row => row.SourceType == "world_boss_ritual_accept");
            if (legacyAccept is not null)
            {
                var ritual = WorldBossRitualCatalog.All.FirstOrDefault(item => item.ItemId == legacyAccept.ItemDefinitionId);
                return ritual is not null && legacyAccept.CharacterId == characterId
                    && WorldObjectiveCatalog.RitualQuestKey(ritual) == definition.Key;
            }

            // Keep the original selection for the shipped recipes. A changed group rotates over all its members.
            if (keys.SequenceEqual(WorldBossRitualCatalog.All.Select(WorldObjectiveCatalog.RitualQuestKey)
                .Order(StringComparer.Ordinal)))
                return WorldObjectiveCatalog.RitualQuestKey(WorldBossRitualCatalog.Daily(character.UserId, now)) == definition.Key;
        }

        return schedule.SelectQuest(character.UserId, now, keys) == definition.Key;
    }
}
