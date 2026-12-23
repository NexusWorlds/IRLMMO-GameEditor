using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static class FrostlightShop
{
    const string Prefix="item.home.furniture.frostlight_";
    static readonly Dictionary<string,int> Costs=new(){
        ["gifts"]=10,["stool"]=10,["sapling"]=15,["stockings"]=15,
        ["star"]=20,["garland"]=20,["icicles"]=20,["lights"]=20,
        ["bell_wreath"]=25,["ice_wreath"]=25,["pine"]=25,["snowman"]=30,
        ["tree"]=40,["antlers"]=45,["tapestry"]=50,["sleigh"]=65,["tree_grand"]=100
    };
    public static async Task<object> Visit(IrlmmoDbContext db,IServiceProvider services,CharacterEntity character,
        string? choice,DateTimeOffset now,CancellationToken ct)
    {
        var id=character.Id;
        var choices=new List<object>();
        object Page(string text)=>new{text,choices};
        void Option(string key,string label)=>choices.Add(new{id="winter:"+key,label});
        if(!Frostlight.Active(now,true))return Page("The market is closed. I will keep your tokens safe until next Frostlight.");
        string[] parts=choice?.Split(':')??[];
        var notice="";
        if(parts.Length==5 && parts[0]=="winter" && parts[1]=="buy" && Costs.TryGetValue(parts[2],out var price)
            && long.TryParse(parts[3],out var revision) && Guid.TryParseExact(parts[4],"N",out var action) && action!=Guid.Empty){
            var key=Prefix+parts[2];
            var locks=services.GetRequiredService<EconomyRowLockService>();
            var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
            notice=await services.GetRequiredService<SerializableEconomyExecutor>().ExecuteAsync("frostlight_purchase",async token=>{
                await locks.LockInventoryStatesAsync([id],token);
                await locks.LockDestinationStacksAsync([id],token);
                if(await db.CurrencyLedgerEntries.AnyAsync(x=>x.CharacterId==id && x.CurrencyType==Frostlight.Currency &&
                    x.ClientActionId==action,token))return "That order was already filled.";
                var row=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id && x.CurrencyType==Frostlight.Currency,token);
                if(row==null || row.RowVersion!=revision || row.Balance<price)return "Your balance changed. Please choose again.";
                var item=await db.ItemDefinitions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==key && x.IsEnabled,token);
                if(item==null)return "That decoration is unavailable.";
                var delivery=new CombatLootDelivery(db,inventory,action,character,now);
                var granted=await delivery.GrantAsync(item,1,token);
                if(granted.QuantityAwarded!=1)return "You already own that decoration. No tokens were spent.";
                delivery.StageOverflow();
                FrostlightWallet.Stage(db,row,-price,action,Frostlight.Market,key,now);
                return $"Enjoy your {item.Name}! Check your mail if your bag was full.";
            },ct);
        }
        var balance=await db.CharacterCurrencyBalances.AsNoTracking().SingleOrDefaultAsync(x=>x.CharacterId==id &&
            x.CurrencyType==Frostlight.Currency,ct);
        var amount=balance?.Balance??0;
        var names=await db.ItemDefinitions.AsNoTracking().Where(i=>i.IsEnabled&&i.Id.StartsWith(Prefix))
            .ToDictionaryAsync(i=>i.Id,i=>i.Name,ct);
        if(parts.Length==2 && parts[0]=="winter" && Costs.TryGetValue(parts[1],out var cost) &&
            names.TryGetValue(Prefix+parts[1],out var name)){
            if(amount>=cost && balance!=null)Option($"buy:{parts[1]}:{balance.RowVersion}:{Guid.NewGuid():N}",$"Spend {cost} tokens");
            Option("list","Back to market");
            return Page($"{name} costs {cost} tokens. You have {amount}."+ (amount<cost?" Come back after another victory.":""));
        }
        var stock=Costs.Where(p=>names.ContainsKey(Prefix+p.Key)).ToArray();
        if(stock.Length==0)return Page("My decorations are still being unpacked. You have "+amount+" Frostlight Tokens.");
        int page=parts.Length==3 && parts[1]=="page"&&int.TryParse(parts[2],out var n)?Math.Clamp(n,0,(stock.Length-1)/3):0;
        foreach(var pair in stock.Skip(page*3).Take(3))Option(pair.Key,$"{names[Prefix+pair.Key]} ({pair.Value})");
        if(stock.Length>3)Option("page:"+((page+1)*3>=stock.Length?0:page+1),"More decorations");
        return Page($"{notice} You have {amount} Frostlight Tokens. Earn 25 for your first victory each day and 10 for every other victory. Unspent tokens carry over.".Trim());
    }
}