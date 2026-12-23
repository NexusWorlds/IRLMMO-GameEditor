using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Authoring;
using Xunit;

namespace IRLMMO.Tests;

public sealed class AdventureChestTests
{
    [Theory]
    [InlineData(null,1800)]
    [InlineData(0,0)]
    [InlineData(10,10)]
    public void EachCharacterOwnsASeparateChestClock(int? configured,int delay)
    {
        var tiles=Enumerable.Range(0,8).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        var prize=new DungeonPrize{Minimum=0,Maximum=0,Gold=1,ZoneChestSeconds=configured};
        var layout=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=10,dungeon=new{
            id="test_wood",explorationEnabled=true,width=8,height=8,metersPerTile=2,tiles,
            zone=new{softCap=30,hardCap=50,entry=true},entrance=new{x=2,y=2},exit=new{x=0,y=2},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>(),objects=new[]{
                new{id="box",kind=9,cell=new{x=3,y=2},interactable=true,prize}
            }
        }},JsonSerializerOptions.Web);
        var map=TestDungeonLayout.ReadPackage(layout,"{\"definitions\":[]}"u8.ToArray());
        var team=new AuthoredDungeonProgress(map);
        var a=new TestDungeonRun(map,team){Viewer=Guid.NewGuid()};
        var b=new TestDungeonRun(map,team){Viewer=Guid.NewGuid()};
        var node=map.Markers["box"];
        var now=new DateTimeOffset(2026,12,24,6,59,30,TimeSpan.Zero);
        Assert.Equal(delay,node.Prize!.ChestDelay);
        Assert.True(map.HasTimedChests);
        a.UpdateExploration(now,[a,b]);
        Assert.True(a.Claim(node));
        Assert.False(a.MayClaim(node));
        b.UpdateExploration(now.AddSeconds(2),[a,b]);
        Assert.True(b.Claim(node));
        Assert.Equal(2,team.Claims.Uses.Count);
        if(delay==0){
            var midnight=VancouverClock.Midnight(now,1);
            Assert.Equal("daily",node.Prize.ChestPolicy);
            a.UpdateExploration(midnight.AddMilliseconds(-1),[a,b]);
            Assert.False(a.MayClaim(node));
            a.UpdateExploration(midnight,[a,b]);
            Assert.True(a.MayClaim(node));
            node.Prize.ZoneChestPolicy="once";
            Assert.True(a.Claim(node));
            a.UpdateExploration(midnight.AddYears(5),[a,b]);
            Assert.False(a.MayClaim(node));
            return;
        }
        a.UpdateExploration(now.AddSeconds(delay).AddMilliseconds(-1),[a,b]);
        Assert.False(a.Claim(node));
        a.UpdateExploration(now.AddSeconds(delay),[a,b]);
        b.UpdateExploration(now.AddSeconds(delay),[a,b]);
        Assert.True(a.Claim(node));
        Assert.False(b.MayClaim(node));
        b.UpdateExploration(now.AddSeconds(delay+2),[a,b]);
        Assert.True(b.Claim(node));
    }
}
