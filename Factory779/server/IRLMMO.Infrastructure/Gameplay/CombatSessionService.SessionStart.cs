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
    public async Task RehydrateRuntimeAsync(CancellationToken cancellationToken = default)
    {
        var live = await db.CombatSessions.AsNoTracking()
            .Where(item => item.Status == CombatSessionStatus.Preparing || item.Status == CombatSessionStatus.Active
                || (item.Status == CombatSessionStatus.Victory && item.ResultCode == GroupLootOffer.PendingResultCode))
            .Select(item => new { item.Id, item.NextSimulationAt })
            .ToListAsync(cancellationToken);
        foreach (var item in live) runtimeRegistry.Track(item.Id, item.NextSimulationAt);
    }

    public async Task<CombatSessionStartResult> StartOrResumeAsync(
        Guid characterId,
        Guid encounterId,
        DateTimeOffset? requestedAt = null,
        CancellationToken cancellationToken = default)
    {
        var now = requestedAt ?? timeProvider.GetUtcNow();
        try
        {
            return await runtimeRegistry.ExecuteEncounterSerializedAsync(
                encounterId,
                () => StartOrResumeCoreAsync(characterId, encounterId, now, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Combat-session creation failed unexpectedly. Releasing the encounter lock. characterId={CharacterId} encounterId={EncounterId}",
                characterId,
                encounterId);
            db.ChangeTracker.Clear();
            try
            {
                await encounterService.ReleaseFailedLockAsync(
                    encounterId,
                    now,
                    "combat_session_exception",
                    cancellationToken);
            }
            catch (Exception releaseException)
            {
                logger.LogError(
                    releaseException,
                    "Combat-session exception cleanup also failed. encounterId={EncounterId}",
                    encounterId);
            }

            return new CombatSessionStartResult(
                false,
                "combat_session_start_failed",
                "The combat session could not start. The creature lock was released; refresh and try again.",
                null);
        }
    }

    private async Task<CombatSessionStartResult> StartOrResumeCoreAsync(
        Guid characterId,
        Guid encounterId,
        DateTimeOffset? requestedAt,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = requestedAt ?? timeProvider.GetUtcNow();
        var existingId = await (
            from combatSession in db.CombatSessions.AsNoTracking()
            join participant in db.CombatParticipants.AsNoTracking() on combatSession.Id equals participant.CombatSessionId
            where combatSession.EncounterId == encounterId && participant.CharacterId == characterId
            select combatSession.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (existingId != Guid.Empty)
        {
            var existing = await BuildSnapshotAsync(existingId, now, cancellationToken);
            if (HasLeftLiveSession(existing, characterId)) return AlreadyDeparted();
            if (existing is not null)
            {
                if (CombatSessionStatus.Live.Contains(existing.Status)) runtimeRegistry.Track(existing.CombatSessionId, now);
                return new CombatSessionStartResult(true, "combat_session_resumed", "The authoritative combat session already exists and was resumed.", existing);
            }
        }

        var encounter = await db.CombatEncounters.FirstOrDefaultAsync(
            item => item.Id == encounterId
                && item.InitiatingCharacterId == characterId
                && (item.Status == CombatEncounterStatus.Locked
                    || item.Status == CombatEncounterStatus.CombatPending
                    || item.Status == CombatEncounterStatus.InCombat),
            cancellationToken);
        if (encounter is null)
        {
            return new CombatSessionStartResult(false, "encounter_not_active", "That encounter is no longer active for the selected character.", null);
        }

        var dungeonEliteAccess = await dungeonEliteEncounterRuntimeAuthority.ValidateCharacterForEncounterAsync(
            characterId, encounterId, cancellationToken);
        if (!dungeonEliteAccess.Allowed)
        {
            return new CombatSessionStartResult(false, dungeonEliteAccess.ResultCode, dungeonEliteAccess.Message, null);
        }

        var worldState = await db.CharacterWorldStates.AsNoTracking()
            .Where(item => item.CharacterId == characterId)
            .Select(item => new { item.LifeState, item.WorldState, item.VeilGraceExpiresAt, item.ActiveHomeInstanceId })
            .FirstOrDefaultAsync(cancellationToken);
        if (worldState is not null
            && GhostWorldPresencePolicy.IsGhost(worldState.LifeState, worldState.WorldState))
        {
            return new CombatSessionStartResult(false, "ghost_cannot_enter_combat", "Ghost players cannot enter combat until revived.", null);
        }
        if (worldState is not null
            && string.Equals(CharacterWorldState.Normalize(worldState.WorldState), CharacterWorldState.VeilGrace, StringComparison.Ordinal)
            && worldState.VeilGraceExpiresAt is DateTimeOffset graceExpiry
            && graceExpiry > now)
        {
            return new CombatSessionStartResult(false, "veil_grace_blocks_combat", "Veil Grace prevents combat until its protection expires.", null);
        }

        var character = await db.Characters.FirstOrDefaultAsync(item => item.Id == characterId, cancellationToken);
        if (character is null || string.IsNullOrWhiteSpace(character.CurrentClassId))
        {
            return new CombatSessionStartResult(false, "character_class_missing", "The selected character does not have an active class.", null);
        }

        var classId = CombatDefinitionCatalog.NormalizeClassId(character.CurrentClassId);
        var progress = await (
            from row in db.CharacterClasses
            join definition in db.ClassDefinitions on row.ClassId equals definition.Id
            where row.CharacterId==characterId && row.ClassId==classId && definition.IsEnabled
            select new
            {
                Class=row, Definition=definition,
                Highest=db.CharacterClasses.Where(p=>p.CharacterId==characterId).Max(p=>(int?)p.Level)
            }).FirstOrDefaultAsync(cancellationToken);
        var classProgress = progress?.Class;
        var classDefinition = progress?.Definition;
        if (classProgress is null || classDefinition is null)
        {
            return new CombatSessionStartResult(false, "class_progression_missing", "The selected character's current class progression is incomplete.", null);
        }
        var developmentLevel = progress!.Highest ?? classProgress.Level;
        developmentLevel = Math.Max(classProgress.Level, developmentLevel);

        var isTestDungeon = encounter.ScalingMode == TestDungeonCombat.ScalingMode;
        var isRaid = encounter.ScalingMode == WorldBossFightPolicy.EncounterScalingMode;
        if (isRaid && !WorldBossFightPolicy.MeetsLevelRequirement(classProgress.Level))
            return new(false, "level_required", WorldBossFightPolicy.LevelRequiredMessage, null);

        var raid = isRaid ? await db.Set<WorldBossFightEntity>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == encounter.Id, cancellationToken) : null;
        var raidMember = isRaid ? await GetWorldBossMemberAsync(encounter.Id, characterId, cancellationToken) : null;
        if (isRaid && (raid?.Status != WorldBossFightPolicy.Active || raidMember == null))
            return new(false, "world_boss_not_rostered", "That World Boss fight is unavailable for this character.", null);

        var links = db.CombatEncounterCreatures.AsNoTracking().Where(x=>x.EncounterId==encounter.Id);
        var ordered = await (
            from link in links.OrderBy(x=>x.SlotNumber)
            join spawn in db.CreatureSpawns on link.CreatureSpawnId equals spawn.Id into spawns
            from spawn in spawns.DefaultIfEmpty()
            join definition in db.CreatureDefinitions on spawn.CreatureDefinitionId equals definition.Id into defs
            from definition in defs.DefaultIfEmpty()
            select new { Spawn=spawn, Definition=definition }).ToListAsync(cancellationToken);
        var creatureRows = new List<CreatureCombatRow>(ordered.Count);
        foreach (var link in ordered)
        {
            if (link.Spawn==null || link.Definition is not {IsEnabled:true} ||
                !(link.Spawn.IsEnabled || isRaid || isTestDungeon))
                return new(false,"creature_not_available","One or more encounter creatures are no longer available.",null);
            creatureRows.Add(new CreatureCombatRow(link.Spawn,link.Definition));
        }
        if (ordered.Count==0)
        {
            creatureRows = await (
                from spawn in db.CreatureSpawns
                join definition in db.CreatureDefinitions on spawn.CreatureDefinitionId equals definition.Id
                where spawn.Id==encounter.CreatureSpawnId && (spawn.IsEnabled || isRaid || isTestDungeon) && definition.IsEnabled
                select new CreatureCombatRow(spawn,definition)).ToListAsync(cancellationToken);
            if (creatureRows.Count==0)
                return new(false,"creature_not_available","One or more encounter creatures are no longer available.",null);
        }
        var creatureRow = creatureRows.First();
        var authoredPlacement = TestDungeonCombat.Placement.Read(isTestDungeon, creatureRow.Spawn.Seed);
        var guildSync=authoredPlacement?.GuildRaid!=null;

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
            guildSync ? encounter.EncounterLevel : authoredPlacement?.SyncLevel>0 ? classProgress.Level : Math.Min(classProgress.Level, encounter.EncounterLevel),
            cancellationToken);
        if (string.Equals(classId, "warlock", StringComparison.OrdinalIgnoreCase)
            && !WarlockTalentCombatPolicy.HasDoctrine(talentProjection.ClassEngineRules))
        {
            return new CombatSessionStartResult(
                false,
                "warlock_doctrine_required",
                "Choose Crimson Doctrine or Bound Dominion before entering combat as a Warlock.",
                null);
        }
        var activeTimedEffects = await characterTimedEffectService.GetActiveAsync(characterId, now, cancellationToken);
        var playerStats = CombatStatAuthority.BuildForEncounterInitiator(new CombatStatBuildRequest(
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
            TalentRulesJson: talentProjection.ClassEngineRulesJson, DungeonSyncLevel: authoredPlacement?.SyncLevel??0));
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
                "The mentored talent projection cannot provide three eligible combat abilities. Update the active-class loadout before entering combat.",
                null);
        }
        loadout = effectiveLoadout.Loadout;
        var entryVitals = await currentVitalsService.PrepareForCombatAsync(
            characterId,
            playerStats,
            talentProjection,
            now,
            cancellationToken);
        if (entryVitals.CurrentHealth <= 0m)
        {
            return new CombatSessionStartResult(
                false,
                "character_health_depleted",
                "Recover Health or receive out-of-combat healing before entering combat.",
                null);
        }

        var archetypeId = string.IsNullOrWhiteSpace(creatureRow.Definition.EncounterArchetypeId)
            ? CombatDefinitionCatalog.ResolveArchetype(creatureRow.Definition.SpeciesKey, creatureRow.Definition.FactionKey)
            : creatureRow.Definition.EncounterArchetypeId.Trim().ToLowerInvariant();
        if (isRaid) archetypeId = WorldBossFightPolicy.EnemyArchetypeId;
        var archetype = await db.EnemyArchetypeDefinitions.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == archetypeId && item.IsEnabled, cancellationToken)
            ?? CombatDefinitionCatalog.EnemyArchetypes(now).First(item =>
                item.Id == (isRaid ? WorldBossFightPolicy.EnemyArchetypeId : "brawler"));
        var profile = Deserialize(archetype.StatProfileJson, new EnemyStatProfile());
        // Phase 8.14A.3.1 intentionally supersedes the Phase 8.10A.3 authored-level
        // rule for ordinary shared world creatures. EncounterLevel is the mentor reference
        // for the encounter, while CreatureLevel is the encounter-locked enemy
        // projection selected from the initiator's Home-distance Range Zone. Objective
        // transients retain their existing Server-authored effective-level override.
        var transientEffectiveLevel = await objectiveTransientCreatureAuthority.GetEffectiveLevelOverrideAsync(
            creatureRow.Spawn.Id, cancellationToken);
        var lockedCreatureLevel = Math.Max(1, encounter.CreatureLevel);
        var worldEventTuning = MinorWorldEventCombatTuningPolicy.Resolve(creatureRow.Definition.Id);
        var enemyCombatLevel = authoredPlacement?.Level ?? MinorWorldEventCombatTuningPolicy.ResolveCombatLevel(
            creatureRow.Definition.Id, encounter.EncounterLevel, lockedCreatureLevel, transientEffectiveLevel);
        var raidBoss = raid is null ? null : WorldBossLobbyRegistry.Resolve(raid.BossKey);
        var raidProfile = raidBoss is null ? null : WorldBossCombatProfiles.For(raidBoss.Key);
        if (raidProfile is { } ownedRaid)
            profile = new(ownedRaid.BaseMultipliers.Health, ownedRaid.BaseMultipliers.PhysicalPower,
                ownedRaid.BaseMultipliers.SpellPower, ownedRaid.BaseMultipliers.Armor, ownedRaid.BaseMultipliers.Healing);
        var balance = EnemyCombatBalancePolicy.Resolve(creatureRow.Definition.Rank, raidBoss?.Key, worldEventTuning.Applies);
        var enemyStats = (authoredPlacement?.ZoneEventMechanic==null?authoredPlacement:null)?.BuildStats(profile.HealthMultiplier, profile.PhysicalPowerMultiplier,
            profile.SpellPowerMultiplier, profile.ArmorMultiplier, profile.HealingMultiplier) ?? CombatStatAuthority.BuildEnemy(
            enemyCombatLevel,
            profile.HealthMultiplier * worldEventTuning.HealthMultiplier,
            profile.PhysicalPowerMultiplier * worldEventTuning.PhysicalPowerMultiplier * balance.AttackPower,
            profile.SpellPowerMultiplier * worldEventTuning.SpellPowerMultiplier * balance.AttackPower,
            profile.ArmorMultiplier * worldEventTuning.ArmorMultiplier * balance.Armor,
            profile.HealingMultiplier * worldEventTuning.HealingMultiplier,
            balance.Resistance);

        // Preserve the accepted parent validator contract while feeding the reusable objective policy.
        var required = creatureRows.Count;

        var session = new CombatSessionEntity
        {
            Id = Guid.NewGuid(),
            EncounterId = encounter.Id,
            Status = CombatSessionStatus.Active,
            EnemyArchetypeId = archetype.Id,
            DifficultyProfileJson = JsonSerializer.Serialize(new
            {
                worldBossKey = raidBoss?.Key,
                dungeonPattern = authoredPlacement?.Pattern,
                guildGuardian = guildSync ? "active" : null,
                guildCourt = guildSync ? worldState?.ActiveHomeInstanceId : null,
                guildPower = guildSync ? authoredPlacement!.Attack : 1m,
                bossName = raidBoss?.Name ?? EncounterBossName(creatureRows, isTestDungeon),
                encounterLevel = encounter.EncounterLevel,
                enemyCombatLevel,
                lockedCreatureLevel,
                creatureAuthoredLevel = creatureRow.Definition.Level,
                objectiveTransientLevelOverride = transientEffectiveLevel.HasValue,
                worldEventLevelMatched = worldEventTuning.Applies,
                worldEventPhase = worldEventTuning.PhaseNumber,
                worldEventHealthMultiplier = worldEventTuning.HealthMultiplier,
                worldEventPhysicalPowerMultiplier = worldEventTuning.PhysicalPowerMultiplier,
                worldEventArmorMultiplier = worldEventTuning.ArmorMultiplier,
                encounter.ScalingMode,
                creatureRank = creatureRow.Definition.Rank,
                creatureRow.Definition.DifficultyProfileId,
                creatureRow.Definition.MinimumEncounterLevel,
                creatureRow.Definition.MaximumEncounterLevel,
                mentorSynchronization = true
            }, JsonOptions),
            ObjectiveJson = CombatEncounterMechanicPolicy.WriteObjective(CombatEncounterMechanicPolicy.DefeatAllEnemies(required)),
            SimulationStepMilliseconds = SimulationStepMilliseconds,
            SimulationTick = 0,
            RandomSeed = BitConverter.ToInt32(sessionSeed(encounter.Id), 0),
            CreatedAt = now,
            StartedAt = now,
            LastSimulatedAt = now,
            NextSimulationAt = now.AddMilliseconds(SimulationStepMilliseconds),
            UpdatedAt = now,
            StateVersion = 1
        };

        var partyContextAtJoin = await partyCombatContextService.GetForCharacterAsync(
            characterId,
            cancellationToken);
        var playerId = Guid.NewGuid();
        var playerMaximumHealth = entryVitals.MaximumHealth;
        var playerMaximumResource = entryVitals.MaximumResource;
        var player = new CombatParticipantEntity
        {
            Id = playerId,
            CombatSessionId = session.Id,
            ParticipantKind = "character",
            Team = "players",
            CharacterId = characterId,
            PartyIdAtJoin = raidMember?.GroupId ?? partyContextAtJoin?.PartyId,
            DisplayName = character.Name,
            VisualAssetKey = "character.avatar",
            ClassId = classId,
            ActualLevel = playerStats.ActualLevel,
            EffectiveLevel = playerStats.EffectiveLevel,
            FormationLine = StartsInFrontLine(classId) ? CombatFormationLine.Front : CombatFormationLine.Rear,
            State = CombatParticipantState.Ready,
            CurrentHealth = entryVitals.CurrentHealth,
            MaximumHealth = playerMaximumHealth,
            CurrentResource = entryVitals.CurrentResource,
            MaximumResource = playerMaximumResource,
            StatSnapshotJson = JsonSerializer.Serialize(playerStats, JsonOptions),
            ResourceStateJson = JsonSerializer.Serialize(new { resourceKey = DarkKnightCorruptionPolicy.IsDarkKnight(classId) ? DarkKnightCorruptionPolicy.ResourceKey : (ManaClassResourcePolicy.UsesMana(classId) ? "mana" : "none") }, JsonOptions),
            ClassEngineStateJson = BuildClassEngineState(
                classId,
                playerMaximumResource,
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

        // Preserve the accepted single-enemy participant construction for the primary
        // encounter creature, then append any additional grouped enemies. This keeps the
        // Phase 8.10/8.14 locked-level contract byte-readable while extending the session
        // to genuine multi-enemy encounters.
        var enemyMaximumHealth = raid == null
            ? Derived(enemyStats, "maximum_health", Math.Max(1, creatureRow.Definition.MaxHealth))
            : raid.MaximumHealth;
        var enemy = new CombatParticipantEntity
        {
            Id = Guid.NewGuid(),
            CombatSessionId = session.Id,
            ParticipantKind = "creature",
            Team = "enemies",
            CreatureSpawnId = creatureRow.Spawn.Id,
            DisplayName = raidBoss?.Name ?? authoredPlacement?.Name ?? creatureRow.Definition.DisplayName,
            VisualAssetKey = creatureRow.Definition.VisualAssetKey,
            ClassId = "enemy",
            ActualLevel = enemyCombatLevel,
            EffectiveLevel = enemyCombatLevel,
            FormationLine = CombatFormationLine.Front,
            State = CombatParticipantState.Ready,
            CurrentHealth = enemyMaximumHealth,
            MaximumHealth = enemyMaximumHealth,
            CurrentResource = 0,
            MaximumResource = 0,
            StatSnapshotJson = JsonSerializer.Serialize(enemyStats, JsonOptions),
            ResourceStateJson = "{}",
            ClassEngineStateJson = "{}",
            LoadoutSnapshotJson = JsonSerializer.Serialize(new EnemyLoadout(raidProfile?.FallbackAbilityId ?? archetype.FallbackAbilityId,
                raidProfile is null ? authoredPlacement?.SpecialAbilityId ?? archetype.SpecialAbilityId
                    : raidProfile.SelectSpecialAbility(raidProfile.FallbackAbilityId)), JsonOptions),
            CooldownsJson = "{}",
            QueuedActionJson = "{}",
            ReadyAt = now.AddMilliseconds(raidProfile?.OpeningDelayMilliseconds ?? 1200),
            JoinedAt = now,
            UpdatedAt = now,
            StateVersion = 1
        };

        var enemies = new List<CombatParticipantEntity>(creatureRows.Count) { enemy };
        foreach (var (row, index) in creatureRows.Skip(1).Select((row, index) => (row, index + 1)))
        {
            var rowArchetypeId = string.IsNullOrWhiteSpace(row.Definition.EncounterArchetypeId)
                ? CombatDefinitionCatalog.ResolveArchetype(row.Definition.SpeciesKey, row.Definition.FactionKey)
                : row.Definition.EncounterArchetypeId.Trim().ToLowerInvariant();
            var rowArchetype = await db.EnemyArchetypeDefinitions.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == rowArchetypeId && item.IsEnabled, cancellationToken)
                ?? archetype;
            var rowProfile = Deserialize(rowArchetype.StatProfileJson, new EnemyStatProfile());
            var rowTransientLevel = await objectiveTransientCreatureAuthority.GetEffectiveLevelOverrideAsync(row.Spawn.Id, cancellationToken);
            var rowWorldEventTuning = MinorWorldEventCombatTuningPolicy.Resolve(row.Definition.Id);
            var rowBalance = EnemyCombatBalancePolicy.Resolve(row.Definition.Rank, null, rowWorldEventTuning.Applies);
            var rowPlacement = TestDungeonCombat.Placement.Read(isTestDungeon, row.Spawn.Seed);
            var rowCombatLevel = rowPlacement?.Level ?? MinorWorldEventCombatTuningPolicy.ResolveCombatLevel(
                row.Definition.Id, encounter.EncounterLevel, lockedCreatureLevel, rowTransientLevel);
            var rowStats = (rowPlacement?.ZoneEventMechanic==null?rowPlacement:null)?.BuildStats(rowProfile.HealthMultiplier, rowProfile.PhysicalPowerMultiplier,
                rowProfile.SpellPowerMultiplier, rowProfile.ArmorMultiplier, rowProfile.HealingMultiplier) ?? CombatStatAuthority.BuildEnemy(
                rowCombatLevel,
                rowProfile.HealthMultiplier * rowWorldEventTuning.HealthMultiplier,
                rowProfile.PhysicalPowerMultiplier * rowWorldEventTuning.PhysicalPowerMultiplier * rowBalance.AttackPower,
                rowProfile.SpellPowerMultiplier * rowWorldEventTuning.SpellPowerMultiplier * rowBalance.AttackPower,
                rowProfile.ArmorMultiplier * rowWorldEventTuning.ArmorMultiplier * rowBalance.Armor,
                rowProfile.HealingMultiplier * rowWorldEventTuning.HealingMultiplier,
                rowBalance.Resistance);
            var rowMaximumHealth = Derived(rowStats, "maximum_health", Math.Max(1, row.Definition.MaxHealth));
            var enemyParticipant = new CombatParticipantEntity
            {
                Id = Guid.NewGuid(),
                CombatSessionId = session.Id,
                ParticipantKind = "creature",
                Team = "enemies",
                CreatureSpawnId = row.Spawn.Id,
                DisplayName = rowPlacement?.Name ?? row.Definition.DisplayName,
                VisualAssetKey = row.Definition.VisualAssetKey,
                ClassId = "enemy",
                ActualLevel = rowCombatLevel,
                EffectiveLevel = rowCombatLevel,
                FormationLine = CombatFormationLine.Rear,
                State = CombatParticipantState.Ready,
                CurrentHealth = rowMaximumHealth,
                MaximumHealth = rowMaximumHealth,
                CurrentResource = 0,
                MaximumResource = 0,
                StatSnapshotJson = JsonSerializer.Serialize(rowStats, JsonOptions),
                ResourceStateJson = "{}",
                ClassEngineStateJson = "{}",
                LoadoutSnapshotJson = JsonSerializer.Serialize(new EnemyLoadout(rowArchetype.FallbackAbilityId, rowPlacement?.SpecialAbilityId ?? rowArchetype.SpecialAbilityId), JsonOptions),
                CooldownsJson = "{}",
                QueuedActionJson = "{}",
                ReadyAt = now.AddMilliseconds(1200 + index * 180),
                JoinedAt = now,
                UpdatedAt = now,
                StateVersion = 1
            };
            enemies.Add(enemyParticipant);
        }

        var worldEventBindingContext = await (
            from binding in db.WorldEventCreatureBindings.AsNoTracking()
            join instance in db.WorldEventInstances.AsNoTracking()
                on binding.WorldEventInstanceId equals instance.Id
            where binding.CreatureSpawnId == creatureRow.Spawn.Id
            select new { instance.EventDefinitionId, binding.PhaseNumber })
            .FirstOrDefaultAsync(cancellationToken);
        if(authoredPlacement?.ZoneEventMechanic is {} zoneMechanic)
            session.ObjectiveJson=CombatEncounterMechanicPolicy.WriteObjective(
                MinorWorldEventCombatTuningPolicy.BuildEncounterObjective(zoneMechanic,required,enemy.Id));
        else if (worldEventBindingContext is not null)
        {
            var worldEventDefinition = MinorWorldEventCatalog.Resolve(worldEventBindingContext.EventDefinitionId);
            var worldEventPhaseDefinition = worldEventDefinition.Phase(worldEventBindingContext.PhaseNumber);
            session.ObjectiveJson = CombatEncounterMechanicPolicy.WriteObjective(
                MinorWorldEventCombatTuningPolicy.BuildEncounterObjective(
                    worldEventPhaseDefinition.CombatEncounterMechanicKey,
                    required,
                    enemy.Id));
        }

        var dungeonEncounterObjective = await dungeonEliteEncounterRuntimeAuthority.ResolveEncounterObjectiveAsync(
            creatureRow.Spawn.Id, required, enemy.Id, cancellationToken);
        if (dungeonEncounterObjective is not null)
            session.ObjectiveJson = CombatEncounterMechanicPolicy.WriteObjective(dungeonEncounterObjective);
        if (isRaid)
            session.ObjectiveJson = WriteWorldBossObjective(enemy.Id);

        db.CombatSessions.Add(session);
        db.CombatParticipants.Add(player);
        db.CombatParticipants.AddRange(enemies);
        db.CombatAttention.AddRange(enemies.Select(enemyParticipant => new CombatAttentionEntity
        {
            CombatSessionId = session.Id,
            EnemyParticipantId = enemyParticipant.Id,
            TargetParticipantId = player.Id,
            Score = 1m,
            UpdatedAt = now
        }));

        AddClassCompanionParticipantIfEligible(
            session,
            player,
            playerStats,
            talentProjection,
            entryVitals.ClassPetCompanionId,
            classProgress.ClassCompanionStateJson,
            now,
            entryVitals.ClassPetCurrentHealth);
        await ImportCharacterTimedEffectsAsync(session, player, now, cancellationToken);

        if (BossCombatIdentity.Name(session, () => enemy.DisplayName) is not null)
            AddEvent(session, RaidCombatReporting.TrackingEvent, player.Id, enemy.Id, string.Empty, new { shieldMetrics = true }, now);

        AddEvent(session, "combat_session_started", player.Id, enemy.Id, string.Empty, new
        {
            encounterId = encounter.Id,
            encounterLevel = encounter.EncounterLevel,
            enemyCombatLevel,
            lockedCreatureLevel,
            creatureAuthoredLevel = creatureRow.Definition.Level,
            objectiveTransientLevelOverride = transientEffectiveLevel.HasValue,
            archetypeId = archetype.Id,
            playerEffectiveLevel = player.EffectiveLevel,
            playerActualLevel = player.ActualLevel,
            mentorSynchronized = playerStats.MentorSynchronized,
            enemyCount = enemies.Count
        }, now);

        // Acknowledge saves the session and the tracked initiator in one SaveChanges.
        // A joined fighter makes the equivalent transition in SessionJoin.
        if (guildSync)
        {
            var initiator = await db.CharacterWorldStates.FirstOrDefaultAsync(
                row => row.CharacterId == characterId, cancellationToken);
            if (initiator is null || worldState?.ActiveHomeInstanceId is not Guid court ||
                !GuildRaid.Enter(initiator, court, encounterId))
            {
                db.ChangeTracker.Clear();
                return new(false, "guild_raid_left", "Return to the guild courtyard and ready again.", null);
            }
        }
        var acknowledged = await encounterService.AcknowledgeAsync(characterId, encounterId, now, cancellationToken);
        if (acknowledged is null)
        {
            db.ChangeTracker.Clear();
            return new CombatSessionStartResult(false, "encounter_acknowledge_failed", "The encounter could not be promoted into combat.", null);
        }

        await minorWorldEventService.MarkEncounterEngagedAsync(encounter.Id, session.Id, cancellationToken);
        await dungeonEliteEncounterRuntimeAuthority.MarkEncounterEngagedAsync(encounter.Id, session.Id, characterId, cancellationToken);
        if (!isTestDungeon) runtimeRegistry.Track(session.Id, session.NextSimulationAt);
        if (isRaid)
        {
            await EnsureWorldBossCombatAssistantsAsync(session.Id, encounter, raidMember!.GroupId, now, cancellationToken);
            var raidSnapshot = await BuildSnapshotAsync(session.Id, now, cancellationToken);
            if (raidSnapshot is not null) await notifier.PublishSnapshotAsync(raidSnapshot, cancellationToken);
            return new(true, "combat_session_started", "The shared World Boss combat session is active.", raidSnapshot);
        }

        if (!isTestDungeon)
        {
            // Phase 4.2B: nearby party members are invited into the already-locked
            // combat authority automatically. JoinOrResumeAsync still owns every
            // life-state, world-state, other-combat, class, and five-player check.
            var autoJoinCandidates = await partyCombatAutoJoinService.FindCandidatesAsync(characterId, now, cancellationToken);
            foreach (var candidate in autoJoinCandidates)
            {
                var autoJoin = await JoinOrResumeCoreAsync(candidate.CharacterId, encounter.Id, now, cascadePartyAutoJoin: false, cancellationToken: cancellationToken);
                logger.LogInformation(
                    "Party proximity combat auto-join evaluated. encounterId={EncounterId} triggeringCharacterId={TriggeringCharacterId} candidateCharacterId={CandidateCharacterId} distanceMeters={DistanceMeters:F2} success={Success} resultCode={ResultCode}",
                    encounter.Id, characterId, candidate.CharacterId, candidate.DistanceMeters, autoJoin.Success, autoJoin.ResultCode);
                if (autoJoin.Success)
                    await partyRealtimeNotifier.NotifyPartyStateChangedAsync(
                        [candidate.UserId], candidate.PartyId, "party_combat_auto_joined", cancellationToken);
            }
        }

        if (isTestDungeon && authoredPlacement?.Roster is { Length: > 0 } roster)
        {
            foreach (var id in roster)
                await JoinOrResumeCoreAsync(id, encounter.Id, now, cascadePartyAutoJoin: false, cancellationToken: cancellationToken);
        }

        try
        {
            if (authoredPlacement?.Roster is null)
                await EnsurePartyAssistantCombatParticipantsAsync(session.Id, encounter, now, cancellationToken);
            else if (authoredPlacement.Assistants is { Length: > 0 } assistants)
                await EnsureDungeonFinderAssistantsAsync(session.Id, encounter, assistants, now, cancellationToken);
        }
        catch (Exception assistantException)
        {
            // Party Assistant is an administrator testing harness layered onto the accepted
            // combat authority. A bot-enrollment defect must never roll back/release an
            // already-promoted real combat session. Clear failed tracked assistant rows,
            // retain the core session, and leave a precise Server diagnostic instead.
            logger.LogError(
                assistantException,
                "Party Assistant combat enrollment failed after core combat activation. Core combat remains active. encounterId={EncounterId} combatSessionId={CombatSessionId}",
                encounter.Id,
                session.Id);
            db.ChangeTracker.Clear();
        }

        if (isTestDungeon) runtimeRegistry.Track(session.Id, session.NextSimulationAt);
        var snapshot = await BuildSnapshotAsync(session.Id, now, cancellationToken);
        if (snapshot is not null) await notifier.PublishSnapshotAsync(snapshot, cancellationToken);
        var message = isTestDungeon ? "The private test dungeon encounter is active." : "The authoritative combat session is active.";
        return new CombatSessionStartResult(true, "combat_session_started", message, snapshot);
    }

}
