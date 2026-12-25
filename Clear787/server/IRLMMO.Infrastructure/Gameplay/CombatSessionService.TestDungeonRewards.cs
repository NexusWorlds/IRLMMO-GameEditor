using System.Text.Json;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Economy;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Dungeons;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Progression;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Stores;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Dungeons;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Party;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class CombatSessionService
{
    private async Task<CombatOutcomeSnapshot> GrantTestDungeonVictoryRewardsAsync(
        CombatSessionEntity session, CombatEncounterEntity encounter,
        IReadOnlyList<CombatParticipantEntity> participants, DateTimeOffset now, CancellationToken ct)
    {
        var humans = participants.Where(WorldBossLootTable.IsPresentHuman).DistinctBy(p=>p.CharacterId).ToArray();
        if (humans.Length == 0)
            return CombatOutcomeSnapshot.Empty(session.Status, session.ResultCode);

        var enemySeeds = await (
            from slot in db.CombatEncounterCreatures.AsNoTracking()
            join spawn in db.CreatureSpawns.AsNoTracking() on slot.CreatureSpawnId equals spawn.Id
            where slot.EncounterId == encounter.Id
            join definition in db.CreatureDefinitions.AsNoTracking() on spawn.CreatureDefinitionId equals definition.Id
            orderby slot.SlotNumber
            select new { spawn.Seed, definition.VisualAssetKey }).ToListAsync(ct);
        var placements = enemySeeds.Select(seed => TestDungeonCombat.Placement.Read(true, seed.Seed)!).ToArray();
        var guildRaid=placements.FirstOrDefault()?.GuildRaid!=null;
        var victory=placements.FirstOrDefault()?.Victory;
        var factor=guildRaid?EncounterPrize.Factor(5):placements.Select(p=>EncounterPrize.Factor(p.DifficultyId)).DefaultIfEmpty(1m).Max();
        var ritualSources = placements.Zip(enemySeeds)
            .Where(pair => pair.First.IsBoss && pair.First.PublicDungeonLevel >= WorldBossRitualCatalog.DungeonLevel)
            .Select(pair => new RitualDropSource(pair.First.PublicDungeonLevel, pair.Second.VisualAssetKey)).ToArray();
        var tables = placements.Select(placement => placement.Rewards).OfType<TestDungeonRewardTable>().ToArray();
        async Task<AuthoredLoot> Drops(CombatParticipantEntity[] eligible)
        {
        var rollers = eligible.Select(row => new EnemyLootRoller(row.Id, row.CharacterId, row.DisplayName))
            .Concat(participants.Where(row => row.Team == "players" && row.ParticipantKind == PartyAssistantPolicy.MemberKind
                    && row.State is not (CombatParticipantState.Retreated or CombatParticipantState.Withdrawn))
                .Select(row => new EnemyLootRoller(row.Id, null, row.DisplayName)));
        var entries = tables.SelectMany(table => table.Loot).ToArray();
        var activeQuests = await ReadActiveEnemyLootQuestsAsync(entries, eligible.Select(row => row.CharacterId!.Value).ToArray(), ct);
        var local = placements.FirstOrDefault();
        return await PrepareAuthoredLootAsync(session, entries, rollers, ct, (characterId, questId) =>
            local is not null && questId == local.LocalQuestId ? local.LocalQuestHolders?.Contains(characterId) == true
                : activeQuests.Contains((characterId, questId)));
        }
        // Use world participation, mentoring, progression and kill rewards exactly once.
        // Keep the editor's quest-aware drop table instead of rolling another species table.
        if(placements.FirstOrDefault()?.AdventureZone==true)
            return await GrantVictoryRewardsAsync(session,participants,encounter.EncounterLevel,now,ct,encounter.CreatureLevel,Drops,factor);
        // GuildSite continues to own trophy and guild project rewards.
        var loot=guildRaid?AuthoredLoot.Empty:await Drops(humans);
        var item=victory?.ItemId is {} prizeId
            ?await db.ItemDefinitions.AsNoTracking().SingleAsync(i=>i.Id==prizeId&&i.IsEnabled&&i.Category!="companions",ct):null;
        var rewards = new List<CombatParticipantRewardSnapshot>(humans.Length);
        var goldPerPlayer = tables.Sum(table => table.Gold);
        foreach (var participant in humans)
        {
            rewards.Add(await StageTestDungeonPlayerRewardAsync(session, participant, loot, guildRaid?[]:ritualSources,
                guildRaid?0:goldPerPlayer, victory, item, now, ct));
        }
        var outcome=new CombatOutcomeSnapshot(session.Status, session.ResultCode, "authored_dungeon",
            TestDungeonCombat.ScalingMode, rewards.Count, 0m, rewards, GroupLootOffers: loot.GroupOffers);
        return await StageRankedExperienceAsync(outcome,victory,factor,session,now,ct);
    }

    private async Task<CombatParticipantRewardSnapshot> StageTestDungeonPlayerRewardAsync(
        CombatSessionEntity session, CombatParticipantEntity participant, AuthoredLoot loot,
        IReadOnlyList<RitualDropSource> ritualSources, long goldAwarded, EncounterPrize? victory, ItemDefinitionEntity? prize,
        DateTimeOffset now, CancellationToken ct)
    {
        var characterId = participant.CharacterId!.Value;
        var character = await db.Characters.SingleAsync(row => row.Id == characterId, ct);
        var classId = participant.ClassId;
        var characterClass = await db.CharacterClasses
            .SingleAsync(row => row.CharacterId == characterId && row.ClassId == classId, ct);

        var baseGold=Math.Max(goldAwarded,CombatRewardPolicy.BaseGoldForEncounterLevel(characterClass.Level));
        var goldPerk=await guildProgression.ResolveGoldEarnedAsync(characterId,ct);
        goldAwarded=GuildProgressionPolicy.ApplyPositiveBonus(baseGold,goldPerk.ValueBasisPoints);
        long goldBalanceAfter;
        if (goldAwarded > 0)
        {
            var credit = await goldTransactionAuthority.CreditAsync(characterId, goldAwarded, "combat_session",
                session.Id.ToString("D"), session.Id, new { encounterId = session.EncounterId, mode = TestDungeonCombat.ScalingMode },
                now, ct);
            if (!credit.Success)
                throw new InvalidOperationException($"Test dungeon gold could not be credited: {credit.ResultCode}.");
            goldAwarded = credit.Amount;
            goldBalanceAfter = credit.BalanceAfter;
        }
        else
        {
            goldBalanceAfter = await db.CharacterCurrencyBalances.AsNoTracking()
                .Where(row => row.CharacterId == characterId && row.CurrencyType == CombatRewardPolicy.GoldCurrencyType)
                .Select(row => (long?)row.Balance).SingleOrDefaultAsync(ct) ?? 0L;
        }

        var delivery = new CombatLootDelivery(db, inventoryItemMutationAuthority, session.Id, character, now);
        await loot.DeliverAsync(characterId, delivery, ct);
        await GrantRitualLootAsync(session.EncounterId, characterId, ritualSources, delivery, ct);
        if(prize!=null&&victory!=null&&victory.Drops(System.Security.Cryptography.RandomNumberGenerator.GetInt32(100)))
            await delivery.GrantAsync(prize,1,ct);
        delivery.StageOverflow();
        var visibleLoot=delivery.Loot.ToList();
        if(victory is {Tokens:>0}){
            var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(
                row=>row.CharacterId==characterId&&row.CurrencyType==Frostlight.Currency,ct);
            if(wallet==null){
                wallet=new CharacterCurrencyBalanceEntity{CharacterId=characterId,CurrencyType=Frostlight.Currency};
                db.CharacterCurrencyBalances.Add(wallet);
            }
            FrostlightWallet.Stage(db,wallet,victory.Tokens,session.Id,"dungeon_fight",session.EncounterId.ToString("D"),now);
            // The common victory panel displays these receipt lines. Currency never consumes a bag slot.
            visibleLoot.Add(new CombatRewardItemSnapshot(Frostlight.Currency,"Frostlight tokens","","common",victory.Tokens));
        }

        var downed = participant.State is CombatParticipantState.Downed or CombatParticipantState.Incapacitated;
        var contribution = new CombatContributionSnapshot(participant.ContributionDamage, participant.ContributionHealing,
            participant.ContributionProtection, participant.ContributionSupport, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0);
        return new CombatParticipantRewardSnapshot(characterId, character.Name, classId,
            true, downed ? "downed_contribution_counted" : "eligible", participant.State, downed,
            0, characterClass.Experience, characterClass.Level, characterClass.Level, 0,
            characterClass.UnspentProgressionPoints, goldAwarded, goldBalanceAfter, contribution, [], visibleLoot);
    }

    // Called once during the victory transaction, only for authored fights and credited raid rewards.
    // World encounters and adventure zones already stage their own progression.
    private async Task<CombatOutcomeSnapshot> StageRankedExperienceAsync(CombatOutcomeSnapshot outcome,
        EncounterPrize? terms,decimal factor,CombatSessionEntity session,DateTimeOffset now,CancellationToken ct)
    {
        if(outcome.ParticipantRewards.Count==0||terms?.BaseXp==0)return outcome;
        var thresholds=await db.ProgressionLevelThresholds.AsNoTracking().OrderBy(item=>item.Level).ToListAsync(ct);
        var worldBuffs=await WorldBuffStore.SnapshotAsync(db,ct);
        var results=new List<CombatParticipantRewardSnapshot>();
        foreach(var row in outcome.ParticipantRewards){
            if(!row.RewardEligible||row.ClassExperienceAwarded!=0){results.Add(row);continue;}
            var characterId=row.CharacterId;
            var classId=row.ClassId;
            var character=db.Characters.Local.FirstOrDefault(c=>c.Id==characterId)??await db.Characters.SingleAsync(c=>c.Id==characterId,ct);
            var characterClass=db.CharacterClasses.Local.FirstOrDefault(c=>c.CharacterId==characterId&&c.ClassId==classId)
                ??await db.CharacterClasses.SingleAsync(c=>c.CharacterId==characterId&&c.ClassId==classId,ct);
            var previousLevel=characterClass.Level;
            int progressionPointsAwarded=0;
            var baseExperienceAward=EncounterPrize.Scale(terms?.BaseXp??CombatRewardPolicy.BaseClassExperienceForEncounterLevel(previousLevel),factor);
            var characterExperiencePerk = await guildProgression.ResolveCharacterExperienceAsync(characterId, ct);
            var experienceAward = GuildProgressionPolicy.ApplyCharacterExperienceBonus(
                baseExperienceAward,
                characterExperiencePerk.ValueBasisPoints);
            experienceAward = worldBuffs.ApplyExperience(experienceAward, WorldExperienceSource.EnemyKill);
            if (baseExperienceAward > 0)
            {
                await guildProgression.StageExperienceContributionAsync(
                    characterId,
                    baseExperienceAward,
                    "combat_session",
                    session.Id.ToString("D"),
                    session.Id,
                    now,
                    ct);
            }
            experienceAward=IRLMMO.Core.Dungeons.EncounterPrize.Personal(experienceAward,previousLevel,ProgressionPolicy.MaximumLevel);
            if (experienceAward > 0)
            {
                var progression = ProgressionCalculator.ApplyExperience(
                    characterClass.Level,
                    characterClass.Experience,
                    experienceAward,
                    thresholds,
                    ProgressionPolicy.MaximumLevel);
                characterClass.Level = progression.NewLevel;
                characterClass.Experience = progression.NewExperience;
                progressionPointsAwarded = progression.ProgressionPointsAwarded;
                characterClass.UnspentProgressionPoints = checked(characterClass.UnspentProgressionPoints + progression.ProgressionPointsAwarded);
                await classAbilityReconciliationService.ReconcileAsync(characterClass, ct);
                characterClass.LastPlayedAt = now;
                if (string.Equals(character.CurrentClassId, classId, StringComparison.OrdinalIgnoreCase))
                {
                    character.LevelSummary = JsonSerializer.Serialize(new
                    {
                        currentClassId = characterClass.ClassId, level = characterClass.Level,
                        experience = characterClass.Experience, unspentProgressionPoints = characterClass.UnspentProgressionPoints
                    }, JsonOptions);
                    character.UpdatedAt = now;
                }
            }

            results.Add(row with {
                ClassExperienceAwarded=experienceAward,ClassExperienceAfter=characterClass.Experience,
                PreviousLevel=previousLevel,NewLevel=characterClass.Level,ProgressionPointsAwarded=progressionPointsAwarded,
                UnspentProgressionPoints=characterClass.UnspentProgressionPoints,
                BonusExperienceAwarded=experienceAward>0?ExperienceBreakdown.Bonus(experienceAward,baseExperienceAward):0
            });
        }
        return outcome with {ParticipantRewards=results};
    }
}
