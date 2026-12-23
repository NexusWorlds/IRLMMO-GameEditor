using System;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Gameplay;
using Xunit;

namespace IRLMMO.Tests;

public sealed class GuildRaid766Tests
{
    [Fact]
    public void InitiatorAndRosterUseExclusiveCombatProjectionAndCanReturn()
    {
        var home=Guid.NewGuid();
        var encounter=Guid.NewGuid();
        foreach (var returnAllowed in new[] {true,false})
        {
            var world=new CharacterWorldStateEntity { WorldState=CharacterWorldState.InHome,
                HomeRole=HomeOccupantRole.Guest, ActiveHomeInstanceId=home };
            Assert.False(GuildRaid.Enter(world,Guid.NewGuid(),encounter));
            Assert.Equal(home,world.ActiveHomeInstanceId);
            Assert.True(GuildRaid.Enter(world,home,encounter));
            Assert.Equal(CharacterWorldState.InCombat,world.WorldState);
            Assert.Equal(encounter,world.ActiveEncounterId);
            Assert.Null(world.ActiveHomeInstanceId);
            Assert.Null(world.HomeRole);
            Assert.False(GuildRaid.Enter(world,home,Guid.NewGuid()));
            Assert.Equal(encounter,world.ActiveEncounterId);
            GuildRaid.Exit(world,returnAllowed?home:null);
            Assert.Null(world.ActiveEncounterId);
            Assert.Equal(returnAllowed?home:(Guid?)null,world.ActiveHomeInstanceId);
            Assert.Equal(returnAllowed?HomeOccupantRole.Guest:null,world.HomeRole);
            Assert.Equal(returnAllowed?CharacterWorldState.InHome:CharacterWorldState.Exploring,world.WorldState);
        }
    }
}
