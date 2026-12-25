using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Party;
using Xunit;

namespace IRLMMO.Tests;

public sealed class DungeonFinderRoamingTests
{
    [Fact]
    public void GuideRegistrationSurvivesRoomRemovalButCannotBeReused()
    {
        var owner=Guid.NewGuid();
        var now=DateTimeOffset.UtcNow;
        var ticket=new DungeonFinderTicket(owner,null,now,"north",["north"],[]);
        var registration=new DungeonClaims.Registration(now,"village","guide","north",[owner]);
        var json=System.Text.Json.JsonSerializer.Serialize(registration);
        var restored=System.Text.Json.JsonSerializer.Deserialize<DungeonClaims.Registration>(json)!;
        Assert.True(DungeonFinderEndpoints.MatchesRegistration(ticket,restored));
        Assert.False(DungeonFinderEndpoints.MatchesRegistration(ticket,restored with { QueuedAt=now.AddSeconds(-1) }));
        Assert.False(DungeonFinderEndpoints.MatchesRegistration(ticket,restored with { Destination="south" }));
        Assert.False(DungeonFinderEndpoints.MatchesRegistration(ticket,restored with { Members=[Guid.NewGuid()] }));
    }
}
