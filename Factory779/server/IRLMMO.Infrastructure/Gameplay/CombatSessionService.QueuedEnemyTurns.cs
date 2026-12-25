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
    private bool ProcessQueuedActions(
        CombatSessionEntity session,
        List<CombatParticipantEntity> participants,
        List<CombatActionEntity> actions,
        List<CombatStatusEffectEntity> statuses,
        List<CombatAttentionEntity> attention,
        Dictionary<string, AbilityDefinitionEntity> abilities,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var changed = false;
        foreach (var participant in participants.Where(item => item.State == CombatParticipantState.Ready
                     && item.ReadyAt <= now && !AngelCombatPolicy.Stunned(statuses, item.Id, now)
                     && !IsEmptyObject(item.QueuedActionJson)).ToList())
        {
            var queued = Deserialize<QueuedActionState>(participant.QueuedActionJson);
            var action = queued is null ? null : actions.FirstOrDefault(item => item.Id == queued.ActionId
                && item.ActorParticipantId == participant.Id && item.Status == CombatActionStatus.Queued);
            if (queued?.Command is null || action is null || !abilities.TryGetValue(action.AbilityId, out var ability))
            {
                if (action is not null) CombatRecoveryPolicy.Cancel(action, "queued_action_invalid", now);
                participant.QueuedActionJson = "{}";
                Touch(participant, now);
                changed = true;
                continue;
            }
            if (!CombatTempoPolicy.IsReady(ReadCooldowns(participant.CooldownsJson), ability.Id, now)) continue;
            var target = participants.FirstOrDefault(item => item.Id == action.TargetParticipantId);
            if ((ValidateTarget(participant, target, ability, participants)
                ?? ValidateRequestedLine(participant, target, ability, queued.Command.RequestedLine)
                ?? ValidateClassEnginePrerequisite(session, participant, target, ability, statuses, now)) is not null)
            {
                action.Status = CombatActionStatus.Cancelled;
                action.RejectionCode = "queued_target_invalid";
                action.UpdatedAt = now;
                participant.QueuedActionJson = "{}";
                Touch(participant, now);
                AddEvent(session, "queued_action_cancelled", participant.Id, target?.Id, ability.Id, new { actionId = action.Id }, now);
            }
            else
            {
                participant.QueuedActionJson = "{}";
                CommitAction(session, participant, action, ability, target, statuses, now);
            }
            changed = true;
        }
        return changed;
    }

    private async Task<bool> ProcessEnemyTurnsAsync(
        CombatSessionEntity session,
        List<CombatParticipantEntity> participants,
        List<CombatActionEntity> actions,
        List<CombatStatusEffectEntity> statuses,
        List<CombatAttentionEntity> attention,
        Dictionary<string, AbilityDefinitionEntity> abilities,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var changed = false;
        if (IsWorldBossCombat(session) && abilities.TryGetValue(WorldBossFightPolicy.EruptionAbilityId, out var eruption))
        {
            var boss = participants.FirstOrDefault(item => IsCinderbackActor(session, item) && CanReceiveHostileEffect(item)
                && WorldBossFightPolicy.CanStartEruption(item, ReadCooldowns(item.CooldownsJson)));
            if (boss is not null)
            {
                if (actions.FirstOrDefault(action => action.Id == boss.CurrentActionId
                        && action.Status == CombatActionStatus.Committed) is { } previous)
                    CombatRecoveryPolicy.Cancel(previous, "superseded_by_eruption", now);
                await CommitEnemyActionAsync(session, boss, eruption, null, actions, statuses, now, cancellationToken);
                changed = true;
            }
        }

        foreach (var enemy in participants.Where(item => item.Team == "enemies" && item.State == CombatParticipantState.Ready
                     && item.ReadyAt <= now
                     && !AngelCombatPolicy.IsOrb(item) && !Frostlight.Add(item) && !IsKragthorn(session) && !GuildGuardian(session) && DungeonPattern(session)==null
                     && !CombatEncounterMechanicPolicy.IsManagedResourceReliefTargetParticipant(session.ObjectiveJson, item.Id)
                     && !CombatEncounterMechanicPolicy.IsActiveConcurrentTargetParticipant(session.ObjectiveJson, item.Id, now)).ToList())
        {
            var enemyLoadout = Deserialize<EnemyLoadout>(enemy.LoadoutSnapshotJson) ?? new EnemyLoadout("enemy_basic_strike", "enemy_heavy_tell");
            var cooldowns = ReadCooldowns(enemy.CooldownsJson);
            var isMarshal = IsHollowMarshalActor(session, enemy);
            if (isMarshal
                && HollowMarshalCombatPolicy.CanIssueOrder(session.StartedAt, cooldowns, now)
                && abilities.TryGetValue(HollowMarshalCombatPolicy.OrderAbilityId, out var order))
            {
                await CommitEnemyActionAsync(session, enemy, order, enemy, actions, statuses, now, cancellationToken);
                changed = true;
                continue;
            }
            var raidProfile = RaidBossProfile(session, enemy);
            var fallback = raidProfile?.FallbackAbilityId ?? enemyLoadout.FallbackAbilityId;
            var special = raidProfile is null ? enemyLoadout.SpecialAbilityId
                : raidProfile.SelectSpecialAbility(fallback);
            var abilityId = isMarshal
                ? HollowMarshalCombatPolicy.SelectAttack(cooldowns, session.StartedAt, now)
                : CombatTempoPolicy.SelectEnemyAbility(
                    fallback, special, cooldowns, session.SimulationTick, now);
            if (abilityId is null) continue;
            if (!abilities.TryGetValue(abilityId, out var ability)) continue;
            var target = ResolveEnemyTarget(enemy, ability, participants, statuses, attention, session, now);
            if ((isMarshal && ability.Id == HollowMarshalCombatPolicy.StrikeAbilityId)
                || (IsCinderbackActor(session, enemy) && ability.Id == WorldBossFightPolicy.BurstAbilityId))
                target = ResolveWorldBossBurstTarget(session, enemy, target, participants, now);
            if (target is null) continue;

            await CommitEnemyActionAsync(session, enemy, ability, target, actions, statuses, now, cancellationToken);
            changed = true;
        }
        return changed;
    }

    private async Task CommitEnemyActionAsync(
        CombatSessionEntity session, CombatParticipantEntity enemy, AbilityDefinitionEntity ability,
        CombatParticipantEntity? target, List<CombatActionEntity> actions,
        List<CombatStatusEffectEntity> statuses, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var action = new CombatActionEntity
        {
            Id = Guid.NewGuid(),
            CombatSessionId = session.Id,
            ActorParticipantId = enemy.Id,
            TargetParticipantId = target?.Id,
            ClientActionId = $"enemy:{session.SimulationTick}:{enemy.Id:N}",
            AbilityId = ability.Id,
            Status = CombatActionStatus.Accepted,
            Sequence = await NextActionSequenceAsync(session.Id, cancellationToken),
            RequestedAt = now,
            RequestJson = JsonSerializer.Serialize(new { source = "enemy_ai", targetRule = ability.TargetRule }, JsonOptions),
            ResultJson = "{}",
            UpdatedAt = now
        };
        db.CombatActions.Add(action);
        actions.Add(action);
        CommitAction(session, enemy, action, ability, target, statuses, now);
    }

}
