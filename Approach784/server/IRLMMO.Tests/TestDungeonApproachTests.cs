using System;
using System.Linq;
using System.Text.Json;
using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class TestDungeonApproachTests
{
    [Fact]
    public void ContactRequiresTimeAndAnOpenPath(){
        foreach(bool blocked in new[]{false,true}){
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=6,dungeon=new{
                id="corridor",width=8,height=3,metersPerTile=2,entrance=new{x=1,y=1},exit=new{x=7,y=1},
                tiles=Enumerable.Range(0,8).Select(x=>new{cell=new{x,y=1},layer=0,impassableTerrain=blocked&&x==3}),
                objects=new[]{new{id="watch",name="Guard",kind=0,startsAs=2,cell=new{x=5,y=1},aggroMeters=10}},
                rules=Array.Empty<object>(),rewards=Array.Empty<object>()}});
            var map=TestDungeonLayout.ReadPackage(bytes,JsonSerializer.SerializeToUtf8Bytes(new{definitions=Array.Empty<object>()}));
            var run=new TestDungeonRun(map);
            var guard=map.Map.Objects.Single();
            var actor=EnemyPatrol.For(new object(),map,guard,0,run);
            var id=Guid.NewGuid();
            int touch=-1;
            for(int t=0;t<=3500;t+=100){
                if(actor.Tick(run,id,t,true)!=null){touch=t;break;}
                actor.Row(guard,t);
            }
            if(blocked)Assert.Equal(-1,touch);
            else{
                Assert.True(touch>=1100);
                Assert.True(actor.Near(run,guard,2.41,touch));
            }
        }
    }

    [Fact]
    public void ClearUsesRequiredObjectivesAndAnExitFallback(){
        Assert.False(DungeonClearPolicy.Ready(false,true,false));
        Assert.False(DungeonClearPolicy.Ready(true,false,true));
        Assert.True(DungeonClearPolicy.Ready(false,true,true));
        Assert.True(DungeonClearPolicy.Ready(true,true,false));
        Assert.Equal(100,DungeonClearPolicy.Gold(20,null));
        Assert.Equal(75,DungeonClearPolicy.Gold(20,"75"));
        Assert.Equal(0,DungeonClearPolicy.Gold(0,null));
    }
}
