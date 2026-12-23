using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed class WorldBossVictoryRewards(
    IrlmmoDbContext db,
    GoldTransactionAuthority gold,
    InventoryItemMutationAuthority inventory)
{
    // Stages rewards in the same save as the fight's Active-to-Victory update.
    // The fight status concurrency token rejects a second writer's entire save.
    public async Task<CombatOutcomeSnapshot> StageAsync(CombatSessionEntity session, WorldBossFightEntity fight,
        IReadOnlyList<WorldBossFighterEntity> members, IReadOnlyList<CombatParticipantEntity> participants,
        DateTimeOffset now, CancellationToken ct, bool interactiveGroupLoot = false)
    {
        var empty = CombatOutcomeSnapshot.Empty(session.Status, session.ResultCode);
        if (session.Status != CombatSessionStatus.Victory || fight.Status != WorldBossFightPolicy.Active)
            return empty;

        var present = participants.Where(WorldBossLootTable.IsPresentHuman)
            .ToDictionary(item => item.CharacterId!.Value);
        WorldBossFightPolicy.CompleteCombat(fight, members, present.Keys.ToHashSet(), won: true, now);
        var eligible = members.Where(member => member.Credited).OrderBy(member => member.CharacterId).ToArray();
        if (eligible.Length == 0) return empty;

        var profile = WorldBossLootTable.ProfileFor(fight.BossKey);
        var ascendant = profile.IsAscendant(eligible.Length);
        var winter = fight.BossKey == Frostlight.Key;
        foreach(var m in eligible)
            await new IRLMMO.Infrastructure.Guilds.GuildProgressionService(db).StageExperienceContributionAsync(
                m.CharacterId,500,"world_boss",fight.BossKey,fight.Id,now,ct);
        if (winter) await FrostlightWallet.StageWins(db, fight.Id, eligible.Select(m=>m.CharacterId).ToArray(), now, ct);
        var extra = new Dictionary<Guid,string>();
        var lootByCharacter = new Dictionary<Guid, string>();
        var offers = new List<GroupLootOffer>();
        var dropIndex = 0;
        foreach (var party in eligible.GroupBy(member => member.GroupId).OrderBy(group => group.Key))
        for (var roll=0;roll<(winter?Frostlight.Drops(ascendant):1);roll++)
        {
            var partyHumans = party.Select(member => present[member.CharacterId]).ToArray();
            var drop = WorldBossLootTable.RollItem(fight.RewardSeed, ascendant, dropIndex, profile);
            if (profile.Distribution == EnemyLootPolicy.Everyone)
            {
                foreach (var player in partyHumans)
                    (roll==0?lootByCharacter:extra).Add(player.CharacterId!.Value, drop.ItemDefinitionId);
            }
            else if (interactiveGroupLoot)
            {
                var item = await db.ItemDefinitions.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == drop.ItemDefinitionId && row.IsEnabled, ct);
                if (item is not null)
                {
                    var assistants = participants.Where(row => row.Team == "players" && row.PartyIdAtJoin == party.Key
                        && row.ParticipantKind == PartyAssistantPolicy.MemberKind
                        && row.State is not (CombatParticipantState.Retreated or CombatParticipantState.Withdrawn));
                    var rollers = partyHumans.Select(row => new EnemyLootRoller(row.Id, row.CharacterId, row.DisplayName))
                        .Concat(assistants.Select(row => new EnemyLootRoller(row.Id, null, row.DisplayName)));
                    offers.Add(GroupLootOffer.Create(item.Id, item.Name, item.Description, item.IconKey, item.Rarity, 1, rollers));
                }
            }
            else
            {
                var winner = WorldBossLootTable.ChooseWinner(fight.RewardSeed, partyHumans, drop.Kind, dropIndex);
                (roll==0?lootByCharacter:extra).Add(winner.CharacterId!.Value, drop.ItemDefinitionId);
            }
            dropIndex++;
        }
        var rules = profile.BonusRewards ?? [];
        var bonusByCharacter = eligible.ToDictionary(member => member.CharacterId, _ => new List<ItemDefinitionEntity>());
        foreach (var rule in rules)
        {
            var item = await db.ItemDefinitions.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == rule.ItemDefinitionId && row.IsEnabled, ct);
            if (item is null) continue;
            var humans = eligible.Select(member => present[member.CharacterId])
                .Where(player => player.ActualLevel >= rule.MinimumActiveClassLevel).ToArray();
            if (rule.Distribution == RaidBonusLootPolicy.Personal)
            {
                foreach (var player in humans)
                    if (RaidBonusLootPolicy.Drops(fight.RewardSeed, fight.BossKey, rule, player.CharacterId))
                        bonusByCharacter[player.CharacterId!.Value].Add(item);
            }
            else if (humans.Length > 0 && RaidBonusLootPolicy.Drops(fight.RewardSeed, fight.BossKey, rule))
            {
                if (interactiveGroupLoot)
                    offers.Add(GroupLootOffer.Create(item.Id, item.Name, item.Description, item.IconKey, item.Rarity, 1,
                        humans.Select(player => new EnemyLootRoller(player.Id, player.CharacterId, player.DisplayName))) with { WaitForPriorOffers = true });
                else
                {
                    var unit = CombatResolutionPolicy.DeterministicUnit(fight.RewardSeed, 0, $"raid-bonus-winner:{fight.BossKey}:{item.Id}");
                    bonusByCharacter[humans[Math.Min((int)(unit * humans.Length), humans.Length - 1)].CharacterId!.Value].Add(item);
                }
            }
        }
        var rewards = new List<CombatParticipantRewardSnapshot>(eligible.Length);
        foreach (var member in eligible)
        {
            var characterId = member.CharacterId;
            var participant = present[characterId];
            var character = await db.Characters.SingleAsync(item => item.Id == characterId, ct);
            var classId = participant.ClassId;
            var characterClass = await db.CharacterClasses.AsNoTracking()
                .SingleAsync(item => item.CharacterId == characterId && item.ClassId == classId, ct);
            var itemId = lootByCharacter.GetValueOrDefault(characterId);

            var goldAwarded = profile.VictoryGold(ascendant);
            long goldBalanceAfter;
            if (goldAwarded > 0)
            {
                var credit = await gold.CreditAsync(characterId, goldAwarded,
                    WorldBossLootTable.SourceType, fight.Id.ToString("D"), session.Id,
                    new { classId, ascendant, partyId = member.GroupId, itemId }, now, ct);
                if (!credit.Success)
                    throw new InvalidOperationException($"World boss gold could not be credited: {credit.ResultCode}.");
                goldAwarded = credit.Amount;
                goldBalanceAfter = credit.BalanceAfter;
            }
            else
            {
                goldBalanceAfter = await db.CharacterCurrencyBalances.AsNoTracking()
                    .Where(row => row.CharacterId == characterId && row.CurrencyType == CombatRewardPolicy.GoldCurrencyType)
                    .Select(row => (long?)row.Balance).SingleOrDefaultAsync(ct) ?? 0L;
            }

            var delivery = new CombatLootDelivery(db, inventory, session.Id, character, now);
            if (itemId is not null)
            {
                var definition = await db.ItemDefinitions.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.Id == itemId && item.IsEnabled, ct);
                if (definition is not null)
                {
                    await delivery.GrantAsync(definition, 1, ct);

                }
            }

            if(extra.TryGetValue(characterId,out var second))
                await delivery.GrantAsync(await db.ItemDefinitions.AsNoTracking().SingleAsync(i=>i.Id==second && i.IsEnabled,ct),1,ct);
            foreach (var bonus in bonusByCharacter[characterId])
                await delivery.GrantAsync(bonus, 1, ct);
            delivery.StageOverflow();

            var downed = participant.State is CombatParticipantState.Downed or CombatParticipantState.Incapacitated;
            var contribution = new CombatContributionSnapshot(
                participant.ContributionDamage, participant.ContributionHealing, participant.ContributionProtection,
                participant.ContributionSupport, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0);
            rewards.Add(new CombatParticipantRewardSnapshot(characterId, character.Name, classId,
                true, downed ? "downed_contribution_counted" : "eligible", participant.State, downed,
                0, characterClass.Experience, characterClass.Level, characterClass.Level, 0,
                characterClass.UnspentProgressionPoints, goldAwarded, goldBalanceAfter,
                contribution, [], delivery.Loot));
        }

        return new CombatOutcomeSnapshot(session.Status, session.ResultCode, "world_boss",
            WorldBossLootTable.SourceType, rewards.Count, 0m, rewards, GroupLootOffers: offers.Count > 0 ? offers : null);
    }

}
