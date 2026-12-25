using System.IO;
using IRLMMO.Authoring;

namespace IRLMMO.GameEditor;

internal static class MarketEditor
{
    internal static MarketListing[] Offers(WorkspaceState state)=>
        SeasonalQuests.Current(state)?.MarketOffers??ShopRules.Defaults();

    internal static ContentRecord ForEditing(ContentRecord original,WorkspaceState state){
        var copy=ContentFiles.CopyRecord(original);
        if(copy is Npc npc && ShopRules.Seasonal(npc.Id)){
            npc.Shop.Clear();
            foreach(var row in Offers(state).Where(o=>o.Vendor==npc.Id))
                npc.Shop.Add(new ShopOffer{Id=row.Id,ItemId=row.ItemId,CurrencyType=row.CurrencyType,Price=row.Price,
                    Quantity=row.Quantity,MaximumPurchase=row.MaximumPurchase,Enabled=row.Enabled});
        }
        return copy;
    }
    internal static bool Matches(ContentRecord stored,ContentRecord edited,WorkspaceState state)=>
        ContentFiles.RecordsMatch(stored is Npc && ShopRules.Seasonal(stored.Id)?ForEditing(stored,state):stored,edited);

    internal static void Save(WorkspaceState state,ContentSnapshot world,Npc card,Npc stored){
        var current=Offers(state);
        var changes=new List<MarketListing>();
        foreach(var offer in card.Shop){
            if(offer.Price is <1 or >100000000)throw new InvalidDataException("Choose a price between 1 and 100,000,000.");
            if(offer.Enabled&&!world.Items.Any(i=>i.Id==offer.ItemId))
                throw new InvalidDataException("An item is missing. Sync the catalogue or unlist "+offer.ItemId+".");
            changes.Add(new(card.Id,offer.Id,offer.ItemId,(int)offer.Price,offer.Tender,
                offer.Quantity,offer.MaximumPurchase,offer.Enabled));
        }
        if(!changes.SequenceEqual(current.Where(r=>r.Vendor==card.Id))){
            var doc=SeasonalQuests.Current(state)??throw new InvalidDataException("Sync Frostlight or save its event draft first.");
            var next=current.Where(r=>r.Vendor!=card.Id).Concat(changes).ToArray();
            ShopRules.Validate(next);
            var saved=SeasonalQuests.Copy(doc);
            saved.MarketOffers=next;
            state.Edits[doc.Id]=saved;
        }
        // Save other NPC edits through their original delivery path. Never create
        // a second merchant listing in the world for an event-only item.
        card.Shop.Clear();
        foreach(var old in stored.Shop)card.Shop.Add(old);
    }
}
