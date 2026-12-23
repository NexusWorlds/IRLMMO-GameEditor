using System.Text.Json;
using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class AdventureHarvestPersistenceTests
{
    [Fact]
    public void PersonalCapFollowsCharacterAndCooldownSurvivesMidnight()
    {
        var tiles=Enumerable.Range(0,8).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        var layout=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=10,dungeon=new{
            id="test_wood",explorationEnabled=true,width=8,height=8,metersPerTile=2,tiles,
            zone=new{softCap=30,hardCap=50,entry=true},entrance=new{x=2,y=2},exit=new{x=0,y=2},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>(),objects=new[]{
                new{id="mine",kind=10,cell=new{x=2,y=3},interactable=true,
                    prize=new{profession="mining",charges=3,respawn=120,personal=true,zoneHarvestLimit=2}}
            }
        }},JsonSerializerOptions.Web);
        var map=TestDungeonLayout.ReadPackage(layout,"{\"definitions\":[]}"u8.ToArray());
        var team=new AuthoredDungeonProgress(map);
        var first=new TestDungeonRun(map,team){Viewer=Guid.NewGuid()};
        var second=new TestDungeonRun(map,team){Viewer=Guid.NewGuid()};
        var node=map.Markers["mine"];

        Assert.True(map.HasPersonalHarvests);
        var reset=new DateTimeOffset(2026,12,24,0,0,0,TimeSpan.Zero);
        var then=reset.AddMinutes(-6);
        first.UpdateExploration(then,[first,second]);
        Assert.True(first.Claim(node));
        var returning=new TestDungeonRun(map,new AuthoredDungeonProgress(map)){Viewer=first.Viewer};
        void Load(int count,DateTimeOffset harvested) => returning.RestoreHarvestTimer(new(){
            Placement=node.Id,DayCount=count,Harvested=harvested.ToUnixTimeMilliseconds(),
            Ready=harvested.AddSeconds(120).ToUnixTimeMilliseconds()
        });
        Load(1,then);
        returning.UpdateExploration(then.AddSeconds(119),[returning]);
        Assert.False(returning.Claim(node));
        Assert.Equal(0,returning.HarvestIndex(node));
        second.UpdateExploration(then.AddSeconds(119),[first,second]);
        Assert.True(second.MayClaim(node));
        returning.UpdateExploration(then.AddSeconds(120),[returning]);
        Assert.True(returning.Claim(node));
        returning.UpdateExploration(reset.AddSeconds(-1),[returning]);
        Assert.False(returning.MayClaim(node));
        Assert.Equal(2,returning.HarvestedToday(node));
        returning.UpdateExploration(reset,[returning]);
        Assert.True(returning.Claim(node));
        Assert.Equal(1,returning.HarvestedToday(node));
        Assert.Equal(2,returning.HarvestIndex(node));
        Load(2,reset.AddDays(1).AddSeconds(-1));
        returning.UpdateExploration(reset.AddDays(1),[returning]);
        Assert.Equal(0,returning.HarvestedToday(node));
        Assert.False(returning.MayClaim(node));
        returning.UpdateExploration(reset.AddDays(1).AddSeconds(119),[returning]);
        Assert.True(returning.Claim(node));
        Assert.Equal(3,returning.HarvestIndex(node));
    }
}
