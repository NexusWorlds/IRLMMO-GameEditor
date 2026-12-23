using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Publishing;
using Xunit;

namespace IRLMMO.Tests;

public sealed class WorldCreationTests
{
    private static JsonElement Json(object? value)=>JsonSerializer.SerializeToElement(value,JsonSerializerOptions.Web);
    private static WorldEdit Create(string kind,string id,object record)=>new(kind,id,"create",Json(null),Json(record));
    private static WorldEdit Item()=>Create("item","test_bundle_item",new {
        id="test_bundle_item",name="Token",description="",category="material",iconKey="icon_token",
        equipmentSlot="",requiredLevel=1,maximumStack=25,stats=Array.Empty<object>(),
        server=new {itemType="quest_item",rarity="rare",isTradeable=false,isEnabled=true,vendorPurchaseValue=0,vendorResaleBasisPoints=0}
    });
    private static WorldEdit Mission(string id,string? prior=null)=>Create("quest",id,new {
        id,name="Token run",description="Return with four tokens.",type="quest",experience=10,
        offerNpcId="giver",turnInNpcId="giver",cadence="Daily",rotationGroup="runs",mailOverflowRewards=true,
        minimumActiveClassLevel=1,objectives=new[]{new {kind="collectItem",target="test_bundle_item",amount=4}},
        conditions=prior==null?Array.Empty<object>():new object[]{new{kind="completedQuest",target=prior,amount=1}}
    });

    [Fact]
    public void NewRecordsResolveInAnyOrderAndRoundTripWithoutActivatingPreview()
    {
        var npc=new NpcDefinitionEntity{Id="giver",DisplayName="Clerk",CanTalk=true};
        var state=new PublishedWorld();
        var plan=new WorldMutation([npc],state,Guid.Empty);
        plan.Apply([Mission("test_followup","test_first"),Mission("test_first"),Item()]);
        Assert.Equal(1,plan.Inserts.Count);
        var loaded=Json(state).Deserialize<PublishedWorld>(JsonSerializerOptions.Web)!;
        var result=loaded.CreatedQuests["test_followup"];
        Assert.Equal("test_first",result.PrerequisiteClaimedObjectiveKey);
        Assert.Equal("runs",result.Schedule!.RotationGroup);
        Assert.True(result.ConsumeTargetItemOnClaim);
        Assert.Equal(4,result.RequiredCount);
        Assert.False(WorldObjectiveCatalog.TryGet("test_first",out _));
        Assert.Equal("available",Mission("test_first").Inverse().Field);
    }

    [Fact]
    public void RejectMissingLinksCyclesAndExistingIds()
    {
        var npc=new NpcDefinitionEntity{Id="giver",CanTalk=true};
        WorldMutation Plan()=>new([npc],new PublishedWorld(),Guid.Empty);
        Assert.Throws<InvalidDataException>(()=>Plan().Apply([Mission("test_first")]));
        Assert.Throws<InvalidDataException>(()=>Plan().Apply([Mission("test_a","test_b"),Item(),Mission("test_b","test_a")]));
        Assert.Throws<InvalidDataException>(()=>Plan().Apply([Item(),Item()]));
        Assert.Throws<InvalidDataException>(()=>new WorldMutation([new ItemDefinitionEntity{Id="TEST_BUNDLE_ITEM"}],
            new PublishedWorld(),Guid.Empty).Apply([Item()]));
    }

    [Fact]
    public void NewOffersAndStatChangesKeepIdsAndOtherProperties()
    {
        var npc=new NpcDefinitionEntity{Id="giver",CanTalk=true};
        var item=new ItemDefinitionEntity{Id="gear",BaseStats="""{"other":{"keep":true}}"""};
        var offer=new WorldEdit("npc","giver","addOffer/new_offer",Json(null),Json(new{
            id="new_offer",itemId="gear",price=25,quantity=1,maximumPurchase=3,enabled=true}));
        var stats=new WorldEdit("item","gear","statSet",Json(Array.Empty<object>()),
            Json(new[]{new{kind="agility",target="",amount=5}}));
        var state=new PublishedWorld();
        var plan=new WorldMutation([npc,item],state,Guid.Empty);
        plan.Apply([offer,stats]);
        Assert.Contains("agility",item.BaseStats);
        var listing=(NpcMerchantOfferEntity)plan.Inserts.Single();
        new WorldMutation([npc,item,listing],state,Guid.Empty).Apply([offer.Inverse(),stats.Inverse()]);
        Assert.False(listing.IsEnabled);
        Assert.Equal("""{"other":{"keep":true}}""",item.BaseStats);
    }
}
