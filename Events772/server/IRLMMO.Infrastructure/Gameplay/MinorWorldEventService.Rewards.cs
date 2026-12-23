using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Mail;
using IRLMMO.Core.Progression;
using IRLMMO.Core.Social;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class MinorWorldEventService
{
    public async Task<IReadOnlyList<MinorWorldEventRewardSnapshot>> GetPendingRewardsAsync(
        Guid characterId, CancellationToken cancellationToken = default)
    {
        var rows = await db.WorldEventParticipations.AsNoTracking()
            .Where(item => item.CharacterId == characterId && item.RewardStatus == "granted" && item.RewardAcknowledgedAt == null && item.RewardGrantedAt != null)
            .OrderBy(item => item.RewardGrantedAt)
            .ToListAsync(cancellationToken);
        var indoor=await db.Database.SqlQuery<string>($"""
            SELECT payload AS "Value" FROM adventure_event_receipts WHERE character_id={characterId}
            AND NOT acknowledged AND payload IS NOT NULL ORDER BY id
            """).ToListAsync(cancellationToken);
        return rows.Select(ToRewardSnapshot).Concat(indoor.Select(json=>JsonSerializer.Deserialize<MinorWorldEventRewardSnapshot>(json,JsonOptions)!)).ToList();
    }

    public async Task<bool> AcknowledgeRewardAsync(Guid characterId, Guid participationId, CancellationToken cancellationToken = default)
    {
        var row = await db.WorldEventParticipations.FirstOrDefaultAsync(item =>
            item.Id == participationId && item.CharacterId == characterId && item.RewardStatus == "granted", cancellationToken);
        if(row is null)return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE adventure_event_receipts SET acknowledged=true
            WHERE id={participationId} AND character_id={characterId} AND payload IS NOT NULL
            """,cancellationToken)>0;
        if (row.RewardAcknowledgedAt is null)
        {
            row.RewardAcknowledgedAt = timeProvider.GetUtcNow();
            row.StateVersion++;
            row.RowVersion++;
            await db.SaveChangesAsync(cancellationToken);
        }
        return true;
    }

    private async Task SettlePhaseRewardsAsync(Guid eventId, int phase, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var instance = await db.WorldEventInstances.AsNoTracking().FirstAsync(item => item.Id == eventId, cancellationToken);
        var eventDefinition = MinorWorldEventCatalog.Resolve(instance.EventDefinitionId);
        var participations = await db.WorldEventParticipations
            .Where(item => item.WorldEventInstanceId == eventId && item.PhaseNumber == phase
                && item.Qualified && item.RewardStatus == "pending")
            .OrderBy(item => item.CharacterId)
            .ToListAsync(cancellationToken);
        await PayPhaseAsync(eventDefinition,eventId,phase,participations,now,cancellationToken);
    }

    // The same phase settlement as geographic events. The shared schedule ID deliberately
    // excludes the room so a character cannot earn a second grant by changing instances.
    public static void EnsureZoneReceipts(IrlmmoDbContext context) =>
        context.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS adventure_event_receipts (
                id uuid PRIMARY KEY, event_id uuid NOT NULL, phase int NOT NULL, character_id uuid NOT NULL,
                payload text, acknowledged boolean NOT NULL DEFAULT false, UNIQUE(event_id,phase,character_id));
            CREATE INDEX IF NOT EXISTS adventure_event_pending ON adventure_event_receipts(character_id) WHERE NOT acknowledged
            """);

    public async Task GrantZonePhaseAsync(string definitionId,Guid eventId,int phase,
        IReadOnlyDictionary<Guid,(string ClassId,int Level)> qualified,DateTimeOffset now,CancellationToken ct)
    {
        var definition=MinorWorldEventCatalog.Resolve(definitionId);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        List<WorldEventParticipationEntity> rows=[];
        foreach(var pair in qualified.OrderBy(p=>p.Key)){
            var id=Guid.NewGuid();
            if(await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO adventure_event_receipts(id,event_id,phase,character_id)
                VALUES({id},{eventId},{phase},{pair.Key}) ON CONFLICT DO NOTHING
                """,ct)==0)continue;
            rows.Add(new(){Id=id,WorldEventInstanceId=eventId,PhaseNumber=phase,CharacterId=pair.Key,
                ClassId=pair.Value.ClassId,LevelSnapshot=pair.Value.Level,Qualified=true});
        }
        await PayPhaseAsync(definition,eventId,phase,rows,now,ct);
        foreach(var row in rows.Where(p=>p.RewardStatus=="granted")){
            string json=JsonSerializer.Serialize(ToRewardSnapshot(row),JsonOptions);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE adventure_event_receipts SET payload={json} WHERE id={row.Id}",ct);
        }
        await tx.CommitAsync(ct);
    }

    private async Task PayPhaseAsync(MinorWorldEventDefinition eventDefinition,Guid eventId,int phase,
        List<WorldEventParticipationEntity> participations,DateTimeOffset now,CancellationToken cancellationToken)
    {
        var phaseDefinition=eventDefinition.Phase(phase);
        if (participations.Count == 0) return;
        var thresholds = await db.ProgressionLevelThresholds.AsNoTracking().OrderBy(item => item.Level).ToListAsync(cancellationToken);
        foreach (var participation in participations)
        {
            var character = await db.Characters.FirstOrDefaultAsync(item => item.Id == participation.CharacterId, cancellationToken);
            var characterClass = await db.CharacterClasses.FirstOrDefaultAsync(item =>
                item.CharacterId == participation.CharacterId && item.ClassId == participation.ClassId, cancellationToken);
            if (character is null || characterClass is null)
            {
                participation.RewardStatus = "ineligible";
                participation.StateVersion++;
                participation.RowVersion++;
                continue;
            }

            var baseXp = phaseDefinition.BaseClassExperience;
            var xpPerk = await guildProgression.ResolveCharacterExperienceAsync(character.Id, cancellationToken);
            var xpAward = GuildProgressionPolicy.ApplyCharacterExperienceBonus(baseXp, xpPerk.ValueBasisPoints);
            await guildProgression.StageExperienceContributionAsync(
                character.Id, baseXp, "world_event_phase", $"{eventId:D}:{phase}", participation.Id, now, cancellationToken);
            var previousLevel = characterClass.Level;
            var progression = ProgressionCalculator.ApplyExperience(
                characterClass.Level, characterClass.Experience, xpAward, thresholds, ProgressionPolicy.MaximumLevel);
            characterClass.Level = progression.NewLevel;
            characterClass.Experience = progression.NewExperience;
            characterClass.UnspentProgressionPoints = checked(characterClass.UnspentProgressionPoints + progression.ProgressionPointsAwarded);
            characterClass.LastPlayedAt = now;
            await classAbilityReconciliationService.ReconcileAsync(characterClass, cancellationToken);
            if (string.Equals(character.CurrentClassId, characterClass.ClassId, StringComparison.OrdinalIgnoreCase))
            {
                character.LevelSummary = JsonSerializer.Serialize(new
                {
                    currentClassId = characterClass.ClassId,
                    level = characterClass.Level,
                    experience = characterClass.Experience,
                    unspentProgressionPoints = characterClass.UnspentProgressionPoints
                }, JsonOptions);
                character.UpdatedAt = now;
            }

            var levelGold = Math.Max(3L, 4L + 2L * Math.Clamp(participation.LevelSnapshot, 1, 50));
            var baseGold = checked(levelGold * phaseDefinition.GoldLevelMultiplier);
            var goldPerk = await guildProgression.ResolveGoldEarnedAsync(character.Id, cancellationToken);
            var goldAward = GuildProgressionPolicy.ApplyPositiveBonus(baseGold, goldPerk.ValueBasisPoints);
            var goldMutation = await goldTransactionAuthority.CreditAsync(
                character.Id, goldAward, "world_event_phase", $"{eventId:D}:{phase}", participation.Id,
                new { eventId, phase, baseGold, guildPerkKey = goldPerk.PerkKey, guildPerkBasisPoints = goldPerk.ValueBasisPoints },
                now, cancellationToken);
            if (!goldMutation.Success) throw new InvalidOperationException($"World event Gold reward could not be credited safely: {goldMutation.ResultCode}.");

            var loot = phaseDefinition.RewardPolicyKey switch
            {
                "none" => new List<MinorWorldEventRewardItemSnapshot>(),
                "slime_bloom_bloomheart_rare_reagents" => await GrantBloomheartRareReagentsAsync(
                    eventDefinition, eventId, participation, character, previousLevel, now, cancellationToken),
                _ => throw new InvalidOperationException($"World event reward policy '{phaseDefinition.RewardPolicyKey}' is not implemented.")
            };

            participation.ClassExperienceAwarded = xpAward;
            participation.BonusExperienceAwarded = ExperienceBreakdown.Bonus(xpAward, baseXp);
            participation.ClassExperienceAfter = characterClass.Experience;
            participation.PreviousLevel = previousLevel;
            participation.NewLevel = characterClass.Level;
            participation.ProgressionPointsAwarded = progression.ProgressionPointsAwarded;
            participation.UnspentProgressionPoints = characterClass.UnspentProgressionPoints;
            participation.GoldAwarded = goldAward;
            participation.GoldBalanceAfter = goldMutation.BalanceAfter;
            participation.LootJson = JsonSerializer.Serialize(loot, JsonOptions);
            participation.RewardStatus = "granted";
            participation.RewardGrantedAt = now;
            participation.StateVersion++;
            participation.RowVersion++;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<List<MinorWorldEventRewardItemSnapshot>> GrantBloomheartRareReagentsAsync(
        MinorWorldEventDefinition eventDefinition, Guid eventId, WorldEventParticipationEntity participation, CharacterEntity character,
        int actualActiveClassLevelBeforeReward, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var result = new List<MinorWorldEventRewardItemSnapshot>();
        if (actualActiveClassLevelBeforeReward < MinorWorldEventCatalog.SlimeBloomBloomheartRareReagentMinimumClassLevel)
            return result;

        if (DeterministicBasisPoints(eventId, participation.CharacterId, "elite-rare-drop")
            < MinorWorldEventCatalog.SlimeBloomBloomheartEliteRareReagentChanceBasisPoints)
        {
            var eliteId = DeterministicChoice(EliteRareReagentIds, eventId, participation.CharacterId, "elite-rare-item");
            await GrantRareItemAsync(eventDefinition, eliteId, eventId, participation, character, now, result, cancellationToken);
        }

        if (DeterministicBasisPoints(eventId, participation.CharacterId, "boss-signature-drop")
            < MinorWorldEventCatalog.SlimeBloomBloomheartBossRareReagentChanceBasisPoints)
        {
            var bossId = DeterministicChoice(BossRareReagentIds, eventId, participation.CharacterId, "boss-signature-item");
            await GrantRareItemAsync(eventDefinition, bossId, eventId, participation, character, now, result, cancellationToken);
        }
        return result;
    }

    private async Task GrantRareItemAsync(
        MinorWorldEventDefinition eventDefinition, string itemDefinitionId, Guid eventId, WorldEventParticipationEntity participation, CharacterEntity character,
        DateTimeOffset now, List<MinorWorldEventRewardItemSnapshot> output, CancellationToken cancellationToken)
    {
        var definition = await db.ItemDefinitions.FirstOrDefaultAsync(item => item.Id == itemDefinitionId && item.IsEnabled, cancellationToken)
            ?? throw new InvalidOperationException($"World event rare reagent {itemDefinitionId} is not enabled.");
        var addition = await inventoryItemMutationAuthority.AddAsync(character.Id, definition, 1, now, cancellationToken: cancellationToken);
        if (addition.Success)
        {
            output.Add(new MinorWorldEventRewardItemSnapshot(definition.Id, definition.Name, definition.IconKey, definition.Rarity, 1, "inventory"));
            return;
        }

        // Full bags must never roll back a shared boss kill. Put the already-earned item into
        // the existing mail escrow system so it can be claimed later through the normal mailbox.
        var mailId = Guid.NewGuid();
        var escrowItem = new InventoryItemEntity
        {
            Id = Guid.NewGuid(), CharacterId = character.Id, ItemDefinitionId = definition.Id, Quantity = 1,
            ContainerType = "mail_escrow", ContainerSlot = null, PreferredInventorySlot = null,
            BindingStatus = EconomyPolicy.ResolveInitialBindingStatus(definition.BindingRule),
            StackKey = $"world-event:{eventId:N}:{participation.Id:N}:{definition.Id}:{Guid.NewGuid():N}",
            InstanceStats = "{}", CreatedAt = now, UpdatedAt = now, RowVersion = 1
        };
        db.InventoryItems.Add(escrowItem);
        db.PlayerMailMessages.Add(new PlayerMailMessageEntity
        {
            Id = mailId, SenderUserId = null, SenderCharacterId = null, SenderCharacterNameSnapshot = eventDefinition.MailSenderName,
            RecipientUserId = character.UserId, RecipientCharacterId = character.Id, RecipientCharacterNameSnapshot = character.Name,
            MailKind = MailKind.System, SourceType = "world_event_reward", SourceKey = $"{eventId:D}:{participation.PhaseNumber}:{definition.Id}",
            Subject = eventDefinition.MailSubject, Body = eventDefinition.MailOverflowBody,
            GoldAmount = 0, PostageGold = 0, Status = MailStatus.Delivered, SentAt = now, ExpiresAt = null, UpdatedAt = now, RowVersion = 1
        });
        db.PlayerMailItemAttachments.Add(new PlayerMailItemAttachmentEntity
        {
            Id = Guid.NewGuid(), MailMessageId = mailId, LineNumber = 1, InventoryItemId = escrowItem.Id,
            ItemDefinitionId = definition.Id, ItemNameSnapshot = definition.Name, IconKeySnapshot = definition.IconKey,
            RaritySnapshot = definition.Rarity, Quantity = 1, OriginalStackKey = escrowItem.StackKey,
            CreatedAt = now, UpdatedAt = now, RowVersion = 1
        });
        db.SocialNotifications.Add(new SocialNotificationEntity
        {
            Id = Guid.NewGuid(), UserId = character.UserId, NotificationType = SocialNotificationType.MailReceived,
            ActorDisplayNameSnapshot = eventDefinition.MailSenderName, EntityType = "mail", EntityId = mailId.ToString("D"),
            PayloadJson = JsonSerializer.Serialize(new { mailKind = MailKind.System, sourceType = "world_event_reward", eventId, itemDefinitionId = definition.Id }, JsonOptions),
            CreatedAt = now
        });
        output.Add(new MinorWorldEventRewardItemSnapshot(definition.Id, definition.Name, definition.IconKey, definition.Rarity, 1, "mail"));
    }

    private static MinorWorldEventRewardSnapshot ToRewardSnapshot(WorldEventParticipationEntity row) => new(
        row.Id, row.WorldEventInstanceId, row.PhaseNumber, row.ClassId,
        row.ClassExperienceAwarded, row.ClassExperienceAfter, row.PreviousLevel, row.NewLevel,
        row.ProgressionPointsAwarded, row.UnspentProgressionPoints, row.GoldAwarded, row.GoldBalanceAfter,
        DeserializeRewardLoot(row.LootJson), row.RewardGrantedAt ?? row.LastQualifiedAt,
        row.BonusExperienceAwarded);

    private static IReadOnlyList<MinorWorldEventRewardItemSnapshot> DeserializeRewardLoot(string json) =>
        string.IsNullOrWhiteSpace(json)
            ? Array.Empty<MinorWorldEventRewardItemSnapshot>()
            : JsonSerializer.Deserialize<List<MinorWorldEventRewardItemSnapshot>>(json, JsonOptions) ?? [];

    private static int DeterministicBasisPoints(Guid eventId, Guid characterId, string purpose)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{eventId:N}|{characterId:N}|{purpose}"));
        return BitConverter.ToUInt16(hash, 0) % 10_000;
    }

    private static string DeterministicChoice(IReadOnlyList<string> values, Guid eventId, Guid characterId, string purpose)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{eventId:N}|{characterId:N}|{purpose}"));
        return values[(int)(BitConverter.ToUInt32(hash, 0) % (uint)values.Count)];
    }

}
