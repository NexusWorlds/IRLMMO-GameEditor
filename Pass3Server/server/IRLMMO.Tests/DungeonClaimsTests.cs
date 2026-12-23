using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Combat;
using IRLMMO.Authoring;

namespace IRLMMO.Tests;

public sealed class DungeonClaimsTests
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    private static TestDungeonLayout Sample()
    {
        var tiles=Enumerable.Range(0,8).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        var herb=new DungeonPrize{Lines=[new(){Item="ore"}],Profession="mining",Charges=2,Respawn=10,Personal=true};
        var layout=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=8,dungeon=new{
            explorationEnabled=true,width=8,height=8,metersPerTile=2,tiles,entrance=new{x=2,y=2},exit=new{x=0,y=2},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>(),objects=new object[]{
                new{id="cache",kind=9,cell=new{x=3,y=2},interactable=true,objective=true,prize=new DungeonPrize{Minimum=0,Maximum=0,Gold=20}},
                new{id="mine",kind=10,cell=new{x=2,y=3},interactable=true,prize=herb},
                new{id="ore1",kind=10,cell=new{x=5,y=3},interactable=true,prize=herb with{Pool="vein"}},
                new{id="ore2",kind=10,cell=new{x=6,y=3},interactable=true,prize=herb with{Pool="vein"}},
                new{id="scout",kind=11,cell=new{x=2,y=1},interactable=true,objective=true}
            }
        }},Web);
        return TestDungeonLayout.ReadPackage(layout,"{\"definitions\":[]}"u8.ToArray());
    }

    [Fact] public void SimultaneousAccess()
    {
        var map=Sample();
        var team=new AuthoredDungeonProgress(map);
        var now=DateTimeOffset.UtcNow;
        TestDungeonRun Join(AuthoredDungeonProgress instance){
            var run=new TestDungeonRun(map,instance){Viewer=Guid.NewGuid()};
            run.UpdateExploration(now,[run]);return run;
        }
        var a=Join(team);var b=Join(team);
        var chest=map.Markers["cache"];var mine=map.Markers["mine"];
        int payouts=0;
        Parallel.Invoke(()=>{if(a.Claim(chest))Interlocked.Increment(ref payouts);},
            ()=>{if(b.Claim(chest))Interlocked.Increment(ref payouts);});
        Assert.Equal(1,payouts);
        Assert.False(a.Use("cache"));
        Assert.False(Join(team).MayClaim(chest));
        Assert.False(a.ObjectivesMet);Assert.True(b.Claim(map.Markers["scout"]));
        Assert.True(a.ObjectivesMet);Assert.False(b.Claim(map.Markers["scout"]));
        Assert.True(a.Claim(mine));Assert.False(a.Claim(mine));Assert.True(b.Claim(mine));
        a.UpdateExploration(now.AddSeconds(10),[a,b]);Assert.True(a.Claim(mine));
        a.UpdateExploration(now.AddMinutes(1),[a,b]);Assert.False(a.Claim(mine));
        var restored=Join(new AuthoredDungeonProgress(map,team.Id){Claims=JsonSerializer.Deserialize<DungeonClaims>(JsonSerializer.Serialize(team.Claims,Web),Web)!});
        Assert.False(restored.MayClaim(chest));Assert.True(restored.ObjectivesMet);
        Assert.Equal(1,map.Pools["vein"].Count(a.Included));
        Assert.Equal(a.Included(map.Markers["ore1"]),restored.Included(map.Markers["ore1"]));
        Assert.True(Join(new AuthoredDungeonProgress(map)).MayClaim(chest));
        Assert.True(a.Step(-1,0,now.AddMinutes(2)));Assert.True(a.Step(-1,0,now.AddMinutes(3)));Assert.True(a.Completed);
    }

    [Fact] public void DrawAndRoll()
    {
        var p=new DungeonPrize{Minimum=3,Maximum=5,Duplicates=true,Lines=[
            new(){Item="quest",Quest="needed",Guaranteed=true},new(){Item="coin",Guaranteed=true},
            new(){Item="ruby",Weight=3},new(){Item="pearl",Low=2,High=4}]};
        Assert.Null(p.Error(false));
        var draw=p.Draw(l=>l.Quest=="",n=>n-1).ToArray();
        Assert.Equal(6,draw.Length);Assert.Equal("coin",draw[0].Line.Item);
        Assert.Equal("pearl",draw[1].Line.Item);Assert.Equal(4,draw[1].Quantity);
        Assert.Equal(5,p.Draw(_=>true,_=>0).Count());
        Assert.NotNull((p with{Duplicates=false}).Error(false));
        var users=new[]{Guid.NewGuid(),Guid.NewGuid()};
        var offer=GroupLootOffer.Create("ruby","Gem","","","rare",1,users.Select(x=>new EnemyLootRoller(x,x,"Player")));
        var now=DateTimeOffset.UtcNow;
        var ledger=new DungeonClaims();
        ledger.Enqueue(offer,now);ledger.Enqueue(offer with{Id=Guid.NewGuid()},now);
        var key=offer.Id.ToString();
        Assert.False(ledger.Answer(Guid.NewGuid(),key,true,now));
        Assert.True(ledger.Answer(users[0],key,true,now));
        Assert.False(ledger.Answer(users[0],key,false,now));
        Assert.True(ledger.Answer(users[1],key,false,now));
        Assert.Null(ledger.Resolve(now));
        ledger=JsonSerializer.Deserialize<DungeonClaims>(JsonSerializer.Serialize(ledger,Web),Web)!;
        Assert.Equal(users[0],ledger.Resolve(now.AddSeconds(3))!.Winner!.CharacterId!.Value);
        Assert.False(ledger.Answer(users[1],key,true,now.AddSeconds(3)));
        Assert.Null(ledger.Resolve(now.AddSeconds(4)));
        Assert.Null(ledger.Resolve(now.AddSeconds(15))!.Winner);
        Assert.Empty(ledger.Offers);
    }
}
