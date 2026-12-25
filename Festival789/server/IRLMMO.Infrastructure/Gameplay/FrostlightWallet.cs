using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
namespace IRLMMO.Infrastructure.Gameplay;

public static class FrostlightWallet
{
    // Stage in the fight's existing transaction. Never commit a balance separately from its receipt.
    public static async Task StageWins(IrlmmoDbContext db, Guid fight, Guid[] characters, DateTimeOffset now,CancellationToken ct)
    {
        var today=new DateTimeOffset(now.UtcDateTime.Date,TimeSpan.Zero);
        var history=await db.CurrencyLedgerEntries.AsNoTracking()
            .Where(x=>x.CurrencyType==Frostlight.Currency && x.SourceType==Frostlight.Victory &&
                characters.Contains(x.CharacterId) && (x.ClientActionId==fight || x.CreatedAt>=today))
            .Select(x=>new {x.CharacterId,x.ClientActionId}).ToListAsync(ct);
        var balances=await db.CharacterCurrencyBalances.Where(x=>x.CurrencyType==Frostlight.Currency&&characters.Contains(x.CharacterId))
            .ToDictionaryAsync(x=>x.CharacterId,ct);
        foreach(var id in characters.Distinct()){
            if(history.Any(x=>x.CharacterId==id&&x.ClientActionId==fight))continue;
            var first=!history.Any(x=>x.CharacterId==id);
            if(!balances.TryGetValue(id,out var row)){
                row=new CharacterCurrencyBalanceEntity{CharacterId=id,CurrencyType=Frostlight.Currency};
                db.CharacterCurrencyBalances.Add(row);
            }
            await FestivalJournal.Record(db,id,"boss",fight.ToString("D"),now,ct);
            Stage(db,row,Frostlight.Credit(first),fight,Frostlight.Victory,fight.ToString("D"),now);
        }
    }
    public static void Stage(IrlmmoDbContext db,CharacterCurrencyBalanceEntity row,long delta,Guid action,
        string source,string reference,DateTimeOffset now)
    {
        var total=checked(row.Balance+delta);
        if(row.CurrencyType!=Frostlight.Currency||total<0||delta==0)throw new InvalidOperationException("Invalid Frostlight transaction.");
        row.Balance=total;row.UpdatedAt=now;row.RowVersion++;
        db.CurrencyLedgerEntries.Add(new CurrencyLedgerEntryEntity{Id=Guid.NewGuid(),CharacterId=row.CharacterId,
            CurrencyType=row.CurrencyType,Amount=delta,BalanceAfter=total,ClientActionId=action,SourceType=source,
            SourceId=reference,MetadataJson="{}",CreatedAt=now});
    }
}
