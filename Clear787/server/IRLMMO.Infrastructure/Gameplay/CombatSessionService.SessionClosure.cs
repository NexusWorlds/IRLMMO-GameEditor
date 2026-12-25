using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Dungeons;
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
    private void EnterDefeatPending(
        CombatSessionEntity session,
        IReadOnlyList<CombatParticipantEntity> participants,
        IReadOnlyList<CombatActionEntity> actions,
        DateTimeOffset now)
    {
        if (session.DefeatPendingAt.HasValue) return;

        session.DefeatPendingAt = now;
        session.ReleaseAvailableAt = now;
        session.AutoReleaseAt = now.Add(CombatDefeatReleasePolicy.AutomaticReleaseDelay);
        session.ResultCode = "party_downed_pending_release";
        session.NextSimulationAt = session.AutoReleaseAt.Value;

        foreach (var action in actions.Where(item => item.Status is CombatActionStatus.Committed or CombatActionStatus.Queued))
        {
            action.Status = CombatActionStatus.Cancelled;
            action.RejectionCode = "combat_defeat_pending";
            action.ResultJson = JsonSerializer.Serialize(new { cancelledAt = now }, JsonOptions);
            action.UpdatedAt = now;
        }

        foreach (var participant in participants)
        {
            participant.CurrentActionId = null;
            participant.QueuedActionJson = "{}";
            if (participant.Team == "enemies"
                && participant.State is (CombatParticipantState.Committed or CombatParticipantState.Recovering))
            {
                participant.State = CombatParticipantState.Ready;
                participant.ReadyAt = session.AutoReleaseAt.Value;
            }
            if (participant.ParticipantKind == "class_pet"
                && participant.State is not CombatParticipantState.Downed
                    and not CombatParticipantState.Incapacitated)
            {
                participant.State = CombatParticipantState.Withdrawn;
                participant.ReadyAt = session.AutoReleaseAt.Value;
            }
            Touch(participant, now);
        }

        AddEvent(session, "combat_defeat_pending", null, null, string.Empty, new
        {
            defeatPendingAt = session.DefeatPendingAt,
            releaseAvailableAt = session.ReleaseAvailableAt,
            autoReleaseAt = session.AutoReleaseAt
        }, now);
    }

    private async Task CloseSessionAsync(
        CombatSessionEntity session,
        List<CombatParticipantEntity> participants,
        string status,
        string resultCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!CombatSessionStatus.Live.Contains(session.Status)) return;
        session.Status = status;
        session.ResultCode = resultCode;
        session.ClosedAt = now;
        session.NextSimulationAt = now.Add(CombatSessionRetention);
        AddEvent(session, "combat_session_closed", null, null, string.Empty, new { status, resultCode }, now);

        var encounter = await db.CombatEncounters.FirstOrDefaultAsync(item => item.Id == session.EncounterId, cancellationToken);
        if (encounter is not null)
        {
            encounter.Status = CombatEncounterStatus.Completed;
            encounter.UpdatedAt = now;
            encounter.StateVersion++;
        }

        var isRaid = encounter?.ScalingMode == WorldBossFightPolicy.EncounterScalingMode;
        var outcome = CombatOutcomeSnapshot.Empty(status, resultCode);
        if (isRaid)
        {
            outcome = await RecordWorldBossOutcomeAsync(session, participants, now, cancellationToken);
            if(status==CombatSessionStatus.Victory)
                outcome=await StageRankedExperienceAsync(outcome,null,EncounterPrize.Factor(5),session,now,cancellationToken);
        }
        else if (status == CombatSessionStatus.Victory)
        {
            outcome = encounter?.ScalingMode == TestDungeonCombat.ScalingMode
                ? await GrantTestDungeonVictoryRewardsAsync(session, encounter, participants, now, cancellationToken)
                : await GrantVictoryRewardsAsync(session, participants, encounter?.EncounterLevel ?? 1, now, cancellationToken);
        }
        var bossName = BossCombatIdentity.Name(session, () => participants.FirstOrDefault(item => item.Team == "enemies")?.DisplayName);
        if (bossName is not null && status == CombatSessionStatus.Victory)
            outcome = await AddRaidHonorsAsync(session, participants, outcome with { BossName = bossName }, cancellationToken);

        if (outcome.ParticipantRewards.Count > 0)
        {
            AddEvent(session, "combat_rewards_granted", null, null, string.Empty, new
            {
                participantCount = outcome.EligibleParticipantCount,
                classExperienceAwarded = outcome.ParticipantRewards.Sum(item => item.ClassExperienceAwarded),
                bonusExperienceAwarded = outcome.ParticipantRewards.Sum(item => item.BonusExperienceAwarded),
                goldAwarded = outcome.ParticipantRewards.Sum(item => item.GoldAwarded),
                lootQuantity = outcome.ParticipantRewards.SelectMany(item => item.Loot).Where(x=>x.ItemDefinitionId!=Frostlight.Currency).Sum(item => item.Quantity),
                frostlightTokens = outcome.ParticipantRewards.SelectMany(item => item.Loot).Where(x=>x.ItemDefinitionId==Frostlight.Currency).Sum(item => item.Quantity),
                skinningLootQuantity = outcome.ParticipantRewards
                    .SelectMany(item => item.SkinningLoot ?? Array.Empty<CombatRewardItemSnapshot>())
                    .Sum(item => item.Quantity)
            }, now);
        }

        await StageCharacterExitsAsync(session, participants, now, departuresOnly: false, cancellationToken);

        var enemySpawnIds = participants
            .Where(item => item.Team == "enemies" && item.CreatureSpawnId.HasValue)
            .Select(item => item.CreatureSpawnId!.Value)
            .Distinct()
            .ToList();
        if (enemySpawnIds.Count > 0)
        {
            var creatureStates = await db.CreatureSpawnStates
                .Where(item => enemySpawnIds.Contains(item.CreatureSpawnId))
                .ToListAsync(cancellationToken);
            var definitionsBySpawn = await (
                from spawn in db.CreatureSpawns.AsNoTracking()
                join creatureDefinition in db.CreatureDefinitions.AsNoTracking() on spawn.CreatureDefinitionId equals creatureDefinition.Id
                where enemySpawnIds.Contains(spawn.Id)
                select new { spawn.Id, Definition = creatureDefinition })
                .ToDictionaryAsync(item => item.Id, item => item.Definition, cancellationToken);

            foreach (var creatureState in creatureStates)
            {
                if (creatureState.EncounterId is Guid currentId && currentId != session.EncounterId) continue;
                creatureState.EncounterId = null;
                creatureState.TargetCharacterId = null;
                creatureState.AlertStartedAt = null;
                creatureState.PursuitStartedAt = null;
                creatureState.LastSimulatedAt = now;
                if (status == CombatSessionStatus.Victory
                    && definitionsBySpawn.TryGetValue(creatureState.CreatureSpawnId, out var definition))
                {
                    creatureState.CurrentHealth = 0;
                    creatureState.LifeState = CreatureLifeState.Defeated;
                    creatureState.WorldState = CreatureWorldState.Idle;
                    creatureState.DefeatedAt = now;
                    creatureState.DespawnAt = now.AddSeconds(CreatureLifecycleService.DefeatVisibilitySeconds);
                    creatureState.RespawnAt = now.AddSeconds(definition.RespawnSeconds);
                }
                else
                {
                    creatureState.WorldState = CreatureWorldState.Returning;
                }
                creatureState.StateVersion++;
                creatureState.RowVersion++;
                creatureState.UpdatedAt = now;
            }

            foreach (var creatureSpawnId in enemySpawnIds)
            {
                await objectiveTransientCreatureAuthority.StageResolutionAsync(
                    creatureSpawnId, session.Id, status == CombatSessionStatus.Victory, resultCode, now, cancellationToken);
            }
        }

        // Core combat closure is authoritative and must be durable before optional
        // world-event bookkeeping runs. A Slime Bloom phase-transition/reward defect
        // must never strand Android on the final live snapshot with a queued action.
        outcome = ScheduleGroupLoot(session, outcome, isRaid);
        session.OutcomeSnapshotJson = JsonSerializer.Serialize(outcome, JsonOptions);
        await db.SaveChangesAsync(cancellationToken);
        if (isRaid && status == CombatSessionStatus.Victory)
        {
            var loot = outcome.ParticipantRewards.SelectMany(item => item.Loot).ToArray();
            logger.LogInformation(
                "World boss rewards saved for {FightId}. Humans {Humans}, Gold {Gold}, items {Items}, mailed {Mailed}.",
                session.EncounterId, outcome.EligibleParticipantCount, outcome.ParticipantRewards.Sum(item => item.GoldAwarded),
                loot.Sum(item => item.Quantity), loot.Where(item => item.SentToMail).Sum(item => item.Quantity));
        }
        try
        {
            if (status == CombatSessionStatus.Victory)
            {
                await minorWorldEventService.ResolveCombatVictoryAsync(session, participants, outcome, now, cancellationToken);
            }
            else
            {
                await minorWorldEventService.ResolveCombatClosureAsync(session, participants, status, now, cancellationToken);
            }
        }
        catch (Exception worldEventException)
        {
            logger.LogError(
                worldEventException,
                "World-event post-combat resolution failed after core combat closure was committed. Combat remains closed and the event will reconcile from durable state. combatSessionId={CombatSessionId} encounterId={EncounterId} status={Status}",
                session.Id,
                session.EncounterId,
                status);

            // Discard only unsaved post-combat event mutations. The core combat closure,
            // rewards, world-state handoff, and creature defeat/return state were already
            // persisted above and are safe to re-read for the terminal snapshot.
            db.ChangeTracker.Clear();
        }

        // Dungeon combat-socket progression is a second optional post-core-commit concern.
        // Keep it isolated from world-event recovery so either adapter may fail without
        // changing the authoritative combat closure or masking the other's recovery path.
        try
        {
            if (status == CombatSessionStatus.Victory)
            {
                await dungeonEliteEncounterRuntimeAuthority.ResolveCombatVictoryAsync(session, participants, cancellationToken);
            }
            else
            {
                await dungeonEliteEncounterRuntimeAuthority.ResolveCombatClosureAsync(session, cancellationToken);
            }
        }
        catch (Exception dungeonCombatSocketException)
        {
            logger.LogError(
                dungeonCombatSocketException,
                "Dungeon combat-socket post-combat progression failed after core combat closure was committed. Combat remains closed and dungeon progression will reconcile from durable state. combatSessionId={CombatSessionId} encounterId={EncounterId} status={Status}",
                session.Id,
                session.EncounterId,
                status);

            // A terminal combat session is the durable idempotency identity. Discard
            // only unsaved dungeon adapter mutations; normal runtime reconciliation can
            // safely replay the terminal session without double-crediting progression.
            db.ChangeTracker.Clear();
        }
    }

    private async Task StageCharacterExitsAsync(
        CombatSessionEntity session,
        IReadOnlyList<CombatParticipantEntity> participants,
        DateTimeOffset now,
        bool departuresOnly,
        CancellationToken cancellationToken)
    {
        foreach (var participant in participants)
        {
            if (participant.CharacterId is not Guid characterId) continue;

            var departed = participant.State is CombatParticipantState.Retreated or CombatParticipantState.Withdrawn;
            if (departuresOnly && !departed) continue;
            var world = await db.CharacterWorldStates.FirstOrDefaultAsync(item => item.CharacterId == characterId, cancellationToken);
            // A party member may already be exploring or fighting elsewhere when the rest of the party finishes.
            if (world?.ActiveEncounterId is Guid currentEncounter && currentEncounter != session.EncounterId) continue;
            if (departed && world?.ActiveEncounterId != session.EncounterId) continue;

            var classPet = participants.FirstOrDefault(item =>
                item.ParticipantKind == "class_pet"
                && item.OwnerParticipantId == participant.Id);
            // Raid vitals are temporary. Do not persist synchronized health or send a defeated builder to the Veil.
            bool guardian=GuildGuardian(session);
            if(!guardian)await currentVitalsService.StageCombatOutcomeAsync(
                characterId,
                participant.CurrentHealth,
                participant.MaximumHealth,
                participant.CurrentResource,
                participant.MaximumResource,
                classPet?.CurrentHealth ?? 0m,
                classPet?.MaximumHealth ?? 0m,
                ClassCompanionCombatPolicy.ResolveByCombatClass(classPet?.ClassId)?.CompanionId,
                now,
                cancellationToken);

            if (world is null) continue;
            var becomesGhost = !guardian && CombatClosureLifeStatePolicy.BecomesGhost(
                participant.State,
                participant.CurrentHealth);
            if (guardian)
            {
                Guid? destination = null;
                if (Guid.TryParse(ReadStringProperty(session.DifficultyProfileJson, "guildCourt"), out var home)
                    && await db.HomeOccupants.AsNoTracking().AnyAsync(o => o.InstanceId == home
                        && o.CharacterId == characterId && o.LeftAt == null
                        && o.JoinAuthority == IRLMMO.Core.Housing.HomeJoinAuthority.Guild
                        && o.Role == IRLMMO.Core.Housing.HomeOccupantRole.Guest
                        && o.ZoneKey == IRLMMO.Core.Housing.GuildHallPlan.Yard
                        && db.HomeInstances.Any(h => h.Id == home && h.HomeId == o.HomeId
                            && h.State == IRLMMO.Core.Housing.HomeInstanceStatus.Open
                            && h.ActiveFloorPlanDefinitionKey == IRLMMO.Core.Housing.GuildHallPlan.Key)
                        && db.GuildMembers.Any(m => m.GuildId == o.HomeId && m.CharacterId == characterId),
                        cancellationToken)) destination = home;
                GuildRaid.Exit(world, destination);
            }
            else
            {
                world.ActiveEncounterId = null;
                world.WorldState = becomesGhost ? CharacterWorldState.Ghost : CharacterWorldState.Exploring;
            }
            world.LifeState = becomesGhost ? CharacterLifeState.Ghost : CharacterLifeState.Alive;
            world.GhostSince = becomesGhost ? now : null;
            world.VeilGraceExpiresAt = null;
            if (becomesGhost)
            {
                var presence = await presenceStore.GetPresenceAsync(characterId.ToString("D"), cancellationToken);
                world.GhostAnchorLatitude = presence?.Latitude;
                world.GhostAnchorLongitude = presence?.Longitude;
                world.VeilkeeperCalledAt = null;
                world.CalledVeilkeeperLatitude = null;
                world.CalledVeilkeeperLongitude = null;
            }
            else
            {
                world.GhostAnchorLatitude = null;
                world.GhostAnchorLongitude = null;
                world.VeilkeeperCalledAt = null;
                world.CalledVeilkeeperLatitude = null;
                world.CalledVeilkeeperLongitude = null;
            }
            world.StateVersion++;
            world.RowVersion++;
            world.UpdatedAt = now;
            await ProjectPresenceStateAsync(
                characterId,
                world.WorldState,
                null,
                world.LifeState,
                world.GhostSince,
                world.VeilGraceExpiresAt,
                now,
                cancellationToken);
        }
    }

    private static (string Status, string ResultCode)? DetermineOutcome(IReadOnlyList<CombatParticipantEntity> participants)
    {
        var enemiesAlive = participants.Any(item => item.Team == "enemies" && CanReceiveHostileEffect(item));
        if (!enemiesAlive) return (CombatSessionStatus.Victory, "all_enemies_incapacitated");

        var playerCombatants = participants.Where(item => item.Team == "players" && item.ParticipantKind == "character").ToList();
        if (playerCombatants.Count == 0) return (CombatSessionStatus.Abandoned, "no_player_participants");
        if (playerCombatants.All(item => item.State == CombatParticipantState.Retreated))
            return (CombatSessionStatus.Retreated, "party_retreated");
        if (playerCombatants.All(item => item.State is CombatParticipantState.Withdrawn or CombatParticipantState.Retreated))
            return (CombatSessionStatus.Abandoned, "disconnect_grace_expired");
        return null;
    }
}
