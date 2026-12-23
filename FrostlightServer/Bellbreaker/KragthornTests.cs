using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Tests;

public sealed class KragthornTests
{
    [Fact]
    public void StaffPickerAndRaidScalingUseTheSameBoss()
    {
        var boss = WorldBossLobbyRegistry.Definitions.Single(item => item.Key == Frostlight.Key);
        Assert.Equal(Frostlight.Visual, boss.VisualAssetKey);
        var profile = WorldBossCombatProfiles.For(boss.Key);
        Assert.Equal(224000, profile.MaximumHealth(10));
        Assert.Equal(524000, profile.MaximumHealth(25));
    }

    [Fact]
    public void SummaryCombinesOnlyMatchingEnemyAddsAndKeepsActionHistory()
    {
        var hero = Actor("Frostbite", Frostlight.Goat(0));
        hero.Team = "players";
        var first = Actor("Frostbite", Frostlight.Goat(0));
        var second = Actor("Frostbite", Frostlight.Goat(0));
        var healer = Actor("Hollyhorn", Frostlight.Goat(1));
        var third = Actor("Hollyhorn", Frostlight.Goat(1));
        var dawn = Actor("Dawn Bell", Frostlight.Bell);
        var dusk = Actor("Dusk Bell", Frostlight.Bell);
        var noon = Actor("Noon Bell", Frostlight.Bell);
        var hit = Guid.NewGuid();
        var report = RaidCombatReporting.Analyze([hero, first, second, healer, third, dawn, dusk, noon], [
            Entry(first, hero, 33, hit), Entry(second, hero, 60), Entry(hero, first, 51), Entry(hero, second, 88),
            Entry(healer, first, 16), Entry(third, second, 25),
            Entry(hero, dawn, 7), Entry(hero, dusk, 8), Entry(hero, noon, 12)
        ]);
        Assert.Equal(4, report.Players.Count);
        var frost = report.Players.Single(p => p.Team == "enemies" && p.Name == "Frostbite");
        Assert.Equal(93m, frost.Totals.Damage);
        Assert.Equal(60m, frost.Totals.BiggestHit);
        Assert.Equal(139m, frost.Totals.DamageTaken);
        Assert.Equal(41m, report.Players.Single(p => p.Name == "Hollyhorn").Totals.Healing);
        Assert.Equal(27m, report.Players.Single(p => p.Name == "Frostlight Bells").Totals.DamageTaken);
        Assert.Equal(93m, report.Abilities.Single(a => a.AbilityId == "enemy_frostlight_breath").Totals.Damage);
        Assert.Equal(33m, report.Actions[hit].Damage);
    }

    private static CombatParticipantEntity Actor(string name, string key) =>
        new() { Id = Guid.NewGuid(), Team = "enemies", DisplayName = name, VisualAssetKey = key };

    private static CombatEventEntity Entry(CombatParticipantEntity from, CombatParticipantEntity to,
        decimal amount, Guid? actionId = null) => new()
    {
        ActorParticipantId = from.Id, TargetParticipantId = to.Id,
        EventType = from.Team == to.Team ? "healing_resolved" : "damage_resolved",
        AbilityId = from.Team == "players" ? "attack" :
            from.Team == to.Team ? "enemy_frostlight_bloom" : "enemy_frostlight_breath",
        PayloadJson = JsonSerializer.Serialize(new { amount, actionId })
    };
}
