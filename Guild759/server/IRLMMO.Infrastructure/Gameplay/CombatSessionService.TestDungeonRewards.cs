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
        var humans = participants.Where(WorldBossLootTable.IsPresentHuman).ToArray();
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
        if(placements.FirstOrDefault()?.GuildRaid!=null){
            // GuildSite settles this committed win once, including after a restart.
            return CombatOutcomeSnapshot.Empty(session.Status,session.ResultCode);
        }
        if(placements.Any(p=>p.PublicDungeonLevel>0 && !p.AdventureZone)){
            var bossCredit=placements.Any(p=>p.IsBoss);
            foreach(var member in humans)
                await guildProgression.StageExperienceContributionAsync(member.CharacterId!.Value,bossCredit?250:25,
                    bossCredit?"dungeon_boss":"dungeon_fight",session.Id.ToString(),session.Id,now,ct);
        }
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
            return await GrantVictoryRewardsAsync(session,participants,encounter.EncounterLevel,now,ct,encounter.CreatureLevel,Drops);
        var loot=await Drops(humans);
        var rewards = new List<CombatParticipantRewardSnapshot>(humans.Length);
        var goldPerPlayer = tables.Sum(table => table.Gold);
        foreach (var participant in humans)
        {
            rewards.Add(await StageTestDungeonPlayerRewardAsync(session, participant, loot, ritualSources, goldPerPlayer, now, ct));
        }
        return new CombatOutcomeSnapshot(session.Status, session.ResultCode, "authored_dungeon",
            TestDungeonCombat.ScalingMode, rewards.Count, 0m, rewards, GroupLootOffers: loot.GroupOffers);
    }

    private async Task<CombatParticipantRewardSnapshot> StageTestDungeonPlayerRewardAsync(
        CombatSessionEntity session, CombatParticipantEntity participant, AuthoredLoot loot,
        IReadOnlyList<RitualDropSource> ritualSources, long goldAwarded,
        DateTimeOffset now, CancellationToken ct)
    {
        var characterId = participant.CharacterId!.Value;
        var character = await db.Characters.SingleAsync(row => row.Id == characterId, ct);
        var classId = participant.ClassId;
        var characterClass = await db.CharacterClasses.AsNoTracking()
            .SingleAsync(row => row.CharacterId == characterId && row.ClassId == classId, ct);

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
        delivery.StageOverflow();

        var downed = participant.State is CombatParticipantState.Downed or CombatParticipantState.Incapacitated;
        var contribution = new CombatContributionSnapshot(participant.ContributionDamage, participant.ContributionHealing,
            participant.ContributionProtection, participant.ContributionSupport, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0);
        return new CombatParticipantRewardSnapshot(characterId, character.Name, classId,
            true, downed ? "downed_contribution_counted" : "eligible", participant.State, downed,
            0, characterClass.Experience, characterClass.Level, characterClass.Level, 0,
            characterClass.UnspentProgressionPoints, goldAwarded, goldBalanceAfter, contribution, [], delivery.Loot);
    }
}
