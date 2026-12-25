using System.Data;
using IRLMMO.Authoring;
using IRLMMO.Core.Auction;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Mail;
using IRLMMO.Core.Progression;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace IRLMMO.Infrastructure.Progression;

public sealed partial class LifetimeProgressionService
{
    public async Task<AchievementUnlockAcknowledgementResult> AcknowledgeUnlockAsync(
        AuthenticatedCharacterContext context,
        string achievementKey,
        string scopeType,
        int definitionVersion,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = achievementKey?.Trim() ?? string.Empty;
        var normalizedScope = scopeType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalizedKey.Length == 0
            || definitionVersion < 1
            || (normalizedScope != LifetimeProgressionScope.Account
                && normalizedScope != LifetimeProgressionScope.Character))
        {
            return new(false, "invalid_achievement_unlock", "That achievement unlock acknowledgement is invalid.", null);
        }

        var scopeId = normalizedScope == LifetimeProgressionScope.Account
            ? context.UserId
            : context.Character.Id;
        var row = await db.AchievementProgress.SingleOrDefaultAsync(item =>
            item.OwnerUserId == context.UserId
            && item.ScopeType == normalizedScope
            && item.ScopeId == scopeId
            && item.AchievementKey == normalizedKey
            && item.DefinitionVersion == definitionVersion,
            cancellationToken);
        if (row?.CompletedAt is null)
        {
            return new(false, "achievement_unlock_not_found", "That completed achievement unlock was not found.", null);
        }

        var now = timeProvider.GetUtcNow();
        row.UnlockAnnouncedAt ??= now;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return new(true, string.Empty, "Achievement unlock acknowledged.", row.UnlockAnnouncedAt);
    }

    private async Task SynchronizeAchievementProgressAsync(
        AuthenticatedCharacterContext context,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var edition=FestivalJournal.Current?.Edition??"";
        var enabled=FestivalJournal.Ready&&db.Database.IsRelational()&&CatalogueOverride==null;
        var festival=enabled?await FestivalJournal.Counts(db,context.Character.Id,cancellationToken):new Dictionary<string,long>();
        var source=CurrentAwards;
        var catalogue=enabled?FestivalRules.Merge(source,edition):source;
        // A player may skip opening Achievements for an entire edition.
        if(enabled)foreach(var prior in festival.Keys.Where(k=>k.StartsWith("edition:")).Select(k=>k[8..]).Where(k=>k!=edition))
            catalogue.AddRange(FestivalRules.Merge(source,prior).Where(a=>a.Requirements[0].Statistic==FestivalRules.Stat("annual")));
        var definitions=await CatalogueAsync(catalogue,cancellationToken);
        var rules=catalogue.ToDictionary(a=>a.Key);
        var earned = new HashSet<(string Scope,string Key)>();
        if (definitions.Count > LifetimeProgressionPolicy.MaximumSnapshotRows)
        {
            throw new InvalidOperationException("The achievement catalogue exceeds the supported snapshot size.");
        }

        var scopeIds = new[] { context.UserId, context.Character.Id };
        var counterRows = await db.LifetimeStatisticCounters.AsNoTracking()
            .Where(item => item.OwnerUserId == context.UserId && scopeIds.Contains(item.ScopeId))
            .ToListAsync(cancellationToken);
        var counters = counterRows.ToDictionary(
            item => CounterKey(item.ScopeType, item.ScopeId, item.StatisticKey),
            item => item.Value,
            StringComparer.Ordinal);
        var progressRows = await db.AchievementProgress
            .Where(item => item.OwnerUserId == context.UserId && scopeIds.Contains(item.ScopeId))
            .ToListAsync(cancellationToken);
        var progress = progressRows.ToDictionary(
            item => AchievementKey(item.ScopeType, item.ScopeId, item.AchievementKey, item.DefinitionVersion),
            StringComparer.Ordinal);

        foreach (var definition in definitions)
        {
            var scopeId = string.Equals(definition.ScopeType, LifetimeProgressionScope.Account, StringComparison.Ordinal)
                ? context.UserId
                : context.Character.Id;
            var characterId = string.Equals(definition.ScopeType, LifetimeProgressionScope.Character, StringComparison.Ordinal)
                ? context.Character.Id
                : (Guid?)null;
            counters.TryGetValue(CounterKey(definition.ScopeType, scopeId, definition.StatisticKey), out var currentValue);
            var key = AchievementKey(definition.ScopeType, scopeId, definition.Key, definition.DefinitionVersion);
            var isNewProgressRow = false;
            if (!progress.TryGetValue(key, out var row))
            {
                isNewProgressRow = true;
                row = new AchievementProgressEntity
                {
                    ScopeType = definition.ScopeType,
                    ScopeId = scopeId,
                    OwnerUserId = context.UserId,
                    CharacterId = characterId,
                    AchievementKey = definition.Key,
                    DefinitionVersion = definition.DefinitionVersion,
                    CurrentValue = 0,
                    TargetValue = definition.TargetValue,
                    UpdatedAt = now
                };
                progress[key] = row;
                db.AchievementProgress.Add(row);
            }

            rules.TryGetValue(definition.Key,out var rule);
            if(rule!=null)
            {
                bool ready=rule.Prerequisites.All(k=>earned.Contains((definition.ScopeType,k)));
                currentValue=ready ? rule.Progress(stat=>stat==FestivalRules.Stat("annual")?
                    festival.GetValueOrDefault("edition:"+rule.Key.Split('.').Last()):stat==FestivalRules.Stat("spirit")?
                    earned.Count(e=>e.Scope==definition.ScopeType&&FestivalRules.Activity(e.Key)):
                    festival.TryGetValue(stat,out var total)?total:counters.GetValueOrDefault(CounterKey(definition.ScopeType,scopeId,stat))) : 0;
                if(row.CompletedAt.HasValue)currentValue=Math.Max(currentValue,definition.TargetValue);
            }
            row.CurrentValue = LifetimeProgressionPolicy.ClampCounter(currentValue);
            row.TargetValue = definition.TargetValue;
            if (!row.CompletedAt.HasValue && row.CurrentValue >= row.TargetValue)
            {
                row.CompletedAt = now;
                if(enabled&&!string.IsNullOrWhiteSpace(rule?.Honor))
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO festival_titles(player,achievement,title)
                        VALUES({context.Character.Id},{definition.Key},{rule.Honor}) ON CONFLICT DO NOTHING
                        """,cancellationToken);
                if(rule!=null)await AwardMailAsync(context,rule,scopeId,definition.DefinitionVersion,now,cancellationToken);
                if (isNewProgressRow)
                {
                    // A newly materialized completed row is historical synchronization,
                    // not a live unlock. Mark it announced so backfill never floods popups.
                    row.UnlockAnnouncedAt = now;
                }
            }
            if(row.CompletedAt.HasValue)earned.Add((definition.ScopeType,definition.Key));
            row.UpdatedAt = now;
        }
    }

    private async Task<LifetimeProgressionView> BuildViewAsync(
        AuthenticatedCharacterContext context,
        IReadOnlyList<LifetimeStatisticDefinitionEntity> definitions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var scopeIds = new[] { context.UserId, context.Character.Id };
        var counterRows = await db.LifetimeStatisticCounters.AsNoTracking()
            .Where(item => item.OwnerUserId == context.UserId && scopeIds.Contains(item.ScopeId))
            .ToListAsync(cancellationToken);
        var counters = counterRows.ToDictionary(
            item => CounterKey(item.ScopeType, item.ScopeId, item.StatisticKey),
            item => item.Value,
            StringComparer.Ordinal);

        IReadOnlyList<LifetimeStatisticView> BuildStatistics(string scopeType, Guid scopeId) => definitions
            .Where(item => LifetimeProgressionPolicy.ScopeSupports(item.Scope, scopeType))
            .Select(item => new LifetimeStatisticView(
                item.Key,
                item.DefinitionVersion,
                item.Name,
                item.Description,
                item.Category,
                item.Unit,
                scopeType,
                counters.GetValueOrDefault(CounterKey(scopeType, scopeId, item.Key), 0L),
                item.DisplayOrder))
            .ToList();

        var achievementDefinitions = await db.AchievementDefinitions.AsNoTracking()
            .Where(item => item.IsEnabled && item.IsCurrent)
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Key)
            .ToListAsync(cancellationToken);
        var progressRows = await db.AchievementProgress.AsNoTracking()
            .Where(item => item.OwnerUserId == context.UserId && scopeIds.Contains(item.ScopeId))
            .ToListAsync(cancellationToken);
        var progress = progressRows.ToDictionary(
            item => AchievementKey(item.ScopeType, item.ScopeId, item.AchievementKey, item.DefinitionVersion),
            StringComparer.Ordinal);

        IReadOnlyList<AchievementView> BuildAchievements(string scopeType, Guid scopeId) => achievementDefinitions
            .Where(item => string.Equals(item.ScopeType, scopeType, StringComparison.Ordinal))
            .Where(item => item.StatisticKey!=FestivalRules.Stat("annual") ||
                (FestivalJournal.Current is {} season && item.Key.EndsWith("."+season.Edition,StringComparison.Ordinal)) ||
                progress.GetValueOrDefault(AchievementKey(scopeType,scopeId,item.Key,item.DefinitionVersion))?.CompletedAt!=null)
            .Select(definition =>
            {
                progress.TryGetValue(
                    AchievementKey(scopeType, scopeId, definition.Key, definition.DefinitionVersion),
                    out var row);
                var currentValue = row?.CurrentValue ?? 0L;
                var completed = row?.CompletedAt.HasValue == true;
                var visible = !definition.IsHidden || completed;
                return new AchievementView(
                    definition.Key,
                    definition.DefinitionVersion,
                    visible ? definition.Name : "Hidden Achievement",
                    visible ? definition.Description : "Complete its hidden requirement to reveal this achievement.",
                    visible ? definition.Category : "Hidden",
                    definition.ScopeType,
                    visible ? definition.StatisticKey : "hidden",
                    visible ? currentValue : 0L,
                    visible ? definition.TargetValue : 1L,
                    visible ? LifetimeProgressionPolicy.ProgressPermille(currentValue, definition.TargetValue) : 0,
                    completed,
                    row?.CompletedAt,
                    definition.IsHidden,
                    visible,
                    visible ? definition.IconKey : "achievement.hidden.v1",
                    definition.DisplayOrder);
            })
            .ToList();

        var accountAchievements = BuildAchievements(LifetimeProgressionScope.Account, context.UserId);
        var characterAchievements = BuildAchievements(LifetimeProgressionScope.Character, context.Character.Id);
        var allAchievements = accountAchievements.Concat(characterAchievements).ToList();
        var definitionsByKey = achievementDefinitions.ToDictionary(
            item => $"{item.Key}|{item.DefinitionVersion}",
            StringComparer.Ordinal);
        var pendingUnlocks = progressRows
            .Where(item => item.CompletedAt.HasValue && !item.UnlockAnnouncedAt.HasValue)
            .Where(item => item.ScopeType == LifetimeProgressionScope.Account
                || (item.ScopeType == LifetimeProgressionScope.Character && item.ScopeId == context.Character.Id))
            .Select(item =>
            {
                definitionsByKey.TryGetValue($"{item.AchievementKey}|{item.DefinitionVersion}", out var definition);
                return definition is null
                    ? null
                    : new AchievementUnlockView(
                        definition.Key,
                        definition.DefinitionVersion,
                        definition.Name,
                        definition.Description,
                        definition.Category,
                        definition.ScopeType,
                        definition.IconKey,
                        item.CompletedAt!.Value);
            })
            .Where(item => item is not null)
            .Select(item => item!)
            .OrderBy(item => item.CompletedAt)
            .ThenBy(item => item.Key)
            .ToList();
        return new LifetimeProgressionView(
            context.UserId,
            context.Character.Id,
            context.Character.Name,
            BuildStatistics(LifetimeProgressionScope.Account, context.UserId),
            BuildStatistics(LifetimeProgressionScope.Character, context.Character.Id),
            accountAchievements,
            characterAchievements,
            pendingUnlocks,
            allAchievements.Count(item => item.IsCompleted),
            allAchievements.Count(item => item.IsVisible),
            now);
    }
}
