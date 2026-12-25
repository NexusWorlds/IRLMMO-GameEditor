
using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Dungeons;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace IRLMMO.Api.Endpoints;

internal sealed record TestDungeonFight(Guid EncounterId, Guid CombatSessionId, Guid SpawnId, string Name,
    string VisualAssetKey, int Level);

internal static class TestDungeonCombatBridge
{
    private const string BossDefinitionId = "test_dungeon_bob";
    private const string SpecialAbilityId = "test_dungeon_bob_smelly_fart";
    private static readonly Guid StorageCellId = Guid.Parse("22b80187-df0b-45a3-be5b-26e6b01b8cbf");

    public static async Task<TestDungeonFight?> RefreshAsync(IrlmmoDbContext db, TestDungeonRun run, CancellationToken ct, DateTimeOffset? observed = null)
    {
        if (run.CombatEncounterId is not Guid encounterId) return null;
        var fight = await db.CombatSessions.AsNoTracking().Where(row => row.EncounterId == encounterId)
            .Select(row => new { row.Id, row.Status, row.ClosedAt }).SingleOrDefaultAsync(ct);
        if (fight is null || !CombatSessionStatus.Live.Contains(fight.Status))
        {
            if (fight?.Status == CombatSessionStatus.Victory)
                run.EnemyVictory(encounterId, fight.ClosedAt, observed ?? DateTimeOffset.UtcNow);
            if(run.CombatPlacements.FirstOrDefault()?.StartsWith("@event/",StringComparison.Ordinal)==true)run.CombatPlacements=[];
            run.ResolveCombat(fight?.Status == CombatSessionStatus.Victory);
            return null;
        }
        var enemy = await (from row in db.CombatEncounters.AsNoTracking()
            join spawn in db.CreatureSpawns.AsNoTracking() on row.CreatureSpawnId equals spawn.Id
            join definition in db.CreatureDefinitions.AsNoTracking() on spawn.CreatureDefinitionId equals definition.Id
            where row.Id == encounterId
            select new { spawn.Id, spawn.Seed, definition.VisualAssetKey }).SingleAsync(ct);
        var placement = TestDungeonCombat.Placement.Read(true, enemy.Seed)!;
        return new(encounterId, fight.Id, enemy.Id, placement.Name, enemy.VisualAssetKey, placement.Level);
    }

    public static async Task<(TestDungeonFight? Active, string? Error)> StartAsync(IrlmmoDbContext db,
        EncounterService encounters, CombatSessionService combat, TestDungeonLayout layout, TestDungeonRun run,
        Guid characterId, string? classId, TestDungeonLayout.Placement target, DateTimeOffset now, CancellationToken ct,
        Guid[]? roster = null, Guid[]? localQuestHolders = null, DungeonFinderAssistant[]? assistants = null, bool publicRun = false, string stage="Published")
    {
        var access = await db.CharacterClasses.AsNoTracking()
            .Where(row=>row.CharacterId==characterId && row.ClassId==classId)
            .Select(row=>new {
                row.Level,
                HasCell=db.WorldCells.Any(cell=>cell.Id==StorageCellId),
                HasBob=db.CreatureDefinitions.Any(d=>d.Id==BossDefinitionId),
                HasAbility=db.AbilityDefinitions.Any(d=>d.Id==SpecialAbilityId)
            }).FirstOrDefaultAsync(ct);
        var level = access?.Level ?? 0;
        if (level < 1) return (null, "Choose an active class before starting combat.");

        var wave=run.RoomEnemies?.EventGroup(target.Id);
        if(wave?.Fight!=null)return (null,"This group is already fighting. Select Assist.");
        var placements = (wave?.Members??run.GroupFor(target)).OrderByDescending(obj => obj.Id == target.Id).ToArray();
        var adventure=publicRun && layout.Map.Zone!=null && run.RoomEnemies!=null;
        if(wave!=null){
            if(!adventure)return (null,"Enter the adventure zone first.");
            placements=placements.Select(p=>p with{Level=level}).ToArray();
            target=placements[0];
        }else if(adventure){
            var levels=await AdventureEnemies.Levels(db,layout,level,now,ct);
            placements=placements.Select(p=>p with {Level=levels[p.Id]}).ToArray();
            target=placements[0];
        }
        if(placements.Length==0||placements[0].Id!=target.Id)return (null,"That wave is unavailable.");
        var sync=layout.Map.CombatLevel;
        if(sync>0){
            level=sync;
            placements=placements.Select(o=>o with{Level=sync}).ToArray();
            target=placements[0];
            assistants=assistants?.Select(a=>a with{Level=sync}).ToArray();
        }
        var definitions = placements.Select(obj => wave?.Record??layout.Content[obj.ContentId!]).ToArray();
        var quest = wave!=null||string.IsNullOrEmpty(layout.Quest.Id) ? null : layout.Quest.Id;
        var holders = localQuestHolders ?? (run.HasActiveLocalQuest ? [characterId] : Array.Empty<Guid>());
        var rewards = definitions.Select(TestDungeonRewardTable.FromContent).ToArray();
        var victory=layout.WaveByEnemy.GetValueOrDefault(target.Id)?.Victory;
        if(victory is {Tokens:>0}&&!DungeonClearPolicy.SeasonalClearAllowed(stage,Frostlight.Active(now,true),
            SeasonPublication.FrostlightLocation(layout.Map.Id)))
            victory=victory with{Tokens=0};
        if(victory?.ItemId is {} bonus&&!await db.ItemDefinitions.AsNoTracking()
            .AnyAsync(i=>i.Id==bonus&&i.IsEnabled&&i.Category!="companions",ct))
            return (null,"The personal victory item is unavailable: "+bonus);
        var lootIds = rewards.SelectMany(table => table.Loot).Where(entry => entry.ChancePercent > 0)
            .Select(entry => entry.ItemId).Distinct().ToArray();
        if (lootIds.Length > 0)
        {
            var enabledIds = await db.ItemDefinitions.AsNoTracking()
                .Where(item => item.IsEnabled && lootIds.Contains(item.Id)).Select(item => item.Id).ToArrayAsync(ct);
            var missingIds = lootIds.Except(enabledIds).ToArray();
            if (missingIds.Length > 0)
                return (null, $"The linked dungeon loot item(s) are unavailable: {string.Join(", ", missingIds)}.");
        }

        // Match the raid combat storage model. These disabled spawns have no usable world location.
        if (!access!.HasCell)
        {
            db.WorldCells.Add(new WorldCellEntity
            {
                Id = StorageCellId, CellKey = "staff-test-dungeon:" + StorageCellId.ToString("N"),
                Bounds = WorldCellGridPolicy.BuildPolygon(WorldCellGridPolicy.Resolve(0, 0)), GeneratedAt = now
            });
        }

        if (definitions.Any(row => row.GetProperty("creatureDefinitionId").GetString() == BossDefinitionId)
            && (!access.HasBob || !access.HasAbility))
            await AddBobAsync(db, definitions.First(row => row.GetProperty("creatureDefinitionId").GetString() == BossDefinitionId), now, ct);
        var wanted = definitions.Select(row=>row.GetProperty("creatureDefinitionId").GetString()!)
            .Where(id=>id!=BossDefinitionId).Distinct().ToArray();
        if (wanted.Length>0)
        {
            var linked = await db.CreatureDefinitions.AsNoTracking()
                .Where(row=>wanted.Contains(row.Id) && row.IsEnabled).Select(row=>row.Id).ToHashSetAsync(ct);
            foreach (var id in wanted)
                if (!linked.Contains(id)) return (null, $"The linked enemy definition {id} is unavailable.");
        }

        var encounterId = Guid.NewGuid();
        var spawnIds = placements.Select(_ => Guid.NewGuid()).ToArray();
        db.CombatEncounters.Add(new CombatEncounterEntity
        {
            Id = encounterId, CreatureSpawnId = spawnIds[0], InitiatingCharacterId = characterId,
            Status = CombatEncounterStatus.Locked, EncounterLevel = level, CreatureLevel = target.Level,
            ScalingMode = TestDungeonCombat.ScalingMode, LockedAt = now, UpdatedAt = now, ExpiresAt = now.AddMinutes(1)
        });
        for (var slot = 0; slot < placements.Length; slot++)
        {
            var obj = placements[slot];
            var tier = wave!=null?new TestDungeonLayout.DifficultyProfile(0,1,1,1,1,1):layout.Difficulty[obj.Difficulty];
            var id = definitions[slot].GetProperty("creatureDefinitionId").GetString()!;
            var tuning = new TestDungeonCombat.Placement(obj.Name, obj.Level, tier.Health * obj.HealthMultiplier,
                tier.AttackPower * obj.AttackMultiplier, tier.SpellPower * obj.SpellPowerMultiplier,
                tier.Armor * obj.ArmorMultiplier, tier.MagicResistance * obj.MagicResistanceMultiplier,
                id == BossDefinitionId ? SpecialAbilityId : null, rewards[slot], roster, quest, holders, assistants,
                BossCombatIdentity.IsBossRank(tier.Name) ||
                definitions[slot].TryGetProperty("rank", out var rank) && BossCombatIdentity.IsBossRank(rank.GetString()),
                publicRun&&wave==null ? layout.Map.MinimumRecommendedLevel : 0, adventure, ZoneEventMechanic:wave?.Mechanic,
                SyncLevel:sync, Pattern:layout.WaveByEnemy.GetValueOrDefault(obj.Id)?.Pattern,
                DifficultyId:tier.Id, Victory:slot==0?victory:null);
            db.CreatureSpawns.Add(new CreatureSpawnEntity
            {
                Id = spawnIds[slot], CreatureDefinitionId = id, WorldCellId = StorageCellId,
                HomeLocationPoint = new Point(0, 0) { SRID = 4326 },
                GenerationVersion = "staff-test-" + encounterId.ToString("N"), GenerationSlot = slot,
                Seed = tuning.Encode(), IsEnabled = false, CreatedAt = now
            });
            db.CombatEncounterCreatures.Add(new CombatEncounterCreatureEntity
            {
                EncounterId = encounterId, CreatureSpawnId = spawnIds[slot], SlotNumber = slot + 1,
                IsPrimary = slot == 0, CreatedAt = now
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            return (null, "An encounter started concurrently. Refresh and try again.");
        }

        run.CombatEncounterId = encounterId;
        run.CombatPlacements = placements.Select(obj => obj.Id).ToArray();
        var started = await combat.StartOrResumeAsync(characterId, encounterId, now, ct);
        if (!started.Success || started.Session is null)
        {
            await encounters.ReleaseFailedLockAsync(encounterId, now, started.ResultCode, ct);
            run.ResolveCombat(false);
            return (null, started.Message);
        }
        var fight=new TestDungeonFight(encounterId,started.Session.CombatSessionId,spawnIds[0],target.Name,
            definitions[0].GetProperty("visualAssetKey").GetString()!,target.Level);
        if(wave!=null)wave.Fight=fight;
        if(adventure)run.RoomEnemies!.Track(fight,placements.ToDictionary(p=>p.Id,p=>p.Level));
        return (fight,null);
    }

    private static async Task AddBobAsync(IrlmmoDbContext db, JsonElement bob, DateTimeOffset now, CancellationToken ct)
    {
        if (!await db.CreatureDefinitions.AnyAsync(row => row.Id == BossDefinitionId, ct))
        {
            db.CreatureDefinitions.Add(new CreatureDefinitionEntity
            {
                Id = BossDefinitionId, DisplayName = bob.GetProperty("name").GetString()!,
                Description = bob.GetProperty("description").GetString()!,
                EncounterArchetypeId = bob.GetProperty("encounterArchetypeId").GetString()!,
                DifficultyProfileId = bob.GetProperty("difficultyProfileId").GetString()!,
                VisualAssetKey = bob.GetProperty("visualAssetKey").GetString()!,
                DefaultDisposition = "hostile", Level = bob.GetProperty("stats").GetProperty("level").GetInt32(),
                MaxHealth = 1, IsWorldSpawnEligible = false, CreatedAt = now, UpdatedAt = now,
                DetectionRadiusMeters = 1, InteractionRadiusMeters = 1, EncounterTriggerRadiusMeters = 1,
                LeashRadiusMeters = 1, PursuitSpeedMetersPerSecond = 1, ReturnSpeedMetersPerSecond = 1,
                RespawnSeconds = 5, SpawnWeight = 1
            });
        }

        if (!await db.AbilityDefinitions.AnyAsync(row => row.Id == SpecialAbilityId, ct))
        {
            var ability = bob.GetProperty("abilities")[0];
            var effect = ability.GetProperty("effects")[0];
            db.AbilityDefinitions.Add(new AbilityDefinitionEntity
            {
                Id = SpecialAbilityId, DisplayName = ability.GetProperty("name").GetString()!,
                ClassId = "enemy", AcquisitionSource = "baseline", Category = "special", ActionFamily = "attack",
                TargetRule = ability.GetProperty("targetRule").GetString()!,
                CommitmentMilliseconds = ability.GetProperty("commitmentMilliseconds").GetInt32(),
                CooldownMilliseconds = ability.GetProperty("cooldownMilliseconds").GetInt32(),
                CanBeInterrupted = ability.GetProperty("canBeInterrupted").GetBoolean(),
                CanBeDodged = ability.GetProperty("canBeDodged").GetBoolean(),
                CanCritical = ability.GetProperty("canCritical").GetBoolean(), UpdatedAt = now,
                EffectsJson = JsonSerializer.Serialize(new[] { new
                {
                    effectId = "physical_contact",
                    baseValue = effect.GetProperty("baseValue").GetDecimal(),
                    coefficient = effect.GetProperty("coefficient").GetDecimal()
                } })
            });
        }
    }
}
