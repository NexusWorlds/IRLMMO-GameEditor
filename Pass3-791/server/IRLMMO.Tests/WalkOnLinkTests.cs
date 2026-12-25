using IRLMMO.Api.Endpoints;
using System.Text.Json;
using Xunit;

namespace IRLMMO.Tests;

public sealed class WalkOnLinkTests
{
    static TestDungeonRun Map(int start, bool blocked=false)
    {
        var map=new{
            id="from",width=12,height=8,metersPerTile=2,explorationEnabled=true,
            entrance=new{x=start,y=3},exit=new{x=10,y=5},
            tiles=Enumerable.Range(0,96).Select(i=>new{cell=new{x=i%12,y=i/12},layer=0}),
            objects=new object[]{
                new{id="sign",name="To next",cell=new{x=5,y=3},kind=7,interactable=true,
                    passage=new{toMap="next",landing="back",@switch=blocked?"lever":""}},
                new{id="lever",name="Lever",cell=new{x=2,y=5},kind=3,interactable=true}
            },rules=Array.Empty<object>(),rewards=Array.Empty<object>()
        };
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=10,dungeon=map});
        return new TestDungeonRun(TestDungeonLayout.ReadPackage(bytes,
            JsonSerializer.SerializeToUtf8Bytes(new{definitions=Array.Empty<object>()})));
    }

    [Fact]
    public void MovementEntersOnceAndRearmsAfterSteppingOff()
    {
        var run=Map(3);
        var now=DateTimeOffset.UtcNow;
        int step=0;
        TestDungeonLayout.Placement? Walk(int dx){
            run.Move(dx,0,100,++step,now.AddMilliseconds(step*120),out var link);
            return link;
        }
        TestDungeonLayout.Placement? first=null;
        for(int i=0;i<50&&first==null;i++)first=Walk(1);
        Assert.True(first?.Id=="sign"&&run.Position.X==5);
        Assert.True(run.CanCross(first!));
        Assert.True(Walk(1)==null && run.Position.X==5);
        Assert.False(run.Move(1,0,100,step,now.AddMinutes(1),out var replay));
        Assert.True(replay==null);
        for(int i=0;i<50&&run.Position.X==5;i++)Assert.True(Walk(-1)==null);
        Assert.True(run.Position.X==4);
        Assert.True(run.CanCross(first!)); // Adjacent click still works.
        for(int i=0;i<50;i++)if(Walk(1)?.Id=="sign")return;
        throw new Exception("Expected return after a fresh entry.");
    }

    [Fact]
    public void CombatAndLocksCannotTriggerTravel()
    {
        var now=DateTimeOffset.UtcNow;
        var locked=Map(3,true);
        for(int i=1;i<=30;i++){
            locked.Move(1,0,100,i,now.AddMilliseconds(i*120),out var link);
            Assert.True(link==null);
        }
        Assert.True(locked.Position.X>5);
        var fighting=Map(3);
        fighting.CombatEncounterId=Guid.NewGuid();
        Assert.False(fighting.Move(1,0,250,1,now,out var denied));
        Assert.True(denied==null);
    }
}
