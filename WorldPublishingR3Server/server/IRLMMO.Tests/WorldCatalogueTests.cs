using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Publishing;
using Xunit;

namespace IRLMMO.Tests;

public sealed class WorldCatalogueTests
{
    private static WorldEdit Edit(string kind,string id,string key,object before,object after) =>
        new(kind,id,key,JsonSerializer.SerializeToElement(before),JsonSerializer.SerializeToElement(after));

    [Fact]
    public void ExpandedSettingsPublishAndReverse()
    {
        var npc=new NpcDefinitionEntity {Id="mentor",CanInspect=true,CanTalk=true,InteractionRadiusMeters=12};
        var item=new ItemDefinitionEntity {Id="boots",ItemType="armor",EquipmentSlotType="feet",Category="armor",VendorPurchaseValue=3000};
        var enemy=new CreatureDefinitionEntity {Id="wizard",FactionKey="demon",SpeciesKey="alien",Rank="elite"};
        var plan=new WorldMutation([npc,item,enemy],new PublishedWorld(),Guid.Empty);
        WorldEdit[] changes=[
            Edit("npc","mentor","server/canInspect",true,false),
            Edit("npc","mentor","server/interactionRadiusMeters",12,24),
            Edit("item","boots","category","armor","cloth"),
            Edit("item","boots","equipmentSlot","feet","hands"),
            Edit("item","boots","server/vendorPurchaseValue",3000,5000),
            Edit("enemy","wizard","factionKey","demon","beast"),
            Edit("enemy","wizard","rank","elite","standard")];
        plan.Apply(changes);
        Assert.Equal(24d,npc.InteractionRadiusMeters);
        Assert.False(npc.CanInspect);
        Assert.Equal("hands",item.EquipmentSlotType);
        Assert.Equal(5000L,item.VendorPurchaseValue);
        Assert.Equal("beast",enemy.FactionKey);
        plan.Apply(changes.Select(x=>x.Inverse()).ToArray());
        Assert.Equal(12d,npc.InteractionRadiusMeters);
        Assert.Equal("armor",item.Category);
        Assert.Equal("feet",item.EquipmentSlotType);
        Assert.Equal("elite",enemy.Rank);
    }

    [Fact]
    public void RejectInvalidAndStaleCatalogueFields()
    {
        var npc=new NpcDefinitionEntity{Id="m",InteractionRadiusMeters=12};
        var item=new ItemDefinitionEntity{Id="material",ItemType="crafting_material"};
        var enemy=new CreatureDefinitionEntity{Id="a",Rank="normal"};
        void Reject(WorldEdit edit)=>Assert.Throws<InvalidDataException>(()=>
            new WorldMutation([npc,item,enemy],new PublishedWorld(),Guid.Empty).Apply([edit]));
        Reject(Edit("item","material","equipmentSlot","","head"));
        Reject(Edit("npc","m","server/interactionRadiusMeters",12,0));
        Reject(Edit("npc","m","server/interactionRadiusMeters",8,14));
        Reject(Edit("npc","m","server/spawnScope","home","world"));
        Reject(Edit("enemy","a","rank","normal","invalid"));
        Reject(Edit("quest","a_light_beyond_the_veil","offerNpcId","veilkeeper","m"));
    }

    [Fact]
    public void SchedulesAndProgressRestoreFromStoredOverrides()
    {
        var quest=WorldObjectiveCatalog.StarterDefinitions.First();
        var saved=new PublishedWorld.QuestEdit(Level:7,Cadence:"Weekly",Rotation:"test",Mail:true);
        var copy=JsonSerializer.Deserialize<PublishedWorld.QuestEdit>(JsonSerializer.Serialize(saved))!;
        var result=copy.Apply(quest);
        Assert.Equal(7,result.MinimumActiveClassLevel);
        Assert.Equal(WorldObjectiveCadence.Weekly,result.Schedule!.Cadence);
        Assert.Equal("test",result.Schedule.RotationGroup);
        Assert.True(result.MailOverflowRewards);
        Assert.Null((copy with { Cadence="Once",Rotation="" }).Apply(quest).Schedule);
        var recipe=quest with {RequiredItems=[new WorldObjectiveItemRequirement("part","Part",1)],RequiredItemsDriveProgress=true};
        Assert.Equal(4,(copy with { Ingredients=new() { ["part"]=4 } }).Apply(recipe).RequiredCount);
    }
}
