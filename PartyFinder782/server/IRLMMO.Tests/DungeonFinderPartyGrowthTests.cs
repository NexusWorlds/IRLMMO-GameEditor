using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Party;
using Xunit;

namespace IRLMMO.Tests;

public sealed class DungeonFinderPartyGrowthTests
{
    [Fact]
    public void SoloLeaderCanAddAssistantsAndHumansWithoutLosingQueueAge()
    {
        var leader=Guid.NewGuid();
        var friend=Guid.NewGuid();
        var party=Guid.NewGuid();
        var start=DateTimeOffset.UtcNow.AddMinutes(-3);
        var tank=new GroupFinderCandidate(leader,GroupFinderRole.Tank);
        var healer=new GroupFinderCandidate(friend,GroupFinderRole.Healer);
        var original=new DungeonFinderTicket(leader,null,start,"north",["north"],[tank]);
        var guide=new DungeonClaims.Registration(start,"village","guide","north",[leader]);
        var ai=Enumerable.Range(1,4).Select(i=>new DungeonFinderAssistant(Guid.NewGuid(),party,
            leader,"Assistant","dps","mage",1,i)).ToArray();

        var current=original;
        for(int count=1;count<=4;count++)
        {
            var refreshed=DungeonFinderEndpoints.FollowGuideRoster(current,guide,leader,[leader]);
            Assert.True(refreshed!=null);
            current=current.FollowParty(leader,party,[tank],ai[..count],["north"],null);
            Assert.True(DungeonFinderEndpoints.MatchesRegistration(current,refreshed!));
            Assert.Equal(count+1,current.Members.Count);
            Assert.Equal(leader,Assert.Single(current.HumanIds()));
            Assert.Equal(start,current.QueuedAt);
        }

        var joined=DungeonFinderEndpoints.FollowGuideRoster(current,guide,leader,[leader,friend])!;
        var mixed=current.FollowParty(leader,party,[tank,healer],ai[..3],["north"],null);
        Assert.True(joined.Members.SequenceEqual(mixed.HumanIds()));
        Assert.True(DungeonFinderEndpoints.MatchesRegistration(mixed,joined));
        Assert.Equal(start,mixed.QueuedAt);
        Assert.Equal(5,mixed.Members.Count);
        Assert.Equal(3,mixed.AssistantIds!.Length);
        var alone=DungeonFinderEndpoints.FollowGuideRoster(mixed,joined,leader,[leader])!;
        Assert.Equal(leader,Assert.Single(alone.Members));
        Assert.True(DungeonFinderEndpoints.FollowGuideRoster(mixed,joined,friend,[leader,friend])==null);
        Assert.True(DungeonFinderEndpoints.FollowGuideRoster(mixed,joined,leader,[friend])==null);
        Assert.True(DungeonFinderEndpoints.FollowGuideRoster(mixed,joined with { Destination="other" },leader,[leader])==null);
    }
}
