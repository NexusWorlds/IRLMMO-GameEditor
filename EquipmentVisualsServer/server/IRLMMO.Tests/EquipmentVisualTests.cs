using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Publishing;
using Xunit;

namespace IRLMMO.Tests;

public sealed class EquipmentVisualTests
{
    private static JsonElement J(object? value)=>JsonSerializer.SerializeToElement(value,JsonSerializerOptions.Web);
    private static ItemDefinitionEntity Boots()=>new(){Id="boots",ItemType="armor",EquipmentSlotType="feet",AvatarOverrides="""{"bootsStyle":0}"""};
    private static WorldEdit Art(object value)=>new("item","boots",EquipmentArt.Path,J(new{bootsStyle=0}),J(value));
    private static void Apply(ItemDefinitionEntity item,params WorldEdit[] edits)=>
        new WorldMutation([item],new PublishedWorld(),Guid.Empty).Apply(edits);

    [Fact]
    public void ReplacesClearsAndRollsBack()
    {
        var item=Boots();
        var style=Art(new{bootsStyle=29});
        Apply(item,style);
        Assert.Equal(29,JsonDocument.Parse(item.AvatarOverrides).RootElement.GetProperty("bootsStyle").GetInt32());
        Assert.Throws<InvalidDataException>(()=>Apply(item,style));
        Apply(item,style.Inverse());
        var clear=Art(new{});
        Apply(item,clear);
        Assert.Equal("{}",item.AvatarOverrides);
        Apply(item,clear.Inverse());
        Assert.Equal(Boots().AvatarOverrides,item.AvatarOverrides);
    }

    [Fact]
    public void ChecksFinalSlotInEitherOrder()
    {
        var slot=new WorldEdit("item","boots","equipmentSlot",J("feet"),J("head"));
        var change=Art(new{helmetStyle=64});
        Assert.Throws<InvalidDataException>(()=>Apply(Boots(),slot));
        var item=Boots();
        Apply(item,change,slot);
        Apply(item,slot.Inverse(),change.Inverse());
        Assert.Equal("feet",item.EquipmentSlotType);
        Assert.Equal(Boots().AvatarOverrides,item.AvatarOverrides);
    }

    [Fact]
    public void RejectsBadAppearance()
    {
        foreach(var value in new object[]{new{bootsStyle=30},new{bootsStyle=-1},new{bootsStyle=1.5},
            new{bootsStyle="2"},new{helmetStyle=1},new{hairStyle=1},new{bootsStyle=2,topStyle=3},new int[]{1}})
            Assert.Throws<InvalidDataException>(()=>Apply(Boots(),Art(value)));
        Assert.Throws<InvalidDataException>(()=>Apply(Boots(),Art(new{}) with{After=JsonDocument.Parse("""{"bootsStyle":1,"bootsStyle":2}""").RootElement}));
    }

    [Fact]
    public void CreatesWeaponWithEitherHandArt()
    {
        WorldEdit Create(object style)=>new("item","test_grimoire","create",J(null),J(new{
            id="test_grimoire",name="Book",description="",category="weapons",iconKey="icon_book",
            equipmentSlot="main_hand",requiredLevel=1,maximumStack=1,stats=Array.Empty<object>(),
            server=new {itemType="weapon",rarity="rare",isTradeable=true,isEnabled=true,vendorPurchaseValue=0,vendorResaleBasisPoints=0,
                weaponDamageMin=1,weaponDamageMax=3,weaponHandedness="one_hand",weaponDamageType="magical",avatarOverrides=style}
        }));
        foreach(var style in new object[]{new{gearRightStyle=65},new{gearLeftStyle=44}})
        {
            var plan=new WorldMutation([],new PublishedWorld(),Guid.Empty);
            plan.Apply([Create(style)]);
            var item=plan.Inserts.OfType<ItemDefinitionEntity>().Single();
            Assert.Equal(J(style).GetRawText(),item.AvatarOverrides);
            Assert.Equal("main_hand",item.EquipmentSlotType);
        }
        Assert.Throws<InvalidDataException>(()=>new WorldMutation([],new PublishedWorld(),Guid.Empty).Apply([Create(new{topStyle=0})]));
    }
}
