using System.IO;
using IRLMMO.Authoring;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using Xunit;

namespace IRLMMO.Tests;

public sealed class ShopCurrencyTests
{
    [Fact]
    public void MarketStartsWithTheApprovedTokenPrices()
    {
        var offers=ShopRules.Defaults();
        Assert.Equal(17,offers.Count(r=>r.Vendor==ShopRules.Merry));
        Assert.Equal(7,offers.Count(r=>r.Vendor==ShopRules.Holly));
        Assert.Equal(2,offers.Count(r=>r.Vendor==ShopRules.Pipkin));
        Assert.Equal(2880,offers.Sum(r=>r.Price));
        Assert.All(offers,r=>Assert.True(r.Enabled && r.CurrencyType==Frostlight.Currency));
    }

    [Fact]
    public void MixedShopsValidateEachOfferAndKeepParcelsExclusive()
    {
        var rows=ShopRules.Defaults();
        var first=rows.First(r=>r.Vendor==ShopRules.Merry);
        var second=rows.First(r=>r.Vendor==ShopRules.Holly);
        ShopRules.Validate([first with { CurrencyType="gold", Quantity=2, MaximumPurchase=4 },second]);
        ShopRules.Validate([]);
        Assert.Throws<InvalidDataException>(()=>ShopRules.Validate([first,first]));
        Assert.Throws<InvalidDataException>(()=>ShopRules.Validate([first with { CurrencyType="other" }]));
        Assert.Throws<InvalidDataException>(()=>ShopRules.Validate([first with { Price=0 }]));
        Assert.Throws<InvalidDataException>(()=>ShopRules.Validate([first with { ItemId="festival_gift_crystal" }]));
        Assert.Throws<InvalidDataException>(()=>ShopRules.Validate([second with { Quantity=2 }]));
    }

    [Fact]
    public void CurrencyChangeInvalidatesInventoryQuoteAtSamePrice()
    {
        var offer=new NpcMerchantOfferEntity { OfferKey="shop.test",NpcDefinitionId="phil_hartman",
            OfferType=NpcMerchantOfferPolicy.InventoryItemOfferType,ItemDefinitionId="ore",
            CurrencyType=ShopRules.Gold,UnitPrice=12,GrantedQuantity=1,MaximumPurchaseQuantity=1 };
        var gold=NpcMerchantOfferPolicy.BuildVersionToken(offer);
        offer.CurrencyType=ShopRules.Tokens;
        Assert.NotEqual(gold,NpcMerchantOfferPolicy.BuildVersionToken(offer));
    }
}
