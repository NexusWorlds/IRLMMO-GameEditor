using System.Text.Json;
using IRLMMO.Authoring;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Mail;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("IRLMMO.Tests")]
namespace IRLMMO.Infrastructure.Progression;

public sealed partial class LifetimeProgressionService
{
    private static readonly Lazy<List<Award>> Authored = new(() =>
    {
        using var stream=typeof(Award).Assembly.GetManifestResourceStream("IRLMMO.Core.Progression.Achievements.json");
        if(stream==null)return [];
        return Award.Validate(JsonSerializer.Deserialize<List<Award>>(stream,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Empty achievements file."));
    });

    internal List<Award>? CatalogueOverride { get; init; }
    private List<Award> CurrentAwards => CatalogueOverride ?? (db.Database.IsRelational()?IRLMMO.Core.Gameplay.PublishedWorld.Current.Awards ?? Authored.Value:[]);

    // Called inside the existing serializable lifetime transaction. Do not
    // delete historical definitions, reset earned rows or pay on acknowledgement.
    private async Task<List<AchievementDefinitionEntity>> CatalogueAsync(IEnumerable<Award> rules,CancellationToken ct)
    {
        var rows=await db.AchievementDefinitions.Where(d=>d.IsCurrent).ToListAsync(ct);
        var result=new List<AchievementDefinitionEntity>();
        foreach(var rule in rules)
        {
            var row=rows.SingleOrDefault(d=>d.Key==rule.Key);
            if(row==null)
            {
                row=new AchievementDefinitionEntity{Key=rule.Key};
                db.AchievementDefinitions.Add(row);
            }
            else rows.Remove(row);
            row.Name=rule.Title;
            row.ScopeType=rule.Scope;
            row.Description=rule.Description+(string.IsNullOrEmpty(rule.Honor)?"":" · Title: "+rule.Honor);
            row.Category=rule.Category;
            row.DisplayOrder=rule.Order;
            row.IconKey=rule.Icon;
            row.IsHidden=rule.Hidden;
            row.IsEnabled=rule.Enabled;
            row.StatisticKey=rule.Requirements[0].Statistic;
            row.TargetValue=rule.Target;
            if(row.IsEnabled)result.Add(row);
        }
        result.AddRange(rows.Where(d=>d.IsEnabled).OrderBy(d=>d.DisplayOrder));
        return result;
    }

    private async Task AwardMailAsync(AuthenticatedCharacterContext context,Award award,Guid scopeId,
        int version,DateTimeOffset now,CancellationToken ct)
    {
        if(award.Gold==0 && award.ItemId.Length==0)return;
        var character=context.Character;
        var mailId=Guid.NewGuid();
        if(award.ItemId.Length>0)
        {
            var item=await db.ItemDefinitions.AsNoTracking().SingleOrDefaultAsync(i=>i.Id==award.ItemId,ct);
            if(item==null||!item.IsEnabled||award.Quantity>item.StackLimit||item.IsUnique&&award.Quantity!=1)
                throw new InvalidDataException("Invalid achievement reward stack for "+award.Key);
            var escrow=new InventoryItemEntity
            {
                Id=Guid.NewGuid(),CharacterId=character.Id,ItemDefinitionId=item.Id,Quantity=award.Quantity,
                ContainerType="mail_escrow",BindingStatus=EconomyPolicy.ResolveInitialBindingStatus(item.BindingRule),
                StackKey=$"achievement:{mailId:N}",InstanceStats="{}",CreatedAt=now,UpdatedAt=now,RowVersion=1
            };
            db.InventoryItems.Add(escrow);
            db.PlayerMailItemAttachments.Add(new PlayerMailItemAttachmentEntity
            {
                Id=Guid.NewGuid(),MailMessageId=mailId,LineNumber=1,InventoryItemId=escrow.Id,
                ItemDefinitionId=item.Id,ItemNameSnapshot=item.Name,IconKeySnapshot=item.IconKey,
                RaritySnapshot=item.Rarity,Quantity=award.Quantity,OriginalStackKey=escrow.StackKey,
                CreatedAt=now,UpdatedAt=now,RowVersion=1
            });
        }
        db.PlayerMailMessages.Add(new PlayerMailMessageEntity
        {
            Id=mailId,SenderCharacterNameSnapshot="Achievements",RecipientUserId=context.UserId,
            RecipientCharacterId=character.Id,RecipientCharacterNameSnapshot=character.Name,
            MailKind=MailKind.System,SourceType="achievement",SourceKey=$"{scopeId:N}:{award.Key}:{version}",
            Subject=award.Title,Body="You earned this achievement. Claim your reward here.",
            GoldAmount=award.Gold,Status=MailStatus.Delivered,SentAt=now,UpdatedAt=now,RowVersion=1
        });
    }
}
