using IRLMMO.Api.Endpoints;
using IRLMMO.Authoring;
using System.Text.Json;

namespace IRLMMO.Tests;

public sealed class DungeonGoalTests
{
    [Fact]
    public void RespawnIsSharedAndPersistsWithIndividualQuestProgress()
    {
        var tiles=Enumerable.Range(0,8).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        var layout=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=9,dungeon=new{
            id="mine",name="Mine",explorationEnabled=true,width=8,height=8,metersPerTile=2,tiles,
            entrance=new{x=2,y=2},exit=new{x=0,y=2},rules=Array.Empty<object>(),rewards=Array.Empty<object>(),
            objects=new object[]{
                new{id="giver",kind=1,cell=new{x=1,y=1},interactable=true,contentId="guide"},
                new{id="book",name="Book",kind=11,cell=new{x=2,y=1},interactable=true,passage=new{style="Pickup",respawnSeconds=2}},
                new{id="miner",name="Miner",kind=11,cell=new{x=3,y=2},interactable=true}
            }
        }});
        var map=TestDungeonLayout.ReadPackage(layout,"""
            {"definitions":[{"id":"guide","record":{"id":"guide","quests":[{"targetId":"q"}]}},
             {"id":"q","record":{"id":"q","name":"Books","description":"","offerNpcId":"guide","turnInNpcId":"guide",
             "objectives":[{"kind":"collectDungeonItem","target":"book","dungeonId":"mine","amount":2}]}}]}
            """u8.ToArray());
        var team=new AuthoredDungeonProgress(map);
        var a=new TestDungeonRun(map,team);
        var b=new TestDungeonRun(map,team);
        var now=DateTimeOffset.UtcNow;
        void Tick(int ms){
            a.UpdateExploration(now.AddMilliseconds(ms),[a,b]);
            b.UpdateExploration(now.AddMilliseconds(ms),[a,b]);
        }
        Tick(0);
        a.AcceptQuest();
        Assert.False(b.QuestAccepted);
        b.AcceptQuest();
        var book=map.Markers["book"];
        Assert.True(a.Claim(book));
        Assert.True(a.Claim(map.Markers["miner"]));
        Assert.Equal(1,b.QuestProgress);
        Assert.False(b.TryTurnInQuest());
        team.Claims=JsonSerializer.Deserialize<DungeonClaims>(JsonSerializer.Serialize(team.Claims))!;
        Tick(1999);
        Assert.False(b.Claim(book));
        Tick(2000);
        Assert.True(b.Claim(book));
        Assert.False(a.Claim(book));
        Assert.Equal(2,a.QuestProgress);
        Assert.Equal(2,b.QuestProgress);
        Assert.True(b.TryTurnInQuest());
        Assert.False(a.QuestTurnedIn);
        Tick(90000);
        Assert.False(b.Claim(map.Markers["miner"]));
    }

    [Fact]
    public void CountOnlyMatchingActions()
    {
        DungeonGoal.Marker[] markers=[
            new("miner","Miner","rescueNpc"),new("second","Miner","rescueNpc"),new("book","Journal","collectDungeonItem",true),
            new("lever","Lever","activateSwitch"),new("camp","Camp","reachCheckpoint"),new("gold","Cache","openTreasureChest"),
            new("boss","Warden","killEnemy",false,"warden")
        ];
        var goals=DungeonGoal.Resolve([new("rescueNpc","name:Miner",2,"mine"),new("collectDungeonItem","book",2,"mine"),
            new("activateSwitch","lever",1,"mine"),new("reachCheckpoint","camp",1,"mine"),
            new("openTreasureChest","gold",1,"mine"),new("completeDungeon","mine",1,"mine"),new("defeatEnemy","warden",1)],"mine","Mine",markers);
        var tally=new QuestTally();
        Assert.False(tally.Apply(goals,"unknown",false));
        foreach(var id in new[]{"miner","second","book","book","camp","lever","gold","boss","$exit"})
            Assert.True(tally.Apply(goals,id,id=="book"));
        Assert.False(tally.Apply(goals,"book",true));
        Assert.False(tally.Apply(goals,"lever",false));
        var saved=JsonSerializer.Deserialize<QuestTally>(JsonSerializer.Serialize(tally))!;
        Assert.Equal(9,goals.Sum(saved.Count));
        Assert.Throws<InvalidDataException>(()=>DungeonGoal.Resolve([new("activateSwitch","camp",1,"mine")],"mine","Mine",markers));
        Assert.Throws<InvalidDataException>(()=>DungeonGoal.Resolve([new("collectDungeonItem","book",1,"other")],"mine","Mine",markers));
        Assert.Throws<InvalidDataException>(()=>DungeonGoal.Resolve([new("rescueNpc","miner",2,"mine")],"mine","Mine",markers));
    }
}
