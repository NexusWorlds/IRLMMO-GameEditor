using IRLMMO.Core.Combat;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Dungeons;
using Xunit;

namespace IRLMMO.Tests;

public sealed class Factory779Tests
{
    [Fact]
    public void ButtonsHasSeparateOwnershipAndSharedArtwork(){
        Assert.Equal("buttons",WorldBossLootTable.CompanionForCage("world_boss_pet_cage_buttons","consumable","pet_cage"));
        Assert.Equal("gingerbrute",LayerLabPetPacks.CompanionForCage("world_boss_pet_cage_gingerbrute"));
        Assert.Equal("companion_pet_buttons",CompanionItemCatalog.ItemDefinitionId("buttons"));
        Assert.Equal("pet.gingerbrute",LayerLabPetPacks.ClientArt("pet.gingerbrute.buttons"));
        Assert.Equal("pet.gingerbrute",LayerLabPetPacks.ClientArt("pet.gingerbrute"));
        Assert.DoesNotContain("buttons",LayerLabPetPacks.Names.Keys);
    }

    [Fact]
    public void EncounterSeedPreservesRulesAndDefaults(){
        var normal=new TestDungeonCombat.Placement("Guard",1,1,1,1,1,1,null);
        Assert.Equal(0,TestDungeonCombat.Placement.Read(true,normal.Encode())!.SyncLevel);
        var boss=normal with{Level=50,SyncLevel=50,Pattern="repair"};
        var recovered=TestDungeonCombat.Placement.Read(true,boss.Encode())!;
        Assert.Equal("repair",recovered.Pattern);
        Assert.Equal(50,recovered.SyncLevel);
        Assert.Null(recovered.GuildRaid);
        Assert.Null(TestDungeonCombat.Placement.Read(false,boss.Encode()));
    }

    [Fact]
    public void SyncIsCombatOnlyAndPreservesBonusTypes(){
        var req=new CombatStatBuildRequest("warrior",1,50,null,null,
            [("""{"stamina":2,"critical_chance":3}""","""{"armor":4}""")],
            """{"strength":1}""","""{"agility":1}""",[new("physical",5,10)],DungeonSyncLevel:50);
        var s=CombatStatAuthority.BuildForEncounterInitiator(req);
        var normal=CombatStatAuthority.Build(req with{DungeonSyncLevel=0});
        Assert.Equal(1,normal.EffectiveLevel);
        Assert.Equal(1,s.ActualLevel);
        Assert.Equal(50,s.EffectiveLevel);
        Assert.True(s.Passive["strength"]>1&&s.Equipment["stamina"]>2&&s.Equipment["armor"]>4);
        Assert.Equal(3m,s.Equipment["critical_chance"]);
        Assert.True(s.Temporary["agility"]>1);
        Assert.Equal(s.Temporary["agility"],CombatStatAuthority.ReprojectTemporaryStats(s,req.TemporaryStatsJson).Temporary["agility"]);
        Assert.True(s.DerivedValues["maximum_health"]>normal.DerivedValues["maximum_health"]);
        Assert.True(s.DerivedValues["physical_weapon_damage_max"]>10);
        foreach(var c in new[]{"hunter","warrior","priest","paladin","warlock","mage","bard","necromancer","chloromancer","dark_knight"})
        foreach(int i in new[]{1,25,50}){
            var r=req with{ClassId=c,ActualLevel=i};
            var a=CombatStatAuthority.BuildForEncounterInitiator(r);
            var b=CombatStatAuthority.Build(r);
            Assert.Equal(i,a.ActualLevel);
            Assert.Equal(50,a.EffectiveLevel);
            Assert.All(a.DerivedValues,d=>Assert.Equal(d.Value,b.DerivedValues[d.Key]));
        }
    }
}
