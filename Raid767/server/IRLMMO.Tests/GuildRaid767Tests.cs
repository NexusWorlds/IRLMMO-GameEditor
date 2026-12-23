using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using IRLMMO.Infrastructure.Data.Migrations;
using Xunit;

namespace IRLMMO.Tests;

public sealed class GuildRaid767Tests
{
    [Fact]
    public void GuardianMigrationFollowsFrostlightAndSuppliesAllCastReferences()
    {
        var registry = typeof(DatabaseMigrationRunner).GetField("Migrations", BindingFlags.NonPublic | BindingFlags.Static);
        var steps = Assert.IsAssignableFrom<IEnumerable<DatabaseMigrationDefinition>>(registry?.GetValue(null)).ToList();
        var fix = GuildRaid767Migration.Definition;
        var original = FrostlightMigration.Definition;
        Assert.Single(steps, x => x.Id == fix.Id);
        Assert.True(steps.IndexOf(original) >= 0 && steps.IndexOf(fix) > steps.IndexOf(original));
        var insert = fix.Sql.Substring(0, fix.Sql.IndexOf("ON CONFLICT", StringComparison.Ordinal));
        Assert.Contains("INSERT INTO ability_definitions", insert);
        Assert.Contains("'enemy_frostlight_bloom'", insert);
        Assert.Contains("ON CONFLICT (id) DO NOTHING", fix.Sql);
        foreach (var move in new[] { "smash", "chime", "hooves", "blizzard", "smash", "bloom" })
        {
            var key = "'enemy_frostlight_" + move + "'";
            Assert.Contains(key, original.Sql + insert);
            Assert.Contains("(" + key + ")", fix.Sql);
        }
    }
}
