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
    public Task<CombatSessionStartResult> JoinOrResumeAsync(
        Guid characterId,
        Guid encounterId,
        DateTimeOffset? requestedAt = null,
        CancellationToken cancellationToken = default) =>
        JoinOrResumeCoreAsync(characterId, encounterId, requestedAt, cascadePartyAutoJoin: true, cancellationToken: cancellationToken);

    // Called only by the server's authored-zone room authority after checking tag, reach and visibility.
    public Task<CombatSessionStartResult> JoinAdventureAsync(Guid characterId, Guid encounterId, Guid spawnId,
        DateTimeOffset now, CancellationToken ct) =>
        JoinOrResumeCoreAsync(characterId,encounterId,now,false,ct,adventureSpawn:spawnId);

    private async Task<CombatSessionStartResult> JoinOrResumeCoreAsync(
        Guid characterId,
        Guid encounterId,
        DateTimeOffset? requestedAt,
        bool cascadePartyAutoJoin,
        CancellationToken cancellationToken,
        WorldBossFighterEntity? admittedRaidMember = null, Guid? adventureSpawn = null)
    {
        var now = requestedAt ?? timeProvider.GetUtcNow();
        var dungeonEliteAccess = await dungeonEliteEncounterRuntimeAuthority.ValidateCharacterForEncounterAsync(
            characterId, encounterId, cancellationToken);
        if (!dungeonEliteAccess.Allowed)
        {
            return new CombatSessionStartResult(false, dungeonEliteAccess.ResultCode, dungeonEliteAccess.Message, null);
        }

        var existingSession = await (
            from joinedParticipant in db.CombatParticipants.AsNoTracking()
            join combatSession in db.CombatSessions.AsNoTracking() on joinedParticipant.CombatSessionId equals combatSession.Id
            where joinedParticipant.CharacterId == characterId
                && combatSession.EncounterId == encounterId
            select new { combatSession.Id, combatSession.Status })
            .FirstOrDefaultAsync(cancellationToken);
        // A live raid rejoin takes the serialized path below so it can repair missing AI seats.
        if (existingSession is not null && (admittedRaidMember is null
            || existingSession.Status is not (CombatSessionStatus.Active or CombatSessionStatus.Preparing)))
        {
            var existing = await BuildSnapshotAsync(existingSession.Id, now, cancellationToken);
            if (HasLeftLiveSession(existing, characterId)) return AlreadyDeparted();
            return existing is null
                ? new CombatSessionStartResult(false, "combat_session_not_found", "The joined combat session could not be restored.", null)
                : new CombatSessionStartResult(true, "combat_session_resumed", "The selected character rejoined the authoritative combat session.", existing);
        }

        var encounter = await db.CombatEncounters.AsNoTracking().FirstOrDefaultAsync(
            item => item.Id == encounterId
                && (item.Status == CombatEncounterStatus.Locked
                    || item.Status == CombatEncounterStatus.CombatPending
                    || item.Status == CombatEncounterStatus.InCombat),
            cancellationToken);
        if (encounter is null)
        {
            return new CombatSessionStartResult(false, "encounter_not_active", "That encounter is no longer available to assist.", null);
        }

        var isAuthoredDungeon = encounter.ScalingMode == IRLMMO.Core.Dungeons.TestDungeonCombat.ScalingMode;
        if(adventureSpawn is Guid taggedSpawn){
            if(!isAuthoredDungeon || encounter.CreatureSpawnId!=taggedSpawn)
                return new(false,"adventure_mismatch","The target is no longer available.",null);
            var seed=await db.CreatureSpawns.AsNoTracking().Where(s=>s.Id==taggedSpawn)
                .Select(s=>s.Seed).SingleOrDefaultAsync(cancellationToken);
            if(seed==null || IRLMMO.Core.Dungeons.TestDungeonCombat.Placement.Read(true,seed)?.AdventureZone!=true)
                return new(false,"adventure_mismatch","The target is not in an adventure zone.",null);
        }
        else if (isAuthoredDungeon && !(await ReadAuthoredDungeonRosterAsync(encounter.CreatureSpawnId, cancellationToken)).Contains(characterId))
            return new(false, "test_dungeon_private", "This encounter is only open to its dungeon roster.", null);

        var isRaid = encounter.ScalingMode == WorldBossFightPolicy.EncounterScalingMode;
        var raidMember = isRaid ? admittedRaidMember ?? await GetWorldBossMemberAsync(encounterId, characterId, cancellationToken) : null;
        if (isRaid && raidMember == null)
            return new(false, "world_boss_not_rostered", "Only players staged at shield drop can enter this fight.", null);

        var sessionId = await db.CombatSessions.AsNoTracking()
            .Where(item => item.EncounterId == encounterId
                && (item.Status == CombatSessionStatus.Preparing || item.Status == CombatSessionStatus.Active))
            .Select(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (sessionId == Guid.Empty)
        {
            if(adventureSpawn.HasValue)return new(false,"adventure_closed","The fight has ended.",null);
            if (isRaid) return new(false, "world_boss_preparing", "The World Boss combat is preparing.", null);
            var started = await StartOrResumeAsync(encounter.InitiatingCharacterId, encounterId, now, cancellationToken);
            if (!started.Success || started.Session is null) return started;
            sessionId = started.Session.CombatSessionId;
        }

        var joinResult = await runtimeRegistry.ExecuteSerializedAsync(sessionId, async () =>
        {
            db.ChangeTracker.Clear();
            var session = await db.CombatSessions.FirstOrDefaultAsync(
                item => item.Id == sessionId
                    && (item.Status == CombatSessionStatus.Preparing || item.Status == CombatSessionStatus.Active),
                cancellationToken);
            if (session is null)
            {
                return new CombatSessionStartResult(false, "combat_session_closed", "That combat session no longer accepts assistance.", null);
            }

            var joinedState = await db.CombatParticipants.AsNoTracking()
                .Where(item => item.CombatSessionId == sessionId && item.CharacterId == characterId)
                .Select(item => item.State).SingleOrDefaultAsync(cancellationToken);
            if (joinedState is not null)
            {
                if (joinedState is CombatParticipantState.Retreated or CombatParticipantState.Withdrawn)
                    return AlreadyDeparted();
                if (raidMember is not null)
                    await EnsureWorldBossCombatAssistantsAsync(sessionId, encounter, raidMember.GroupId, now, cancellationToken);
                var resumed = await BuildSnapshotAsync(sessionId, now, cancellationToken);
                if (HasLeftLiveSession(resumed, characterId)) return AlreadyDeparted();
                return new CombatSessionStartResult(true, "combat_session_resumed", "The selected character already participates in this combat session.", resumed);
            }

            var participantCount = await db.CombatParticipants.AsNoTracking().CountAsync(
                item => item.CombatSessionId == sessionId
                    && (item.ParticipantKind == "character" || item.ParticipantKind == PartyAssistantPolicy.MemberKind)
                    && item.Team == "players",
                cancellationToken);
            var dungeonPlacement=isAuthoredDungeon ? IRLMMO.Core.Dungeons.TestDungeonCombat.Placement.Read(true,
                await db.CreatureSpawns.AsNoTracking().Where(g=>g.Id==encounter.CreatureSpawnId).Select(g=>g.Seed).SingleAsync(cancellationToken)) : null;
            var guildAttempt=dungeonPlacement?.GuildRaid;
            bool guildSync=guildAttempt!=null;
            if (!isRaid && !guildSync && participantCount >= PartyCombatAutoJoinPolicy.MaximumPlayerParticipants)
            {
                return new CombatSessionStartResult(false, "combat_party_full", "This encounter already has the maximum of five player participants.", null);
            }

            var otherLiveSession = await (
                from existingParticipant in db.PresentParticipants()
                join otherSession in db.CombatSessions.AsNoTracking() on existingParticipant.CombatSessionId equals otherSession.Id
                where existingParticipant.CharacterId == characterId
                    && existingParticipant.CombatSessionId != sessionId
                    && (otherSession.Status == CombatSessionStatus.Preparing || otherSession.Status == CombatSessionStatus.Active)
                select otherSession.Id)
                .AnyAsync(cancellationToken);
            if (otherLiveSession)
            {
                return new CombatSessionStartResult(false, "character_already_in_combat", "Finish or leave the current combat session before assisting another encounter.", null);
            }

            var worldState = await db.CharacterWorldStates.FirstOrDefaultAsync(
                item => item.CharacterId == characterId,
                cancellationToken);
            if (worldState is null
                || !string.Equals(CharacterLifeState.Normalize(worldState.LifeState), CharacterLifeState.Alive, StringComparison.Ordinal)
                || string.Equals(CharacterWorldState.Normalize(worldState.WorldState), CharacterWorldState.Ghost, StringComparison.Ordinal))
            {
                return new CombatSessionStartResult(false, "living_character_required", "Only a living character can assist in combat.", null);
            }
            var normalizedWorldState = CharacterWorldState.Normalize(worldState.WorldState);
            if (normalizedWorldState == CharacterWorldState.VeilGrace
                && worldState.VeilGraceExpiresAt is DateTimeOffset graceExpiry
                && graceExpiry > now)
            {
                return new CombatSessionStartResult(false, "veil_grace_blocks_combat", "Veil Grace prevents combat until its protection expires.", null);
            }
            if (guildAttempt is {} raidSite && (normalizedWorldState!=CharacterWorldState.InHome ||
                !await db.HomeOccupants.AsNoTracking().AnyAsync(o=>o.CharacterId==characterId && o.HomeId==raidSite.Guild &&
                    o.InstanceId==worldState.ActiveHomeInstanceId && o.LeftAt==null && o.ZoneKey==IRLMMO.Core.Housing.GuildHallPlan.Yard &&
                    db.GuildMembers.Any(m=>m.CharacterId==characterId && m.GuildId==raidSite.Guild),cancellationToken)))
                return new(false,"guild_raid_left","Return to your guild courtyard to join the raid.",null);
            if (!isRaid && !guildSync && normalizedWorldState != CharacterWorldState.Exploring
                && !(worldState.ActiveEncounterId == encounterId
                    && (normalizedWorldState == CharacterWorldState.EncounterLocked || normalizedWorldState == CharacterWorldState.InCombat)))
            {
                return new CombatSessionStartResult(false, "character_world_state_blocked", "The selected character cannot join combat from its current world state.", null);
            }

            var character = await db.Characters.FirstOrDefaultAsync(item => item.Id == characterId, cancellationToken);
            if (character is null || string.IsNullOrWhiteSpace(character.CurrentClassId))
            {
                return new CombatSessionStartResult(false, "character_class_missing", "The assisting character does not have an active class.", null);
            }
            var classId = CombatDefinitionCatalog.NormalizeClassId(character.CurrentClassId);
            var classProgress = await db.CharacterClasses.FirstOrDefaultAsync(
                item => item.CharacterId == characterId && item.ClassId == classId,
                cancellationToken);
            var classDefinition = await db.ClassDefinitions.AsNoTracking().FirstOrDefaultAsync(
                item => item.Id == classId && item.IsEnabled,
                cancellationToken);
            if (classProgress is null || classDefinition is null)
            {
                return new CombatSessionStartResult(false, "class_progression_missing", "The assisting character's class progression is incomplete.", null);
            }
            if (isRaid && !WorldBossFightPolicy.MeetsLevelRequirement(classProgress.Level))
                return new(false, "level_required", WorldBossFightPolicy.LevelRequiredMessage, null);

            var developmentLevel = await db.CharacterClasses.AsNoTracking()
                .Where(item => item.CharacterId == characterId)
                .Select(item => (int?)item.Level)
                .MaxAsync(cancellationToken)
                ?? classProgress.Level;
            developmentLevel = Math.Max(classProgress.Level, developmentLevel);

            var equipped = await (
                from equipment in db.CharacterEquipment.AsNoTracking()
                join inventory in db.InventoryItems.AsNoTracking() on equipment.InventoryItemId equals inventory.Id
                join definition in db.ItemDefinitions.AsNoTracking() on inventory.ItemDefinitionId equals definition.Id
                where equipment.CharacterId == characterId
                select new EquippedStatRow(
                    definition.BaseStats,
                    inventory.InstanceStats,
                    equipment.SlotType,
                    definition.ItemType,
                    definition.WeaponDamageMin,
                    definition.WeaponDamageMax,
                    definition.WeaponDamageType,
                    definition.Category,
                    definition.WeaponHandedness))
                .ToListAsync(cancellationToken);
            var talentProjection = await talentProjectionService.BuildForClassAsync(
                classProgress.Id,
                guildSync ? encounter.EncounterLevel : dungeonPlacement?.SyncLevel>0 ? classProgress.Level : Math.Min(classProgress.Level, encounter.EncounterLevel),
                cancellationToken);
            if (string.Equals(classId, "warlock", StringComparison.OrdinalIgnoreCase)
                && !WarlockTalentCombatPolicy.HasDoctrine(talentProjection.ClassEngineRules))
            {
                return new CombatSessionStartResult(
                    false,
                    "warlock_doctrine_required",
                    "Choose Crimson Doctrine or Bound Dominion before assisting combat as a Warlock.",
                    null);
            }
            var activeTimedEffects = await characterTimedEffectService.GetActiveAsync(characterId, now, cancellationToken);
            var stats = CombatStatAuthority.Build(new CombatStatBuildRequest(
                classId,
                guildSync ? encounter.EncounterLevel : classProgress.Level,
                encounter.EncounterLevel,
                classDefinition.BaseStats,
                classProgress.GrowthAllocationsJson,
                equipped.Select(item => (item.BaseStatsJson, item.InstanceStatsJson)),
                PassiveStatsJson: talentProjection.PassiveStatsJson,
                TemporaryStatsJson: ConsumableTimedEffectPolicy.BuildTemporaryStatsJson(activeTimedEffects.Select(item => item.StateJson)),
                EquippedWeapons: BuildEquippedWeaponProfiles(equipped),
                CharacterDevelopmentLevel: guildSync ? encounter.EncounterLevel : developmentLevel,
                TalentRulesJson: talentProjection.ClassEngineRulesJson, DungeonSyncLevel: dungeonPlacement?.SyncLevel??0));
            var loadout = CombatLoadoutStoragePolicy.ReadOrStarter(
                classProgress.CombatLoadoutJson,
                classId,
                classProgress.CombatLoadoutVersion);
            var effectiveLoadout = await ResolveEffectiveTalentLoadoutAsync(
                classProgress,
                classId,
                loadout,
                talentProjection,
                cancellationToken);
            if (!effectiveLoadout.Success || effectiveLoadout.Loadout is null)
            {
                return new CombatSessionStartResult(
                    false,
                    "mentor_talent_loadout_unavailable",
                    "The assisting character's mentored talent projection cannot provide three eligible combat abilities.",
                    null);
            }
            loadout = effectiveLoadout.Loadout;
            var entryVitals = await currentVitalsService.PrepareForCombatAsync(
                characterId,
                stats,
                talentProjection,
                now,
                cancellationToken);
            if (entryVitals.CurrentHealth <= 0m)
            {
                return new CombatSessionStartResult(
                    false,
                    "character_health_depleted",
                    "Recover Health or receive out-of-combat healing before assisting combat.",
                    null);
            }
            var partyContextAtJoin = await partyCombatContextService.GetForCharacterAsync(
                characterId,
                cancellationToken);
            var participantId = Guid.NewGuid();
            var maximumHealth = entryVitals.MaximumHealth;
            var maximumResource = entryVitals.MaximumResource;
            var participant = new CombatParticipantEntity
            {
                Id = participantId,
                CombatSessionId = sessionId,
                ParticipantKind = "character",
                Team = "players",
                CharacterId = characterId,
                PartyIdAtJoin = raidMember?.GroupId ?? partyContextAtJoin?.PartyId,
                DisplayName = character.Name,
                VisualAssetKey = "character.avatar",
                ClassId = classId,
                ActualLevel = stats.ActualLevel,
                EffectiveLevel = stats.EffectiveLevel,
                FormationLine = StartsInFrontLine(classId) ? CombatFormationLine.Front : CombatFormationLine.Rear,
                State = CombatParticipantState.Ready,
                CurrentHealth = entryVitals.CurrentHealth,
                MaximumHealth = maximumHealth,
                CurrentResource = entryVitals.CurrentResource,
                MaximumResource = maximumResource,
                StatSnapshotJson = JsonSerializer.Serialize(stats, JsonOptions),
                ResourceStateJson = JsonSerializer.Serialize(new { resourceKey = DarkKnightCorruptionPolicy.IsDarkKnight(classId) ? DarkKnightCorruptionPolicy.ResourceKey : (ManaClassResourcePolicy.UsesMana(classId) ? "mana" : "none") }, JsonOptions),
                ClassEngineStateJson = BuildClassEngineState(
                    classId,
                    maximumResource,
                    entryVitals.CurrentResource,
                    talentProjection.ClassEngineRules,
                    equipped),
                LoadoutSnapshotJson = JsonSerializer.Serialize(loadout, JsonOptions),
                CooldownsJson = "{}",
                QueuedActionJson = "{}",
                ReadyAt = now,
                JoinedAt = now,
                UpdatedAt = now,
                StateVersion = 1
            };
            db.CombatParticipants.Add(participant);

            var enemies = await db.CombatParticipants
                .Where(item => item.CombatSessionId == sessionId && item.Team == "enemies")
                .ToListAsync(cancellationToken);
            foreach (var enemy in enemies)
            {
                db.CombatAttention.Add(new CombatAttentionEntity
                {
                    CombatSessionId = sessionId,
                    EnemyParticipantId = enemy.Id,
                    TargetParticipantId = participantId,
                    Score = 0.1m,
                    UpdatedAt = now
                });
            }

            AddClassCompanionParticipantIfEligible(
                session,
                participant,
                stats,
                talentProjection,
                entryVitals.ClassPetCompanionId,
                classProgress.ClassCompanionStateJson,
                now,
                entryVitals.ClassPetCurrentHealth);
            await ImportCharacterTimedEffectsAsync(session, participant, now, cancellationToken);

            if (guildSync)
            {
                if (!Guid.TryParse(ReadStringProperty(session.DifficultyProfileJson, "guildCourt"), out var court) ||
                    !GuildRaid.Enter(worldState, court, encounterId))
                {
                    db.ChangeTracker.Clear();
                    return new(false, "guild_raid_left", "Return to the guild courtyard to join this raid.", null);
                }
            }
            else
            {
                worldState.WorldState = CharacterWorldState.InCombat;
                worldState.ActiveEncounterId = encounterId;
            }
            worldState.StateVersion = Math.Max(1, worldState.StateVersion + 1);
            worldState.RowVersion = Math.Max(1, worldState.RowVersion + 1);
            worldState.UpdatedAt = now;
            session.StateVersion = Math.Max(1, session.StateVersion + 1);
            session.UpdatedAt = now;
            AddEvent(session, "participant_joined", participantId, null, string.Empty, new
            {
                characterId,
                characterName = character.Name,
                actualLevel = stats.ActualLevel,
                effectiveLevel = stats.EffectiveLevel,
                mentorSynchronized = stats.MentorSynchronized,
                lateJoinDidNotRaiseEncounter = true
            }, now);

            await db.SaveChangesAsync(cancellationToken);
            await ProjectPresenceStateAsync(
                characterId,
                CharacterWorldState.InCombat,
                encounterId,
                CharacterLifeState.Alive,
                null,
                null,
                now,
                cancellationToken);
            if (raidMember is not null)
                await EnsureWorldBossCombatAssistantsAsync(sessionId, encounter, raidMember.GroupId, now, cancellationToken);
            else if (!isAuthoredDungeon)
                await EnsurePartyAssistantCombatParticipantsAsync(sessionId, encounter, now, cancellationToken);
            if (!isAuthoredDungeon) runtimeRegistry.Track(sessionId, session.NextSimulationAt);
            var joined = await BuildSnapshotAsync(sessionId, now, cancellationToken);
            if (joined is not null) await notifier.PublishSnapshotAsync(joined, cancellationToken);
            return new CombatSessionStartResult(true, "combat_assistance_joined", "The selected character joined the authoritative combat session without changing its locked difficulty.", joined);
        });

        if (!isRaid && cascadePartyAutoJoin && joinResult.Success && joinResult.ResultCode == "combat_assistance_joined")
        {
            var autoJoinCandidates = await partyCombatAutoJoinService.FindCandidatesAsync(characterId, now, cancellationToken);
            foreach (var candidate in autoJoinCandidates)
            {
                if (candidate.CharacterId == characterId) continue;
                var autoJoin = await JoinOrResumeCoreAsync(
                    candidate.CharacterId, encounterId, now, cascadePartyAutoJoin: false, cancellationToken: cancellationToken);
                logger.LogInformation(
                    "Party proximity combat cascade evaluated. encounterId={EncounterId} triggeringCharacterId={TriggeringCharacterId} candidateCharacterId={CandidateCharacterId} distanceMeters={DistanceMeters:F2} success={Success} resultCode={ResultCode}",
                    encounterId, characterId, candidate.CharacterId, candidate.DistanceMeters, autoJoin.Success, autoJoin.ResultCode);
                if (autoJoin.Success)
                    await partyRealtimeNotifier.NotifyPartyStateChangedAsync(
                        [candidate.UserId], candidate.PartyId, "party_combat_auto_joined", cancellationToken);
            }
            var refreshed = await BuildSnapshotAsync(sessionId, now, cancellationToken);
            return joinResult with { Session = refreshed ?? joinResult.Session };
        }

        return joinResult;
    }

    public async Task<CombatSessionSnapshot?> GetActiveForCharacterAsync(
        Guid characterId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = await (
            from participant in db.PresentParticipants()
            join session in db.CombatSessions.AsNoTracking() on participant.CombatSessionId equals session.Id
            where participant.CharacterId == characterId
                && (session.Status == CombatSessionStatus.Preparing || session.Status == CombatSessionStatus.Active)
            orderby session.StartedAt descending
            select session.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return sessionId == Guid.Empty
            ? null
            : await BuildSnapshotAsync(sessionId, timeProvider.GetUtcNow(), cancellationToken);
    }

    public async Task<CombatSessionSnapshot?> GetSessionAsync(
        Guid combatSessionId,
        Guid characterId,
        CancellationToken cancellationToken = default)
    {
        // BuildSnapshotAsync enforces membership in its first database query.
        var snapshot = await BuildSnapshotAsync(combatSessionId, timeProvider.GetUtcNow(), cancellationToken, characterId);
        return HasLeftLiveSession(snapshot, characterId) ? null : snapshot;
    }

    private static bool HasLeftLiveSession(CombatSessionSnapshot? snapshot, Guid characterId) =>
        snapshot is not null && CombatSessionStatus.Live.Contains(snapshot.Status)
        && snapshot.Participants.Any(item => item.CharacterId == characterId &&
            item.State is CombatParticipantState.Retreated or CombatParticipantState.Withdrawn);

    private static CombatSessionStartResult AlreadyDeparted() =>
        new(false, "encounter_not_active", "This character has already left the encounter.", null);

}
