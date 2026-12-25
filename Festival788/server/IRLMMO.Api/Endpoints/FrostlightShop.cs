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
        ["gifts"]=55,["stool"]=55,["sapling"]=55,["stockings"]=55,
        ["star"]=90,["garland"]=90,["icicles"]=90,["lights"]=90,
        ["bell_wreath"]=90,["ice_wreath"]=90,
        ["pine"]=110,["snowman"]=110,["tree"]=110,["antlers"]=110,["tapestry"]=110,
        ["sleigh"]=180,["tree_grand"]=180
    };
    public static async Task<object> Visit(IrlmmoDbContext db,IServiceProvider services,CharacterEntity character,
        string? choice,DateTimeOffset now,CancellationToken ct,string vendor=FestivalStock.Decorations)
    {
        var id=character.Id;
        var choices=new List<object>();
        object Page(string text)=>new{text,choices,canTrade=Frostlight.Active(now,true)};
        void Option(string key,string label)=>choices.Add(new{id="winter:"+key,label});
        if(!Frostlight.Active(now,true))return Page("The market is closed. I will keep your tokens safe until next Frostlight.");
        string[] parts=choice?.Split(':')??[];
        if(!FestivalStock.Vendor(vendor))return new{text="This stall is closed.",canTrade=false};
        if(vendor==FestivalStock.Decorations&&FestivalJournal.Open(now) is {Quests.Length:>0} season&&
            (string.IsNullOrEmpty(choice)||choice=="winter:home"||choice.StartsWith("winter:tasks:",StringComparison.Ordinal)))
            return await FestivalBoard.Visit(db,services,id,choice,season,now,ct);
        var goods=new Dictionary<string,FestivalStock.Good>();
        if(vendor==FestivalStock.Decorations){
            if(choice=="winter:trade")return Page("Take your pick of the decorations. All prices are in Frostlight tokens.");
            foreach(var pair in Costs)goods.Add(pair.Key,new(Prefix+pair.Key,pair.Value));
        }else if(vendor==FestivalStock.Costumes){
            foreach(var piece in FestivalStock.Outfit)goods.Add(piece.Code,new(FestivalStock.Item(piece),FestivalStock.CostumePrice));
        }else{
            foreach(var pet in FestivalStock.Companions)
                if(await FestivalStock.Available(db,pet,ct))
                    goods.Add(pet,new("festival_gift_"+pet,FestivalStock.PetPrice,pet));
        }
        // A catalogue left open across a price change must never charge the new price on an old quote.
        bool ordering=parts is ["winter","buy" or "order",..];
        var notice=ordering?"Offer changed. Check the current token price and choose again.":"";
        if(ordering && parts.Length==6 && goods.TryGetValue(parts[2],out var good)
            && int.TryParse(parts[5],out var quoted) && quoted==good.Cost
            && long.TryParse(parts[3],out var revision) && Guid.TryParseExact(parts[4],"N",out var action) && action!=Guid.Empty){
            var key=good.Id;
            int price=good.Cost;
            var locks=services.GetRequiredService<EconomyRowLockService>();
            var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
            notice=await services.GetRequiredService<SerializableEconomyExecutor>().ExecuteAsync("frostlight_purchase",async token=>{
                await locks.LockInventoryStatesAsync([id],token);
                await locks.LockDestinationStacksAsync([id],token);
                if(await db.CurrencyLedgerEntries.AnyAsync(x=>x.CharacterId==id && x.CurrencyType==Frostlight.Currency &&
                    x.ClientActionId==action,token))return "That order was already filled.";
                if(!Frostlight.Active(services.GetRequiredService<TimeProvider>().GetUtcNow(),true))
                    return "The market is closed.";
                if(good.Pet is {} pet){
                    if(!await FestivalStock.Available(db,pet,token))return "This companion is no longer available.";
                    if(await FestivalStock.Owned(db,id,pet,token))return "You already have this companion or its parcel.";
                }
                if(vendor==FestivalStock.Costumes&&await db.InventoryItems.AnyAsync(i=>i.CharacterId==id&&i.ItemDefinitionId==key&&i.Quantity>0,token))
                    return "You already have that piece.";
                var row=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id && x.CurrencyType==Frostlight.Currency,token);
                if(row==null || row.RowVersion!=revision || row.Balance<price)return "Your balance changed. Please choose again.";
                var item=await db.ItemDefinitions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==key && x.IsEnabled,token);
                if(item==null)return "That decoration is unavailable.";
                var delivery=new CombatLootDelivery(db,inventory,action,character,now);
                var granted=await delivery.GrantAsync(item,1,token);
                if(granted.QuantityAwarded!=1)return "Already owned. No tokens were spent.";
                delivery.StageOverflow();
                FrostlightWallet.Stage(db,row,-price,action,Frostlight.Market,key,now);
                return $"Enjoy your {item.Name}! Check your mail if your bag was full.";
            },ct);
        }
        var balance=await db.CharacterCurrencyBalances.AsNoTracking().SingleOrDefaultAsync(x=>x.CharacterId==id &&
            x.CurrencyType==Frostlight.Currency,ct);
        var amount=balance?.Balance??0;
        // Use the standard vendor offer format while keeping the seasonal wallet separate from Gold.
        // Older builds still use the paged dialogue below.
        if(choice=="winter:shop" || parts is ["winter","order",..]){
            var stockIds=goods.Values.Select(g=>g.Id).ToArray();
            var items=await db.ItemDefinitions.AsNoTracking().Where(i=>i.IsEnabled && stockIds.Contains(i.Id))
                .Select(i=>new { i.Id,i.Name,i.Description,i.IconKey,i.Rarity })
                .ToDictionaryAsync(i=>i.Id,ct);
            var offers=new List<object>();
            foreach(var pair in goods){
                if(!items.TryGetValue(pair.Value.Id,out var product))continue;
                offers.Add(new {
                    offerKey=pair.Key,offerVersionToken=$"winter:order:{pair.Key}:{balance?.RowVersion??0}:{Guid.NewGuid():N}:{pair.Value.Cost}",
                    itemDefinitionId=product.Id,displayName=product.Name,product.Description,product.IconKey,product.Rarity,
                    currencyType="Tokens",unitPrice=pair.Value.Cost,grantedQuantity=1,maximumPurchaseQuantity=1
                });
            }
            return new {catalogue=new {npcDefinitionId=vendor,
                tokenBalance=amount,canSell=false,offers,notice}};
        }
        if(vendor==FestivalStock.Costumes)return Page($"Five Santa pieces, a candy cane and a wreath. They replace equipped gear. Each costs {FestivalStock.CostumePrice} Frostlight tokens.");
        if(vendor==FestivalStock.Pets)return Page($"Choose a holiday companion for {FestivalStock.PetPrice} Frostlight tokens. Open the parcel to welcome your new friend.");
        var names=await db.ItemDefinitions.AsNoTracking().Where(i=>i.IsEnabled&&i.Id.StartsWith(Prefix))
            .ToDictionaryAsync(i=>i.Id,i=>i.Name,ct);
        if(parts.Length==2 && parts[0]=="winter" && Costs.TryGetValue(parts[1],out var cost) &&
            names.TryGetValue(Prefix+parts[1],out var name)){
            if(amount>=cost && balance!=null)Option($"buy:{parts[1]}:{balance.RowVersion}:{Guid.NewGuid():N}:{cost}",$"Spend {cost} tokens");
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
