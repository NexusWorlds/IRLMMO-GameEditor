using IRLMMO.Api.Endpoints;
using Xunit;
using IRLMMO.Core.Dungeons;
using IRLMMO.Core.Guilds;

namespace IRLMMO.Tests;

public sealed class TestDungeonClearStageTests
{
    [Fact]
    public void TermsSurviveCombatStorage(){
        var previous=TestDungeonCombat.Placement.Read(true,"{\"Name\":\"Guard\",\"Level\":1}")!;
        Assert.True(previous.Victory==null);
        Assert.Equal(1m,EncounterPrize.Factor(previous.DifficultyId));
        var updated=previous with { SyncLevel=50,DifficultyId=5,Victory=new EncounterPrize(5,"decoration",25,0) };
        var copy=TestDungeonCombat.Placement.Read(true,updated.Encode())!;
        Assert.Equal(updated.Victory,copy.Victory);
        Assert.Equal(2m,EncounterPrize.Factor(copy.DifficultyId));
    }

    [Fact]
    public void DifficultyPrecedesBonusesAndGuildCredit(){
        var expected=new long[]{100,80,120,150,175,200};
        for(int i=0;i<expected.Length;i++)
            Assert.Equal(expected[i],EncounterPrize.Scale(100,EncounterPrize.Factor(i)));
        var adjusted=EncounterPrize.Scale(100,EncounterPrize.Factor(3));
        Assert.Equal(165L,GuildProgressionPolicy.ApplyCharacterExperienceBonus(adjusted,1000));
        foreach(int actual in new[]{1,49,50}){
            var personal=EncounterPrize.Personal(GuildProgressionPolicy.ApplyCharacterExperienceBonus(adjusted,1000),actual,50);
            Assert.Equal(actual==50?0L:165L,personal);
            Assert.Equal(30L,GuildProgressionPolicy.CalculateContribution(adjusted));
        }
        Assert.Equal(0L,EncounterPrize.Scale(0,2m));
        Assert.Equal(2L,EncounterPrize.Scale(1,1.5m));
    }

    [Fact]
    public void PersonalPrizeBoundaries(){
        var prize=new EncounterPrize(5,"furniture",25);
        Assert.True(prize.Valid());
        Assert.True(prize.Drops(0));
        Assert.True(prize.Drops(24));
        Assert.False(prize.Drops(25));
        Assert.False(prize.Drops(99));
        Assert.False(new EncounterPrize(1).Drops(0));
        Assert.False((prize with {BaseXp=-1}).Valid());
        Assert.False((prize with {ItemId=null}).Valid());
        Assert.False((prize with {ChancePercent=101}).Valid());
        Assert.False((prize with {Tokens=-1}).Valid());
    }

    [Fact]
    public void StaffClearsPayBeforeEventPublication(){
        foreach(var active in new[]{false,true})
        foreach(var linked in new[]{false,true}){
            Assert.True(DungeonClearPolicy.SeasonalClearAllowed("Test",active,linked));
            Assert.True(DungeonClearPolicy.SeasonalClearAllowed("Pre-Release",active,linked));
            Assert.Equal(active && linked,DungeonClearPolicy.SeasonalClearAllowed("Published",active,linked));
            Assert.False(DungeonClearPolicy.SeasonalClearAllowed("Unknown",active,linked));
        }
    }
}
