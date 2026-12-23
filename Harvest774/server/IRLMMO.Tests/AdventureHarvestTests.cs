using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Authoring;
using Xunit;

namespace IRLMMO.Tests;

public sealed class AdventureHarvestTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OldThreeChargeNodesReturnAfterEachCooldown(bool personal)
    {
        var tiles=Enumerable.Range(0,8).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        var layout=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=10,dungeon=new{
            id="test_wood",explorationEnabled=true,width=8,height=8,metersPerTile=2,tiles,
            zone=new{softCap=30,hardCap=50,entry=true},entrance=new{x=2,y=2},exit=new{x=0,y=2},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>(),objects=new[]{
                new{id="mine",kind=10,cell=new{x=2,y=3},interactable=true,
                    prize=new{profession="mining",charges=3,respawn=120,personal}}
            }
        }},JsonSerializerOptions.Web);
        var map=TestDungeonLayout.ReadPackage(layout,"{\"definitions\":[]}"u8.ToArray());
        var team=new AuthoredDungeonProgress(map);
        var first=new TestDungeonRun(map,team){Viewer=Guid.NewGuid()};
        var second=new TestDungeonRun(map,team){Viewer=Guid.NewGuid()};
        var node=map.Markers["mine"];
        var now=DateTimeOffset.UtcNow;
        for(int i=0;i<8;i++){
            first.UpdateExploration(now,[first,second]);
            second.UpdateExploration(now,[first,second]);
            Assert.True(first.AllowsHarvest(node,i));
            Assert.Equal(i,first.HarvestIndex(node));
            Assert.True(first.Claim(node));
            Assert.False(first.Claim(node));
            Assert.Equal(personal,second.Claim(node));
            now=now.AddSeconds(120);
            first.UpdateExploration(now.AddMilliseconds(-1),[first,second]);
            Assert.False(first.MayClaim(node));
        }
    }

    [Fact]
    public void UnlimitedDoesNotOverrideDungeonLimits()
    {
        var p=new DungeonPrize{Profession="herbalism",Charges=3};
        Assert.True(p.AllowsHarvest(10001,true));
        Assert.False(p.AllowsHarvest(3,false));
        Assert.False(p.AllowsHarvest(-1,true));
        Assert.Equal(120,p.HarvestDelay(true));
        Assert.Equal(0,p.HarvestDelay(false));
        p.ZoneHarvestLimit=2;
        Assert.True(p.AllowsHarvest(1,true));
        Assert.False(p.AllowsHarvest(2,true));
        Assert.True(p.AllowsHarvest(2,false));
    }
}
