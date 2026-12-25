using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class TestDungeonEscortTests
{
    private static byte[] Build(bool requireGate=true){
        var path=Enumerable.Range(0,6).Select(x=>new{x,y=1}).ToArray();
        var map=new{
            id="trail",width=8,height=3,metersPerTile=2,entrance=new{x=0,y=1},exit=new{x=7,y=1},
            tiles=Enumerable.Range(0,8).Select(x=>new{cell=new{x,y=1},layer=0}),
            objects=new[]{new{id="door",name="Door",kind=4,cell=new{x=3,y=1},blocksMovement=true}},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>(),
            stories=new[]{new{id="page",book="Journey",order=1,title="Hill",source="Trail",cue="Up",passage="Go",trigger="arrival"}},
            escort=new{id="bear",group="Journey",name="Scout",kind=1,cell=path[0],walkPath=path,
                walkStops=new[]{new{index=2,point=1,wait=new{gate=requireGate?"door":null,seconds=2,line="The rope!"}}}}
        };
        return JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=6,dungeon=map,assets=Array.Empty<object>()});
    }
    private const string Content="{\"definitions\":[]}";
    [Fact]
    public void GateCombatDialogueAndEndOfRoute(){
        var layout=TestDungeonLayout.ReadPackage(Build(),Encoding.UTF8.GetBytes(Content));
        var escort=layout.Map.Escort!;
        var clock=new NpcPatrolClock(0);
        var run=new TestDungeonRun(layout);
        long At(long time)=>clock.Observe(time,escort,run,[run],true);
        Assert.Equal(0L,At(0));
        Assert.Equal(2000L,At(2200));
        Assert.Equal("The rope!",clock.Speaking!.Wait.Line);
        Assert.Equal(2000L,At(9000));
        Assert.True(clock.Paused);
        run.CombatEncounterId=Guid.NewGuid();
        run.Open.Add("door");
        Assert.Equal(2000L,At(9600));
        Assert.True(clock.Paused);
        run.CombatEncounterId=null;
        Assert.Equal(2000L,At(35000));
        Assert.False(clock.Paused);
        Assert.Equal("The rope!",clock.Speaking!.Wait.Line);
        Assert.Equal(5000L,At(40000));
        Assert.True(clock.Paused);
        Assert.Equal(5000L,At(90000));
        Assert.Throws<InvalidDataException>(()=>TestDungeonLayout.ReadPackage(Build(false),Encoding.UTF8.GetBytes(Content)));
    }
    [Fact]
    public void PublicEscortCarriesOnlyPlaybackData(){
        var input=new DungeonPackage(Encoding.UTF8.GetString(Build()),Content,new Dictionary<string,byte[]>());
        var map=JsonNode.Parse(DungeonPresentation.For(input)!.DungeonJson)!["dungeon"]!;
        var escort=map["escort"]!;
        Assert.Equal("bear",escort["id"]!.ToString());
        Assert.Equal(6,escort["walkPath"]!.AsArray().Count);
        Assert.False(escort.ToJsonString().Contains("walkStops"));
        Assert.False(escort.ToJsonString().Contains("The rope!"));
    }
}
