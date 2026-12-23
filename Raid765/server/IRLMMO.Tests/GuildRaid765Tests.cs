using System;
using System.Linq;
using IRLMMO.Api.Endpoints;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IRLMMO.Tests;

public sealed class GuildRaid765Tests
{
    [Fact]
    public void AwakenCombatGuardTranslatesOnPostgres()
    {
        // Generate SQL with the real provider and model, without opening a connection.
        var options=new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only", o=>o.UseNetTopologySuite()).Options;
        using var db=new IrlmmoDbContext(options);
        foreach(var roster in new[]{new[]{Guid.NewGuid()},new[]{Guid.NewGuid(),Guid.NewGuid()}})
        {
            var sql=GuildRaidQueries.Fighting(db,roster).Take(1).ToQueryString();
            Assert.Contains("JOIN",sql);
            Assert.Contains("WHERE",sql);
        }
    }
}
