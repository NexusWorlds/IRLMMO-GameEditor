using VancouverClock = IRLMMO.Authoring.VancouverClock;
using IRLMMO.Activities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Entities;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class ProjectService
{
    static async Task Pay(IrlmmoDbContext db,Guid id,int tokens,Guid action,string source,Season s,DateTimeOffset now,CancellationToken ct){
        if(tokens<=0)return;
        var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency,ct);
        if(wallet==null){
            wallet=new CharacterCurrencyBalanceEntity{CharacterId=id,CurrencyType=Frostlight.Currency};
            db.CharacterCurrencyBalances.Add(wallet);
        }
        FrostlightWallet.Stage(db,wallet,tokens,action,source,s.Id,now);
    }
    public sealed class Entry {
        public string? Decorations {get;set;}
        public string Receipt {get;set;}="";
        public long Spirit {get;set;}
        public int Tokens {get;set;}
        public Guid Player {get;set;}
        public Guid? Guild {get;set;}
        public DateTimeOffset At {get;set;}
    }
    static Task<List<Entry>> History(IrlmmoDbContext db,Season s,Guid id,CancellationToken ct)=>
        db.Database.SqlQuery<Entry>($"""
            SELECT decorations AS "Decorations",receipt AS "Receipt", spirit AS "Spirit", tokens AS "Tokens", player AS "Player",guild AS "Guild",at_utc AS "At"
            FROM season_project_entries WHERE edition={s.Id} AND player={id}
            """).ToListAsync(ct);
    static string Day(DateTimeOffset stamp)=>VancouverClock.Day(stamp);
    static int Spent(List<Entry> entries,DateTimeOffset time)=>entries.Where(e=>e.Receipt.StartsWith("donate:")&&Day(e.At)==Day(time)).Sum(e=>e.Tokens);
    static async Task<string> Donate(IServiceProvider services,Season s,EconomyActor actor,string command,Guid action,DateTimeOffset now,CancellationToken ct){
        var id=actor.CharacterId;
        var db=services.GetRequiredService<IrlmmoDbContext>();
        var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
        var locks=services.GetRequiredService<EconomyRowLockService>();
        var r=s.Rules;
        var amounts=command.Split(',').Select(v=>int.TryParse(v,out int n)?n:-1).ToArray();
        if(amounts.Length!=r.Offers.Length||amounts.Any(v=>v is <0 or >999)||amounts.Sum()==0||action==Guid.Empty)
            throw new InvalidDataException("Choose at least one available bundle.");
        return await services.GetRequiredService<SerializableEconomyExecutor>().ExecuteAsync("project_donate",async token=>{
            await locks.LockInventoryStatesAsync([id],token);
            await locks.LockDestinationStacksAsync([id],token);
            var history=await History(db,s,id,token);
            var key="donate:"+action;
            if(history.Any(e=>e.Receipt==key))return "This donation was already recorded.";
            var requested=amounts.Select((n,i)=>n*r.Offers[i].Tokens).Sum();
            var credit=r.Paid(requested,Spent(history,now),now);
            if(credit!=requested)throw new InvalidDataException("This donation exceeds the remaining daily token limit. Nothing was donated. Reopen the project.");
            // The client action deduplicates requests. Each inventory provenance row
            // must instead reference the server-created economy_operations primary key.
            var operations=services.GetRequiredService<EconomyOperationAuthority>();
            var hash=EconomyRequestHasher.Hash(new{Edition=s.Id,s.Revision,actor.CharacterId,Amounts=amounts});
            var acquired=await operations.AcquireAsync(actor,"project_donate",action,hash,now,token);
            if(acquired.HashMismatch)throw new InvalidDataException("This request was already used for another donation.");
            if(!acquired.Acquired)throw new InvalidDataException("Donation already submitted. Check the project journal.");
            var operation=acquired.Operation;
            var given=new Dictionary<string,int>();
            int spirit=0;
            for(int i=0;i<amounts.Length;i++){
                if(amounts[i]==0)continue;
                var o=r.Offers[i];
                var result=await inventory.ConsumeDefinitionAsync(id,o.Material,amounts[i]*o.Count,now,operation.Id,token);
                if(!result.Success)throw new InvalidDataException($"Check your bag for {TreeRecipe.ItemName(o.Material)}. Nothing was donated.");
                if(TreeRecipe.Find(o.Material)!=null)given.Add(o.Material,amounts[i]*o.Count);
                spirit+=amounts[i]*o.Spirit*r.Rate(now);
            }
            if(await Record(db,s,id,key,now,spirit,credit,token,given.Count>0?System.Text.Json.JsonSerializer.Serialize(given):null)!=1)throw new InvalidDataException("Donation already recorded.");
            if(spirit>0)await FestivalJournal.Record(db,id,"tree",key,now,token);
            await Pay(db,id,credit,action,"project_donate",s,now,token);
            await new IRLMMO.Infrastructure.Guilds.GuildProgressionService(db).StageExperienceContributionAsync(id,spirit,"tree_donation",s.Id,operation.Id,now,token);
            EconomyOperationAuthority.Complete(operation,"project_donated",
                System.Text.Json.JsonSerializer.Serialize(new{Edition=s.Id,Receipt=key,Spirit=spirit,Tokens=credit,Bundles=amounts}),now);
            var message=given.Count switch{
                0=>"Supplies delivered!",
                1=>$"You brought {given.First().Value} × {TreeRecipe.Find(given.First().Key)!.Title} to the tree!",
                _=>$"You brought {given.Values.Sum()} decorations to the tree!"
            };
            return $"{message} +{spirit:N0} Spirit • +{credit} tokens.";
        },ct);
    }
    public static readonly string?[] Furniture=[null,"garland",null,"lights","tree"];
    static async Task<string> Collect(IServiceProvider services,Season s,Guid id,DateTimeOffset now,bool closing,CancellationToken ct,List<string>? reveal=null){
        var r=s.Rules;
        if(now<r.CelebrationUtc||!closing&&now>=s.End)throw new InvalidDataException("Gifts open during the Frostlight Celebration.");
        var db=services.GetRequiredService<IrlmmoDbContext>();
        var locks=services.GetRequiredService<EconomyRowLockService>();
        var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
        return await services.GetRequiredService<SerializableEconomyExecutor>().ExecuteAsync("project_gifts",async token=>{
            reveal?.Clear();
            var character=await db.Characters.AsNoTracking().FirstOrDefaultAsync(x=>x.Id==id,token);
            if(character==null)return "";
            await locks.LockInventoryStatesAsync([id],token);
            await locks.LockDestinationStacksAsync([id],token);
            var goal=await Ensure(db,s,now,token);
            var all=await Total(db,s.Id,token);
            var history=await History(db,s,id,token);
            var personal=history.Sum(e=>e.Spirit);
            var action=Guid.NewGuid();
            var delivery=new CombatLootDelivery(db,inventory,action,character,now);
            int tokens=0,count=0,duplicates=0;
            for(int i=0;i<5;i++){
                if(!r.Earned(i,personal,all,goal)||await Record(db,s,id,"gift:"+i,now,0,r.Gifts[i],token)!=1)continue;
                tokens+=r.Gifts[i];count++;
                reveal?.Add($"+{r.Gifts[i]} Frostlight tokens");
                if(Furniture[i] is {} name){
                    var key="item.home.furniture.frostlight_"+name;
                    var item=await db.ItemDefinitions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==key&&x.IsEnabled,token);
                    if(item==null)throw new InvalidDataException("A gift is unavailable. Your rewards are still reserved.");
                    var granted=await delivery.GrantAsync(item,1,token);
                    if(granted.QuantityAwarded!=1){duplicates++;tokens+=5;reveal?.Add("+5 tokens for a duplicate");}
                    else reveal?.Add(item.Name);
                }
            }
            if(r.DailyGift>0)foreach(var day in history.Where(x=>x.At>=r.CelebrationUtc&&x.At<s.End).GroupBy(x=>Day(x.At)))
                if(day.Sum(e=>e.Spirit)>=r.DailySpirit&&await Record(db,s,id,"daily:"+day.Key,now,0,r.DailyGift,token)==1){
                    tokens+=r.DailyGift;count++;reveal?.Add($"+{r.DailyGift} daily tokens");
                }
            if(count==0)return "All available gifts have been collected.";
            delivery.StageOverflow();
            await Pay(db,id,tokens,action,"project_gifts",s,now,token);
            return $"{count} gifts collected • {tokens} tokens. "+(duplicates>0?$"Includes {duplicates*5} for duplicate decorations. ":"")+"Check mail for overflow.";
        },ct);
    }
}
