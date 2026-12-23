using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IRLMMO.Tests;

public sealed class AdventureEnemySweepTests
{
    [Fact]
    public void CurrentRoomQueryTranslatesToPostgres()
    {
        // Compile the real query using the server's PostgreSQL provider, without opening a connection.
        using var db = new IrlmmoDbContext(new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only", o => o.UseNetTopologySuite()).Options);
        foreach (var ids in new[] { new[] { Guid.NewGuid() }, new[] { Guid.NewGuid(), Guid.NewGuid() } })
        {
            var sql = AdventureEnemies.LiveEncounterIds(db, ids).ToQueryString();
            Assert.Contains("WHERE", sql);
            Assert.Contains("status", sql.ToLowerInvariant());
        }
    }

    [Fact]
    public async Task RefreshAfterWolfVictoryOnlyReleasesFinishedFights()
    {
        await using var db = new IrlmmoDbContext(new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
        var room = new AdventureEnemies();
        var now = DateTimeOffset.UtcNow;
        CombatSessionEntity Add(string name, string status, bool here=true)
        {
            var fight = new TestDungeonFight(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),name,"wolf",2);
            var row = new CombatSessionEntity { Id=fight.CombatSessionId, EncounterId=fight.EncounterId, Status=status };
            db.CombatSessions.Add(row);
            if(here) room.Track(fight, new() { [name] = 2 });
            return row;
        }
        var wolf = Add("wolf", CombatSessionStatus.Active);
        var other = Add("bear", CombatSessionStatus.Preparing);
        var elsewhere = Add("outside", CombatSessionStatus.Active, false);
        await db.SaveChangesAsync();
        var live = await AdventureEnemies.LiveEncounterIds(db, [wolf.EncounterId, other.EncounterId]).ToArrayAsync();
        Assert.DoesNotContain(elsewhere.EncounterId, live);
        await room.Sweep(db, now, default);
        Assert.Equal(2, room.Locks().Count);
        wolf.Status=CombatSessionStatus.Victory;
        await db.SaveChangesAsync();
        await room.Sweep(db, now.AddSeconds(2), default);
        Assert.Null(room.At("wolf"));
        Assert.NotNull(room.At("bear"));
        Assert.Single(room.Locks());
    }
}
