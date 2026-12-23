using IRLMMO.Authoring;
using DungeonRules = IRLMMO.Authoring.PartyPolicy;
using IRLMMO.Core.Party;
using IRLMMO.Api.Endpoints;
using static IRLMMO.Core.Party.GroupFinderRole;

namespace IRLMMO.Tests;

public sealed class EditorExpansionTests
{
    private static DungeonFinderTicket Party(params GroupFinderRole[] roles)
    {
        var members=roles.Select(r=>new GroupFinderCandidate(Guid.NewGuid(),r)).ToArray();
        return new(members[0].CharacterId,null,DateTimeOffset.UtcNow,null,["map"],members);
    }
    private static DungeonFinderMatch? Match(DungeonRules p,DungeonFinderTicket t,bool early=true,params DungeonFinderTicket[] others)
        =>DungeonFinderMatcher.SelectPolicy([t,..others],new Dictionary<string,DungeonRules?>{["map"]=p},early?t.OwnerId:null);

    [Fact] public void MatchPresets()
    {
        Assert.NotNull(Match(DungeonRules.Hard(),Party(Tank,Healer,Support,Damage,Damage),false));
        Assert.Null(Match(DungeonRules.Hard(),Party(Tank,Healer,Damage,Damage,Damage)));
        Assert.Null(Match(DungeonRules.Casual(),Party(Tank,Support,Damage),false));
        Assert.NotNull(Match(DungeonRules.Casual(),Party(Tank,Support,Damage)));
        Assert.NotNull(Match(DungeonRules.Casual(),Party(Tank),true,Party(Healer,Healer)));
        Assert.Null(Match(DungeonRules.Casual(),Party(Tank,Damage,Damage)));
        Assert.NotNull(Match(new(),Party(Damage)));
        Assert.NotNull(Match(new(){Minimum=3,Maximum=3},Party(Damage,Damage,Damage),false));
        Assert.Null(Match(new(){Minimum=3,Maximum=3},Party(Damage,Damage)));
        Assert.Null(Match(new(){Maximum=2},Party(Tank,Damage,Damage)));
        Assert.Null(Match(new(),Party(Tank) with {EligibleDungeons=[]}));
        Assert.NotNull(new DungeonRules{Minimum=2,Tanks=2,Support=1}.Error());
    }

    [Fact] public void HumanPriority()
    {
        var group=Party(Tank,Healer,Support,Damage,Damage);
        var bot=group.Members.Last().CharacterId;
        group=group with {AssistantIds=[bot]};
        var human=Party(Damage);
        var match=Match(DungeonRules.Hard(),group,false,human)!;
        Assert.Contains(human.OwnerId,match.Tickets.SelectMany(t=>t.HumanIds()));
        Assert.DoesNotContain(bot,match.Tickets.SelectMany(t=>t.Members.Select(m=>m.CharacterId)));
        var policy=DungeonRules.Hard(); policy.MaxAssistants=0;
        Assert.Null(Match(policy,group));
        Assert.Null(Match(policy,group,false,human with {EligibleDungeons=["other"]}));
        Assert.NotNull(Match(policy,group,false,human));
    }

    [Fact] public void AchievementChains()
    {
        var first=new Award{Key="achievement.a",Description="First"};
        var second=new Award{Key="achievement.b",Description="Second",Prerequisites=[first.Key],
            Requirements=[new(){Target=5},new(){Statistic="stat.quest.completed.v1",Target=10}]};
        Assert.Equal(first,Award.Validate([second,first])[0]);
        Assert.Equal(750L,second.Progress(_=>5));
        second.Match="OR";
        Assert.Equal(1000L,second.Progress(_=>5));
        first.Prerequisites.Add(second.Key);
        Assert.Throws<InvalidDataException>(()=>Award.Validate([first,second]));
        first.Prerequisites.Clear();second.Scope="account";
        Assert.Throws<InvalidDataException>(()=>Award.Validate([first,second]));
        Assert.Throws<InvalidDataException>(()=>Award.Validate([first,first]));
        first.Requirements[0].Target=0;
        Assert.Throws<InvalidDataException>(()=>Award.Validate([first]));
    }

    [Fact] public void LateSeatRequiresLiveSafeRun()
    {
        var assembly=typeof(TestDungeonLayout).Assembly;
        byte[] Resource(string name)
        {
            using var input=assembly.GetManifestResourceStream("IRLMMO.Api.TestDungeonContent."+name)!;
            using var memory=new MemoryStream();input.CopyTo(memory);return memory.ToArray();
        }
        var map=System.Text.Json.Nodes.JsonNode.Parse(Resource("dungeon.json"))!;
        map["dungeon"]!["partyPolicy"]=System.Text.Json.Nodes.JsonNode.Parse("""{"type":"Cave","minimum":1,"maximum":2}""");
        var layout=TestDungeonLayout.ReadPackage(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(map),
            Resource("linked-content.json"),TestDungeonLayout.Instance.Quest);
        var lead=Party(Tank);
        var bot=new DungeonFinderAssistant(Guid.NewGuid(),Guid.NewGuid(),lead.OwnerId,"Bot","healer","priest",1,1);
        var run=new DungeonFinderInstance(new(layout,"unlock","",null),
            new Dictionary<Guid,DungeonFinderCharacter>{[lead.OwnerId]=new("Leader","{}")},assistants:[bot]);
        run.Humans[lead.OwnerId]=lead.Members.Single();
        var guest=Party(Damage) with {EligibleDungeons=[layout.Map.Id]};
        Assert.Null(DungeonFinderEndpoints.Fit(run,guest));
        var owner=run.Enter(lead.OwnerId)!;
        Assert.Empty(DungeonFinderEndpoints.Fit(run,guest)!.AssistantIds!);
        Assert.Null(DungeonFinderEndpoints.Fit(run,guest with {EligibleDungeons=[]}));
        owner.CombatEncounterId=Guid.NewGuid();
        Assert.Null(DungeonFinderEndpoints.Fit(run,guest));
        owner.CombatEncounterId=null;
        run.Closed=true;
        Assert.Null(DungeonFinderEndpoints.Fit(run,guest));
    }

    [Fact] public void SafeSpawn()
    {
        var layout=TestDungeonLayout.Instance;
        var shared=new AuthoredDungeonProgress(layout);
        var leader=new TestDungeonRun(layout,shared);
        var late=new TestDungeonRun(layout,shared);
        Assert.True(late.SafeArrival([leader]));
        Assert.True(late.Position!=leader.Position && late.AggroTarget()==null);
        Assert.True(layout.CanWalk(late.Position,late.Open));
        Assert.False(late.Completed);
    }
}
