using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Villages;
using IRLMMO.Publishing;
using Xunit;
using IRLMMO.Authoring;

namespace IRLMMO.Tests;

public sealed class EditorWorldPublishingTests
{
    private static WorldEdit Change(string kind,string id,string field,object old,object value) =>
        new(kind,id,field,JsonSerializer.SerializeToElement(old,JsonSerializerOptions.Web),
            JsonSerializer.SerializeToElement(value,JsonSerializerOptions.Web));

    [Fact]
    public void FirstAppearancePublishAndRollbackMatchTheEditor()
    {
        var npc=new NpcDefinitionEntity{Id="merrick_copperkeg",AppearanceJson="{}"};
        WorldEdit[] edits=[
            Change("npc",npc.Id,"appearance/hairStyle",0,4),
            Change("npc",npc.Id,"appearance/beardStyle",-1,2),
            Change("npc",npc.Id,"appearance/topStyle",0,34),
            Change("npc",npc.Id,"appearance/bottomStyle",0,1),
            Change("npc",npc.Id,"appearance/bootsStyle",0,14),
            Change("npc",npc.Id,"appearance/backStyle",-1,17),
            Change("npc",npc.Id,"appearance/gearLeftStyle",-1,20),
            Change("npc",npc.Id,"appearance/hairColor","#4A3023","#35515C"),
            Change("npc",npc.Id,"appearance/beardColor","#4A3023","#35515C"),
            Change("npc",npc.Id,"appearance/browColor","#4A3023","#35515C")
        ];
        new WorldMutation([npc],new PublishedWorld(),Guid.Empty).Apply(edits);
        var look=EditorNpcAvatar.ForTavern(npc.AppearanceJson)!;
        Assert.Equal(2,look["schemaVersion"]!.GetValue<int>());
        Assert.Equal(-1,look["helmetStyle"]!.GetValue<int>());
        foreach(var edit in edits)
            Assert.Equal(edit.After.ToString(),look[edit.Field.Split('/')[1]]!.ToString());
        new WorldMutation([npc],new PublishedWorld(),Guid.Empty).Apply(edits.Select(x=>x.Inverse()).ToArray());
        Assert.Equal(EditorNpcAvatar.ForTavern("{}")!.ToJsonString(),EditorNpcAvatar.ForTavern(npc.AppearanceJson)!.ToJsonString());
    }

    [Fact]
    public void MissingPartsRespectDefaultsAndProtectCustomArt()
    {
        var npc=new NpcDefinitionEntity{Id="merchant",AppearanceJson="""{"eyesStyle":3,"custom":7}"""};
        void Paint(int old)=>new WorldMutation([npc],new PublishedWorld(),Guid.Empty).Apply(
            [Change("npc",npc.Id,"appearance/hairStyle",old,4)]);
        Assert.Throws<InvalidDataException>(()=>Paint(1));
        Paint(0);
        Assert.Contains("\"custom\":7",npc.AppearanceJson);
        var look=EditorNpcAvatar.ForTavern(npc.AppearanceJson)!;
        Assert.False(look.ContainsKey("custom"));
        Assert.Equal(3,look["eyesStyle"]!.GetValue<int>());
        npc.AppearanceJson="""{"renderer":"spine","assetKey":"npc.art"}""";
        Assert.Throws<InvalidDataException>(()=>Paint(0));
        Assert.Null(EditorNpcAvatar.ForTavern(npc.AppearanceJson));
    }

    [Fact]
    public void EditAndReverseUseStableKeysAndPreserveUnrelatedData()
    {
        var item=new ItemDefinitionEntity{Id="oil",BaseStats="{\"armor\":1,\"extension\":true}"};
        var shop=new NpcMerchantOfferEntity{NpcDefinitionId="merchant",OfferKey="oil-sale",ItemDefinitionId=item.Id,UnitPrice=3};
        var npc=new NpcDefinitionEntity{Id="merchant",DisplayName="Shop",AppearanceJson="{\"eyesStyle\":2,\"custom\":7}"};
        var creature=new CreatureDefinitionEntity{Id="slime",MaxHealth=101};
        var recipe=new RecipeDefinitionEntity{Id="recipe"};
        var output=new RecipeOutputLineEntity{Id=Guid.NewGuid(),QuantityPerCraft=1,RecipeDefinitionId=recipe.Id,ItemDefinitionId=item.Id};
        var ability=new AbilityDefinitionEntity{Id="cast",ClassId="mage",CooldownMilliseconds=100};
        var hero=new ClassDefinitionEntity{Id="mage",Name="Mage"};
        var tree=new TalentTreeDefinitionEntity{Id="t",DisplayName="Tree"};
        var node=new TalentNodeDefinitionEntity{Id="n",DisplayName="Spark"};
        object[] rows=[item,shop,npc,creature,recipe,output,ability,hero,tree,node];
        WorldEdit[] changes=[
            Change("item","oil","stats/armor/amount",1,3),
            Change("npc",npc.Id,"shop/oil-sale/price",3,5),
            Change("npc",npc.Id,"appearance/eyesStyle",2,3),
            Change("enemy",creature.Id,"stats/maxHealth",101,130),
            Change("recipe",recipe.Id,"outputs/"+output.Id+"/quantityPerCraft",1,2),
            Change("class_ability","cast","cooldownMilliseconds",100,400),
            Change("class","mage","name","Mage","Wizard"),
            Change("talent_tree","t","name","Tree","Fire"),
            Change("talent_node","n","name","Spark","Sparks")
        ];
        var plan=new WorldMutation(rows,new PublishedWorld(),Guid.NewGuid());
        plan.Apply(changes);
        Assert.Equal(5L,shop.UnitPrice);
        Assert.Equal(130,creature.MaxHealth);
        Assert.Equal(2,output.QuantityPerCraft);
        Assert.Equal(400,ability.CooldownMilliseconds);
        Assert.Equal("Wizard",hero.Name);
        Assert.Equal("Fire",tree.DisplayName);
        Assert.Equal("Sparks",node.DisplayName);
        Assert.Contains("\"extension\":true",item.BaseStats);
        Assert.Contains("\"custom\":7",npc.AppearanceJson);
        new WorldMutation(rows,new PublishedWorld(),Guid.NewGuid()).Apply(changes.Select(e=>e.Inverse()).ToArray());
        Assert.Equal(3L,shop.UnitPrice);
        Assert.Equal(101,creature.MaxHealth);
        Assert.Equal(1,output.QuantityPerCraft);
        Assert.Equal(100,ability.CooldownMilliseconds);
        Assert.Equal("Mage",hero.Name);
        Assert.Equal("Tree",tree.DisplayName);
        Assert.Equal("Spark",node.DisplayName);
    }

    [Fact]
    public void RefuseUnmappedStaleOutOfRangeAndBrokenDependencies()
    {
        var npc=new NpcDefinitionEntity{Id="m",DisplayName="Old"};
        var creature=new CreatureDefinitionEntity{Id="wolf",Level=4};
        var bad=Change("npc","m","name","Old","New");
        void Reject(params WorldEdit[] changes)=>Assert.Throws<InvalidDataException>(()=>
            new WorldMutation([npc,creature],new PublishedWorld(),Guid.NewGuid()).Apply(changes));
        Reject(Change("npc","m","server/role","Old","New"));
        Reject(Change("npc","m","name","Stale","New"));
        Reject(Change("enemy","wolf","stats/level",4,-10));
        Reject(Change("server_setting","not_a_setting","value",1,2));
        Reject(Change("enemy","wolf","loot",Array.Empty<object>(),new[]{new {
            itemId="missing",chancePercent=100,minimumQuantity=1,maximumQuantity=2,distribution="everyone" }}));
        Reject(bad,bad);
    }

    [Fact]
    public void DialogueCreatesNewVersionWithoutRewritingOldLines()
    {
        var previous=new NpcDialogueVersionEntity{Id=Guid.NewGuid(),DialogueKey="intro",Version=5,Status="published",
            EntryNodeKey="start",ExistingVillageEntryNodeKey="start",GuestEntryNodeKey="start",WorkingTitle="Intro"};
        var node=new NpcDialogueNodeEntity{Id=Guid.NewGuid(),DialogueVersionId=previous.Id,NodeKey="start",SpeakerText="Hello",CloseDialogue=true};
        var plan=new WorldMutation([previous,node],new PublishedWorld(),Guid.NewGuid());
        plan.Apply([Change("story_dialogue","intro","dialogue/start/text","Hello","Welcome")]);
        var copy=plan.Inserts.OfType<NpcDialogueVersionEntity>().Single();
        Assert.Equal(6,copy.Version);
        Assert.Equal("published",copy.Status);
        Assert.Equal("retired",previous.Status);
        Assert.Equal("Hello",node.SpeakerText);
        Assert.Equal("Welcome",plan.Inserts.OfType<NpcDialogueNodeEntity>().Single().SpeakerText);
        Assert.Equal(64,copy.ContentHash.Length);
    }

    [Fact]
    public void ReverseNewAchievementsKeepsHistoryAndDisablesNewKeys()
    {
        var start=new Award{Key="achievement.start",Description="First"};
        var end=new Award{Key="achievement.end",Description="Second",Prerequisites=[start.Key]};
        var world=new PublishedWorld{Awards=[]};
        var change=Change("achievement","catalogue","definitions",Array.Empty<Award>(),new[]{end,start});
        new WorldMutation([],world,Guid.NewGuid()).Apply([change]);
        var reverse=WorldPublishing.Reverse(change);
        new WorldMutation([],world,Guid.NewGuid()).Apply([reverse]);
        Assert.Equal(2,world.ActiveAwards.Count);
        Assert.All(world.ActiveAwards,award=>Assert.False(award.Enabled));
        Assert.Equal(start.Key,world.ActiveAwards[0].Key);
    }

    [Fact]
    public void PreviewNeverActivatesRuntimeSettings()
    {
        var old=QuestExperiencePolicy.BaseMultiplier;
        var proposed=old==2m?3m:2m;
        var world=new PublishedWorld();
        new WorldMutation([],world,Guid.NewGuid()).Apply([Change("server_setting","quest_xp_multiplier","value",old,proposed)]);
        Assert.Equal(proposed,world.Settings["quest_xp_multiplier"]);
        Assert.Equal(old,QuestExperiencePolicy.BaseMultiplier);
    }
}
