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
    public async Task AdvanceAsync(Guid combatSessionId, CancellationToken cancellationToken = default, bool scheduledOnly = false)
    {
        var queuedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        await runtimeRegistry.ExecuteSerializedAsync(combatSessionId, async () =>
        {
            CombatMetrics.RecordWait(queuedAt);
            var now = timeProvider.GetUtcNow();
            // A command or disconnect may have changed the deadline during lock acquisition.
            if (scheduledOnly && (!runtimeRegistry.TryGetDueTime(combatSessionId, out var scheduledAt) || scheduledAt > now))
                return;
            // Read fresh tracked entities on every advance under the per-session lock.
            var rows = await CombatQueries.AdvanceQuery(db, combatSessionId).ToListAsync(cancellationToken);
            var frame = rows.FirstOrDefault();
            var session = frame?.Session;
            if (session?.ResultCode == GroupLootOffer.PendingResultCode)
            {
                await ResolveGroupLootAsync(session, now, cancellationToken);
                return;
            }
            if (session is null || !CombatSessionStatus.Live.Contains(session.Status))
            {
                runtimeRegistry.Remove(combatSessionId);
                return;
            }

            var participants = rows.Where(r=>r.Participant != null).Select(r=>r.Participant!).ToList();

            if (session.DefeatPendingAt.HasValue)
            {
                session.AutoReleaseAt ??= session.DefeatPendingAt.Value.Add(CombatDefeatReleasePolicy.AutomaticReleaseDelay);
                if (CombatDefeatReleasePolicy.ShouldAutoRelease(session, now))
                {
                    await CloseSessionAsync(session, participants, CombatSessionStatus.Defeat, "automatic_release_to_veil", now, cancellationToken);
                    session.SimulationTick++;
                    session.LastSimulatedAt = now;
                    session.StateVersion++;
                    session.UpdatedAt = now;
                    await db.SaveChangesAsync(cancellationToken);
                    runtimeRegistry.Remove(session.Id);
                    var automaticSnapshot = await BuildSnapshotAsync(session.Id, now, cancellationToken);
                    if (automaticSnapshot is not null) await notifier.PublishSnapshotAsync(automaticSnapshot, cancellationToken);
                    return;
                }

                session.NextSimulationAt = session.AutoReleaseAt ?? now.AddSeconds(1);
                runtimeRegistry.Track(session.Id, session.NextSimulationAt);
                return;
            }

            if (CombatRecoveryPolicy.IsStalled(session, now))
            {
                await CloseStalledSessionAsync(session, participants, now, cancellationToken);
                return;
            }

            var actions = frame!.HasActions ? await db.CombatActions
                .Where(item => item.CombatSessionId == combatSessionId
                    && (item.Status == CombatActionStatus.Committed || item.Status == CombatActionStatus.Queued))
                .OrderBy(item => item.Sequence)
                .ToListAsync(cancellationToken) : [];
            var statuses = frame.HasStatuses ? await db.CombatStatusEffects
                .Where(item => item.CombatSessionId == combatSessionId)
                .ToListAsync(cancellationToken) : [];
            var attention = frame.HasAttention ? await db.CombatAttention
                .Where(item => item.CombatSessionId == combatSessionId)
                .ToListAsync(cancellationToken) : [];
            var hunter = HunterProductionAbilityCatalog.Abilities(now).ToArray();
            var warrior = WarriorProductionAbilityCatalog.Abilities(now).ToArray();
            var priest = PriestProductionAbilityCatalog.Abilities(now).ToArray();
            var warlock = WarlockProductionAbilityCatalog.Abilities(now).ToArray();
            var abilityIds = actions.Select(item => item.AbilityId)
                .Concat(new[] { frame.Fallback, frame.Special })
                .Concat(ResolveParticipantEnemyAbilityIds(participants))
                .Concat(hunter.Select(item => item.Id))
                .Concat(warrior.Select(item => item.Id))
                .Concat(priest.Select(item => item.Id))
                .Concat(warlock.Select(item => item.Id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (IsHollowMarshalCombat(session)) abilityIds.Add(HollowMarshalCombatPolicy.OrderAbilityId);
            if (IsCinderbackCombat(session)) abilityIds.Add(WorldBossFightPolicy.EruptionAbilityId);
            var abilities = await db.AbilityDefinitions.AsNoTracking()
                .Where(item => abilityIds.Contains(item.Id) && item.IsEnabled)
                .ToDictionaryAsync(item => item.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
            EnsureCatalogDefinitions(abilities, now, hunter, warrior, priest, warlock);

            var changed = ApplyPassiveResourceRecovery(participants, session.LastSimulatedAt, now);
            changed |= ExpireStatuses(session, participants, statuses, attention, now);
            changed |= ProcessHollowMarshalEnrage(session, participants, actions, now);
            foreach (var action in actions.Where(item => item.Status == CombatActionStatus.Committed && !item.ResolvesAt.HasValue))
            {
                CombatRecoveryPolicy.Cancel(action, "missing_resolution_time", now);
                changed = true;
            }
            changed |= ResolveWarlockCommittedChannelTicks(session, actions, abilities, participants, statuses, attention, now);

            // Resolve earlier commitments first, even when a delayed tick makes both due at once.
            var due = actions.Where(item => item.Status == CombatActionStatus.Committed && item.ResolvesAt <= now)
                .OrderBy(item => item.ResolvesAt).ThenBy(item => item.Sequence).ToList();
            foreach (var action in due)
            {
                if (action.Status != CombatActionStatus.Committed) continue;
                if (Frostlight.Scripted(action.AbilityId) && IsKragthorn(session)) continue;
                if (action.ClientActionId.StartsWith("rotation:",StringComparison.Ordinal) && DungeonPattern(session)!=null
                    && participants.Any(p=>p.Id==action.ActorParticipantId&&p.Team=="enemies")) continue;
                if (action.ClientActionId.StartsWith("guardian:", StringComparison.Ordinal) && GuildGuardian(session)
                    && participants.Any(p=>p.Id==action.ActorParticipantId && p.Team=="enemies")) continue;
            // Angel owns the resolution deadlines and raid targets of these casts.
                if (IsWorldBossCombat(session) && ReadStringProperty(session.DifficultyProfileJson, "worldBossKey") == AngelCombatPolicy.Key
                    && AngelCombatPolicy.IsScriptedAbility(action.AbilityId)) continue;
                if (!abilities.TryGetValue(action.AbilityId, out var ability))
                {
                    CombatRecoveryPolicy.Cancel(action, "ability_definition_missing", now);
                    changed = true;
                    continue;
                }
                ResolveCommittedAction(session, action, ability, participants, statuses, attention, now);
                changed = true;
            }

            foreach (var participant in participants)
            {
                if (CombatRecoveryPolicy.RepairCommitment(participant, actions, now))
                {
                    Touch(participant, now);
                    changed = true;
                }
                if (participant.State == CombatParticipantState.Recovering && participant.ReadyAt <= now)
                {
                    participant.State = CombatParticipantState.Ready;
                    participant.CurrentActionId = null;
                    Touch(participant, now);
                    changed = true;
                }
                if (participant.DisconnectGraceExpiresAt.HasValue
                    && participant.DisconnectGraceExpiresAt.Value <= now
                    && participant.State is not CombatParticipantState.Downed
                        and not CombatParticipantState.Incapacitated
                        and not CombatParticipantState.Retreated
                        and not CombatParticipantState.Withdrawn)
                {
                    participant.State = CombatParticipantState.Withdrawn;
                    participant.CurrentActionId = null;
                    participant.QueuedActionJson = "{}";
                    Touch(participant, now);
                    AddEvent(session, "disconnect_grace_expired", participant.Id, null, string.Empty, new { }, now);
                    changed = true;
                }
            }

            // Accepted Phase 12.2A.1 source-contract compatibility:
            // ProcessEncounterMechanicsAsync(session, participants, attention, now, cancellationToken)
            changed |= await ProcessEncounterMechanicsAsync(session, participants, statuses, attention, now, cancellationToken);

            changed |= await AdvanceAngelAsync(session, participants, actions, statuses, attention, now, cancellationToken);
            if (IsKragthorn(session))
                changed |= await AdvanceFrostlight(session,participants,actions,statuses,attention,abilities,now,cancellationToken);
            if(DungeonPattern(session) is {} rotation)
                changed |= await AdvanceRotation(rotation,session,participants,actions,statuses,attention,now,cancellationToken);
            if(GuildGuardian(session))
                changed |= await AdvanceGuardian(session,participants,actions,statuses,attention,now,cancellationToken);
            var preAiOutcome = DetermineOutcome(participants);
            if (preAiOutcome is null)
            {
                await StageCharacterExitsAsync(session, participants, now, departuresOnly: true, cancellationToken);
            }
            if (preAiOutcome is not null)
            {
                await CloseSessionAsync(session, participants, preAiOutcome.Value.Status, preAiOutcome.Value.ResultCode, now, cancellationToken);
                changed = true;
            }
            else if (CombatDefeatReleasePolicy.ShouldEnterDefeatPending(participants))
            {
                EnterDefeatPending(session, participants, actions, now);
                changed = true;
            }

            if (!CombatSessionStatus.Live.Contains(session.Status) || session.DefeatPendingAt.HasValue)
            {
                var elapsedBeforeAi = Math.Max(1, (long)Math.Ceiling((now - session.LastSimulatedAt).TotalMilliseconds / Math.Max(1, session.SimulationStepMilliseconds)));
                session.SimulationTick += elapsedBeforeAi;
                session.LastSimulatedAt = now;
                session.StateVersion++;
                session.UpdatedAt = now;
                if (session.DefeatPendingAt.HasValue)
                {
                    session.NextSimulationAt = session.AutoReleaseAt ?? now.AddSeconds(1);
                    runtimeRegistry.Track(session.Id, session.NextSimulationAt);
                }
                else
                {
                    TrackClosedSession(session);
                }
                if (changed || db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(cancellationToken);
                var earlySnapshot = await BuildSnapshotAsync(session.Id, now, cancellationToken);
                if (earlySnapshot is not null) await notifier.PublishSnapshotAsync(earlySnapshot, cancellationToken);
                return;
            }

            changed |= ProcessQueuedActions(session, participants, actions, statuses, attention, abilities, now, cancellationToken);

            changed |= await ProcessPartyAssistantTurnsAsync(session, participants, actions, statuses, attention, abilities, now, cancellationToken);

            changed |= await ProcessCompanionTurnsAsync(session, participants, actions, statuses, attention, abilities, now, cancellationToken);

            changed |= await ProcessEnemyTurnsAsync(session, participants, actions, statuses, attention, abilities, now, cancellationToken);

            var outcome = DetermineOutcome(participants);
            if (outcome is not null)
            {
                await CloseSessionAsync(session, participants, outcome.Value.Status, outcome.Value.ResultCode, now, cancellationToken);
                changed = true;
            }

            var elapsed = Math.Max(1, (long)Math.Ceiling((now - session.LastSimulatedAt).TotalMilliseconds / Math.Max(1, session.SimulationStepMilliseconds)));
            session.SimulationTick += elapsed;
            session.LastSimulatedAt = now;
            session.StateVersion++;
            session.UpdatedAt = now;
            if (CombatSessionStatus.Live.Contains(session.Status))
            {
                session.NextSimulationAt = CalculateNextSimulation(session, now, participants, actions, statuses);
                runtimeRegistry.Track(session.Id, session.NextSimulationAt);
            }
            else
            {
                TrackClosedSession(session);
            }

            if (changed || db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(cancellationToken);
            var snapshot = await ProjectSnapshotAsync(session.Id, now, cancellationToken, null, true, session);
            if (snapshot is not null) await notifier.PublishSnapshotAsync(snapshot, cancellationToken);
        });
    }

}
