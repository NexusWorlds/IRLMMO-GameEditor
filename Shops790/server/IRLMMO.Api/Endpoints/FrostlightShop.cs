using IRLMMO.Authoring;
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
    private static volatile MarketListing[] current=ShopRules.Defaults();
    internal static void Install(MarketListing[]? offers){
        var next=offers?.ToArray()??ShopRules.Defaults();
        ShopRules.Validate(next);
        current=next;
    }
    private static string Version(MarketListing offer)=>Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(offer)));
    private static string? Pet(MarketListing offer)=>offer.Vendor==ShopRules.Pipkin?
        offer.ItemId["festival_gift_".Length..]:null;

    public static async Task<object> Visit(IrlmmoDbContext db,IServiceProvider services,CharacterEntity character,
        string? choice,DateTimeOffset now,CancellationToken ct,string vendor=FestivalStock.Decorations,bool marketCurrencies=false)
    {
        var id=character.Id;
        var choices=new List<object>();
        object Page(string text)=>new{text,choices,canTrade=Frostlight.Active(now,true)};
        void Option(string key,string label)=>choices.Add(new{id="winter:"+key,label});
        if(!Frostlight.Active(now,true))return Page("The market is closed. I will keep your tokens safe until next Frostlight.");
        if(!FestivalStock.Vendor(vendor))return new{text="This stall is closed.",canTrade=false};
        if(string.IsNullOrEmpty(choice)||choice=="winter:trade"||choice.StartsWith("winter:tasks:",StringComparison.Ordinal))
            return Page(vendor switch{
                ShopRules.Merry=>WorldObjectiveCatalog.FestivalContent.MarketGreeting,
                ShopRules.Holly=>"Try on a festive outfit. Each piece replaces the gear in its slot.",
                _=>"Choose a holiday companion. Open the parcel to welcome your new friend."
            });
        var parts=choice.Split(':');
        var snapshot=current;
        var goods=new Dictionary<string,MarketListing>();
        foreach(var entry in snapshot.Where(o=>o.Vendor==vendor && o.Enabled &&
            (marketCurrencies||o.CurrencyType==ShopRules.Tokens && o.Quantity==1))){
            if(Pet(entry) is {} pet&&!await FestivalStock.Available(db,pet,ct))continue;
            goods.Add(entry.Id,entry);
        }
        var notice=parts is ["winter","buy" or "order",..]?"Offer changed. Check the current price and choose again.":"";
        int packs=1;
        if(notice!="" && parts.Length is 7 or 8 && goods.TryGetValue(parts[2],out var good) &&
            long.TryParse(parts[3],out var revision) && Guid.TryParseExact(parts[4],"N",out var action) && action!=Guid.Empty &&
            int.TryParse(parts[5],out var price) && price==good.Price && parts[6]==Version(good) &&
            (parts.Length==7||marketCurrencies&&int.TryParse(parts[7],out packs)) && packs>=1 && packs<=good.MaximumPurchase){
            var key=good.ItemId;
            long total=checked((long)price*packs);
            int count=checked(good.Quantity*packs);
            var locks=services.GetRequiredService<EconomyRowLockService>();
            var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
            notice=await services.GetRequiredService<SerializableEconomyExecutor>().ExecuteAsync("frostlight_purchase",async token=>{
                await locks.LockInventoryStatesAsync([id],token);
                await locks.LockDestinationStacksAsync([id],token);
                if(good.CurrencyType==ShopRules.Gold)await locks.LockGoldBalancesAsync([id],token);
                if(await db.CurrencyLedgerEntries.AnyAsync(x=>x.CharacterId==id && x.ClientActionId==action,token))
                    return "That order was already filled.";
                if(!Frostlight.Active(services.GetRequiredService<TimeProvider>().GetUtcNow(),true))
                    return "The market is closed.";
                if(Pet(good) is {} pet){
                    if(!await FestivalStock.Available(db,pet,token))return "This companion is no longer available.";
                    if(await FestivalStock.Owned(db,id,pet,token))return "You already have this companion or its parcel.";
                }
                if(key.StartsWith("festival_santa_")&&await db.InventoryItems.AnyAsync(i=>i.CharacterId==id&&i.ItemDefinitionId==key&&i.Quantity>0,token))
                    return "You already have that piece.";
                var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id && x.CurrencyType==good.CurrencyType,token);
                if(wallet==null||wallet.RowVersion!=revision||wallet.Balance<total)return "Your balance changed. Please choose again.";
                var item=await db.ItemDefinitions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==key&&x.IsEnabled,token);
                if(item==null)return "That item is unavailable.";
                if(!ReferenceEquals(current,snapshot))return "The shop changed. Reopen it before buying.";
                var delivery=new CombatLootDelivery(db,inventory,action,character,now);
                var granted=await delivery.GrantAsync(item,count,token);
                if(granted.QuantityAwarded==0)return "Already owned. No funds were spent.";
                if(granted.QuantityAwarded!=count)throw new InvalidOperationException("Could not deliver the entire pack.");
                delivery.StageOverflow();
                if(good.CurrencyType==ShopRules.Tokens)FrostlightWallet.Stage(db,wallet,-total,action,Frostlight.Market,key,now);
                else{
                    var debit=await services.GetRequiredService<GoldTransactionAuthority>().DebitAsync(
                        id,total,Frostlight.Market,key,action,new{vendor,good.Id,count},now,token);
                    if(!debit.Success)throw new InvalidOperationException(debit.Message);
                }
                return $"Enjoy your {item.Name}! Check your mail if your bag was full.";
            },ct);
        }
        var balances=await db.CharacterCurrencyBalances.AsNoTracking().Where(x=>x.CharacterId==id &&
            (x.CurrencyType==Frostlight.Currency||x.CurrencyType==ShopRules.Gold)).ToListAsync(ct);
        var amount=balances.FirstOrDefault(x=>x.CurrencyType==Frostlight.Currency)?.Balance??0;
        var gold=balances.FirstOrDefault(x=>x.CurrencyType==ShopRules.Gold)?.Balance??0;
        string Quote(MarketListing o){
            var stamp=balances.FirstOrDefault(x=>x.CurrencyType==o.CurrencyType)?.RowVersion??0;
            return $"{o.Id}:{stamp}:{Guid.NewGuid():N}:{o.Price}:{Version(o)}";
        }
        var ids=goods.Values.Select(o=>o.ItemId).ToArray();
        var items=await db.ItemDefinitions.AsNoTracking().Where(i=>i.IsEnabled&&ids.Contains(i.Id))
            .Select(i=>new{i.Id,i.Name,i.Description,i.IconKey,i.Rarity}).ToDictionaryAsync(i=>i.Id,ct);
        if(choice=="winter:shop"||parts is ["winter","order",..]){
            var offers=new List<object>();
            foreach(var o in goods.Values){
                if(!items.TryGetValue(o.ItemId,out var product))continue;
                offers.Add(new{
                    offerKey=o.Id,offerVersionToken="winter:order:"+Quote(o),
                    itemDefinitionId=product.Id,displayName=product.Name,product.Description,product.IconKey,product.Rarity,
                    currencyType=o.CurrencyType==ShopRules.Gold?"Gold":"Tokens",unitPrice=o.Price,
                    grantedQuantity=o.Quantity,maximumPurchaseQuantity=marketCurrencies?o.MaximumPurchase:1
                });
            }
            return new{catalogue=new{npcDefinitionId=vendor,characterGold=gold,tokenBalance=amount,canSell=false,offers,notice}};
        }
        // Retain the token-only dialogue used by older clients.
        if(parts.Length==2&&goods.TryGetValue(parts[1],out var legacy)&&legacy.CurrencyType==ShopRules.Tokens&&
            legacy.Quantity==1&&items.TryGetValue(legacy.ItemId,out var productInfo)){
            if(amount>=legacy.Price)Option("buy:"+Quote(legacy),$"Spend {legacy.Price} tokens");
            Option("list","Back to market");
            return Page($"{productInfo.Name} costs {legacy.Price} tokens. You have {amount}.");
        }
        var stock=goods.Values.Where(o=>o.CurrencyType==ShopRules.Tokens&&o.Quantity==1&&items.ContainsKey(o.ItemId)).ToArray();
        int page=parts.Length==3&&parts[1]=="page"&&int.TryParse(parts[2],out var n)?Math.Clamp(n,0,(stock.Length-1)/3):0;
        foreach(var o in stock.Skip(page*3).Take(3))Option(o.Id,$"{items[o.ItemId].Name} ({o.Price})");
        if(stock.Length>3)Option("page:"+((page+1)*3>=stock.Length?0:page+1),"More decorations");
        return Page($"{notice} You have {amount} Frostlight Tokens.".Trim());
    }
}
