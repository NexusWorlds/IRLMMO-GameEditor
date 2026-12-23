using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Api.Endpoints;

namespace IRLMMO.Tests;

public sealed class DungeonExplorationTests
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static readonly byte[] Linked=Encoding.UTF8.GetBytes("""{"definitions":[]}""");
    static byte[] Map(bool automatic=false,bool broken=false)
    {
        var tiles=Enumerable.Range(0,14).SelectMany(x=>Enumerable.Range(0,6).Select(y=>new{cell=new{x,y},layer=0})).ToArray();
        return JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=7,assets=Array.Empty<string>(),dungeon=new{
            name="Archive",explorationEnabled=true,width=14,height=6,metersPerTile=2,fogRadius=3,tiles,
            entrance=new{x=broken?0:2,y=2},exit=new{x=13,y=5},rewards=Array.Empty<int>(),
            objects=new object[]{
                new{id="gate",name="Concealed gate",kind=4,cell=new{x=4,y=2},blocksMovement=true,interactable=true,
                    interactionVisual=new{transition=1,durationMilliseconds=1000,passableAtPercent=70},passage=new{closeSeconds=1,discoverTiles=1}},
                new{id="switch",name="Lever",kind=3,cell=new{x=3,y=2},interactable=true},
                new{id="jump",name="Jump",kind=7,cell=new{x=2,y=4},passage=new{landing="pad",automatic,returnTrip=true,key="brass",quest="claimed",@switch="switch"}},
                new{id="pad",name="Landing",kind=8,cell=new{x=11,y=3}},
                new{id="camp",name="Camp",kind=6,cell=new{x=12,y=3}}},
            rules=new[]{new{sourceId="switch",targetId="gate",action=0,trigger=0}}
        }},Web);
    }
    [Fact] public void ArrivalAndPrivacy()
    {
        Assert.Throws<InvalidDataException>(()=>TestDungeonLayout.ReadPackage(Map(broken:true),Linked));
        var data=Map();
        var layout=TestDungeonLayout.ReadPackage(data,Linked);
        var package=DungeonPresentation.For(new DungeonPackage(Encoding.UTF8.GetString(data),Encoding.UTF8.GetString(Linked),new Dictionary<string,byte[]>()))!;
        Assert.False(package.DungeonJson.Contains("Concealed gate"));
        Assert.False(package.DungeonJson.Contains("brass"));
        Assert.False(package.DungeonJson.Contains("landing"));
        var shared=new AuthoredDungeonProgress(layout);
        var group=new List<TestDungeonRun>();
        for(int i=0;i<5;i++){
            var r=new TestDungeonRun(layout,shared);
            Assert.True(r.Formation(i,group));group.Add(r);
        }
        Assert.Equal(5,group.Select(r=>r.Position).Distinct().Count());
        var now=DateTimeOffset.UnixEpoch.AddDays(1);
        group[0].UpdateExploration(now,group);
        Assert.False(JsonSerializer.Serialize(group[0].ExplorationState(),Web).Contains("Concealed gate"));
        Assert.False(group[0].Use("gate"));
        group[2].UpdateExploration(now,group);
        Assert.True(JsonSerializer.Serialize(group[0].ExplorationState(),Web).Contains("Concealed gate"));
        Assert.True(group[0].Use("switch"));
        group[1].UpdateExploration(now.AddMilliseconds(699),group);Assert.DoesNotContain("gate",group[1].Open);
        group[1].UpdateExploration(now.AddMilliseconds(700),group);Assert.Contains("gate",group[1].Open);
        Assert.True(group[2].Step(1,0,now.AddSeconds(1)));
        group[1].UpdateExploration(now.AddSeconds(3),group);Assert.Contains("gate",group[1].Open);
        Assert.True(group[2].Step(-1,0,now.AddSeconds(4)));
        group[1].UpdateExploration(now.AddSeconds(4),group);Assert.DoesNotContain("gate",group[1].Open);
    }
    [Fact] public void LockedAndOneWay()
    {
        var document=JsonNode.Parse(Map())!;
        var objects=document["dungeon"]!["objects"]!.AsArray();
        var portal=objects[2]!["passage"]!;
        portal["returnTrip"]=false; portal["hideUntilReady"]=true; portal["encounter"]="guard";
        objects.Add(JsonNode.Parse("""{"kind":0,"id":"sentinel","name":"Guard","cell":{"x":10,"y":1},"encounterId":"guard","startsAs":2}"""));
        var layout=TestDungeonLayout.ReadPackage(Encoding.UTF8.GetBytes(document.ToJsonString()),Linked);
        var run=new TestDungeonRun(layout);
        var now=DateTimeOffset.UtcNow;
        run.UpdateExploration(now,[run]);Assert.True(run.Use("switch"));
        run.Keys.Add("brass");run.Quests.Add("claimed");
        Assert.True(run.Step(0,1,now));Assert.False(run.Use("jump"));
        Assert.False(JsonSerializer.Serialize(run.ExplorationState(),Web).Contains("Jump"));
        run.CombatPlacements=["sentinel"];run.ResolveCombat(true);
        Assert.True(run.Use("jump"));Assert.False(run.Use("pad"));
    }
    [Fact] public void IndependentTravel()
    {
        foreach(bool auto in new[]{false,true}){
            var layout=TestDungeonLayout.ReadPackage(Map(auto),Linked);
            var shared=new AuthoredDungeonProgress(layout);
            var a=new TestDungeonRun(layout,shared);var b=new TestDungeonRun(layout,shared);
            var now=DateTimeOffset.UtcNow;
            a.UpdateExploration(now,[a,b]);Assert.True(a.Use("switch"));
            Assert.True(a.Step(0,1,now));Assert.False(a.Use("jump"));
            a.Keys.Add("brass");Assert.False(a.Use("jump"));a.Quests.Add("claimed");
            if(auto)Assert.True(a.Step(0,1,now.AddSeconds(1)));else Assert.True(a.Use("jump"));
            Assert.Equal(new TestDungeonLayout.Cell(11,3),a.Position);
            Assert.Equal(layout.Map.Entrance,b.Position);
            Assert.Contains(11,shared.Seen[3]);
            Assert.True(a.Step(1,0,now.AddSeconds(2)));Assert.True(a.Use("pad"));
            Assert.Equal(new TestDungeonLayout.Cell(2,4),a.Position);
            Assert.True(b.Recall());Assert.Equal(new TestDungeonLayout.Cell(12,3),b.Position);
            b.CombatEncounterId=Guid.NewGuid();Assert.False(b.Recall());Assert.False(a.Use("jump"));
        }
    }
}
