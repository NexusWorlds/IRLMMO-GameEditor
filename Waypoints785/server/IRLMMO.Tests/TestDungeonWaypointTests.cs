using System;
using System.Linq;
using System.IO;
using System.Text.Json;
using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class TestDungeonWaypointTests
{
    static TestDungeonLayout Map(int kind=1,int index=1,int seconds=2,bool once=false){
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=6,dungeon=new{
            id="hall",width=8,height=3,metersPerTile=2,entrance=new{x=1,y=1},exit=new{x=7,y=1},
            tiles=Enumerable.Range(0,8).Select(x=>new{cell=new{x,y=1},layer=0}),
            objects=new[]{new{id="walk",name="Guard",kind,startsAs=2,cell=new{x=5,y=1},aggroMeters=10,
                walkPath=new[]{new{x=5,y=1},new{x=6,y=1}},walkTimes=new[]{750,1250},
                walkStops=new[]{new{index,point=index,wait=new{seconds,once,tile=new{x=2,y=1}}}}}},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>()}});
        return TestDungeonLayout.ReadPackage(bytes,JsonSerializer.SerializeToUtf8Bytes(new{definitions=Array.Empty<object>()}));
    }
    [Fact]
    public void TimerAloneStartsAtArrivalBetweenPolls(){
        var map=Map();
        var guard=map.Map.Objects.Single() with {
            WalkStops=[new TestDungeonLayout.WalkStop(1,1,new TestDungeonLayout.WaitRule(Seconds:3))]
        };
        var run=new TestDungeonRun(map);
        var clock=new NpcPatrolClock(0);
        long Read(long at)=>clock.Observe(at,guard,run,[run]);
        Read(0);
        Assert.Equal(750L,Read(1300));
        Assert.True(clock.Paused);
        Read(3749);
        Assert.True(clock.Paused);
        Read(3750);
        Assert.False(clock.Paused);
        Assert.Equal(2750L,Read(5750));
        Assert.True(clock.Paused);
    }
    [Fact]
    public void TimerAndEarlyStepRepeat(){
        var map=Map();
        var run=new TestDungeonRun(map);
        var clock=new NpcPatrolClock(0);
        long Read(long at)=>clock.Observe(at,map.Map.Objects.Single(),run,[run]);
        run.StepOnWaypoint(new(2,1));
        Assert.Equal(0L,Read(0));
        Assert.Equal(750L,Read(750));
        Assert.True(clock.Paused);
        Assert.Equal(750L,Read(2749));
        Assert.True(clock.Paused);
        Assert.Equal(750L,Read(2750));
        Assert.False(clock.Paused);
        Assert.Equal(2750L,Read(4750));
        run.StepOnWaypoint(new(3,1));
        new TestDungeonRun(map).StepOnWaypoint(new(2,1));
        Assert.Equal(2750L,Read(10000));
        Assert.True(clock.Paused);
        run.StepOnWaypoint(new(2,1));
        Read(10500);
        Assert.False(clock.Paused);
        Assert.Equal(3250L,Read(11000));
    }
    [Fact]
    public void OnceAndConversation(){
        var map=Map(index:0,seconds:0,once:true);
        var run=new TestDungeonRun(map);
        var clock=new NpcPatrolClock(0);
        long Read(long at)=>clock.Observe(at,map.Map.Objects.Single(),run,[run]);
        Read(0);
        var id=Guid.NewGuid();
        clock.Talk(id,150);
        run.StepOnWaypoint(new(2,1));
        Assert.Equal(0L,Read(2000));
        Assert.True(clock.Paused);
        clock.Close(id,2100);
        Read(2100);
        Assert.False(clock.Paused);
        Assert.Equal(5000L,Read(7100));
    }
    [Fact]
    public void GuardStillChases(){
        var map=Map(kind:0,index:0,seconds:3600);
        var run=new TestDungeonRun(map);
        var guard=map.Map.Objects.Single();
        var actor=EnemyPatrol.For(new object(),map,guard,0,run);
        var id=Guid.NewGuid();
        int touch=-1;
        for(int t=0;t<=5000;t+=100){
            if(actor.Tick(run,id,t,t>=1500)!=null){touch=t;break;}
            actor.Row(guard,t);
        }
        Assert.True(touch>=2600);
        Assert.True(actor.Near(run,guard,2.41,touch));
    }
    [Fact]
    public void RejectInvalidStops(){
        Assert.Throws<InvalidDataException>(()=>Map(index:2));
        Assert.Throws<InvalidDataException>(()=>Map(seconds:3601));
    }
}
