namespace IRLMMO.GameEditor;

internal sealed record DungeonDifficultyProfile(DungeonDifficulty Difficulty, decimal Health, decimal AttackPower,
    decimal SpellPower, decimal Armor, decimal MagicResistance);

internal sealed record DungeonEnemyPreview(decimal? Health, decimal? AttackPower, decimal? SpellPower,
    decimal? Armor, decimal? MagicResistance, bool UsesLevelCurve);

internal static class DungeonEnemyDifficulty
{
    internal static IReadOnlyList<DungeonDifficultyProfile> Profiles { get; } =
    [
        new(DungeonDifficulty.Easy, .75m, .85m, .85m, .85m, .85m),
        new(DungeonDifficulty.Medium, 1m, 1m, 1m, 1m, 1m),
        new(DungeonDifficulty.Hard, 1.30m, 1.12m, 1.12m, 1.10m, 1.10m),
        new(DungeonDifficulty.Elite, 1.80m, 1.25m, 1.25m, 1.20m, 1.20m),
        new(DungeonDifficulty.Nightmare, 2.50m, 1.45m, 1.45m, 1.35m, 1.35m),
        new(DungeonDifficulty.Boss, 4m, 1.60m, 1.60m, 1.50m, 1.50m)
    ];

    internal static void ApplyTemplate(DungeonObject placement, EnemyDifficultyPreset preset)
    {
        if (preset.RaidBase.HasValue)
            throw new ArgumentException("World Boss raid health needs a raid roster.", nameof(preset));

        placement.Difficulty = preset.Health >= 6m ? DungeonDifficulty.Boss :
            preset.Health > 1m ? DungeonDifficulty.Elite : DungeonDifficulty.Medium;
        var tier = ProfileFor(placement.Difficulty);
        placement.HealthMultiplier = preset.Health / tier.Health;
        placement.AttackMultiplier = preset.Power / tier.AttackPower;
        placement.SpellPowerMultiplier = preset.Power / tier.SpellPower;
        placement.ArmorMultiplier = preset.Armor / tier.Armor;
        placement.MagicResistanceMultiplier = preset.Resistance / tier.MagicResistance;
    }

    internal static DungeonEnemyPreview Evaluate(DungeonObject placement, Enemy enemy,
        IReadOnlyDictionary<int, EnemyCombatValues>? curve,int? previewLevel=null)
    {
        var level = previewLevel??placement.Level;
        var stats = enemy.Stats;
        EnemyCombatValues? basis = null;
        if (curve is not null && curve.TryGetValue(level, out var atLevel))
            basis = stats.Scaling is { } scaling
                ? new EnemyScaling { Archetype = scaling.Archetype }.Preview(atLevel, 1)
                : atLevel;

        var tier = ProfileFor(placement.Difficulty);
        return new(Scale(basis?.MaxHealth ?? stats.MaxHealth, tier.Health, placement.HealthMultiplier),
            Scale(basis?.AttackPower ?? stats.AttackPower, tier.AttackPower, placement.AttackMultiplier),
            Scale(basis?.SpellPower ?? stats.SpellPower, tier.SpellPower, placement.SpellPowerMultiplier),
            Scale(basis?.Armor ?? stats.Armor, tier.Armor, placement.ArmorMultiplier),
            Scale(basis?.MagicResistance ?? stats.MagicResistance, tier.MagicResistance, placement.MagicResistanceMultiplier),
            basis is not null);
    }

    private static DungeonDifficultyProfile ProfileFor(DungeonDifficulty difficulty) =>
        Profiles.FirstOrDefault(profile => profile.Difficulty == difficulty) ?? Profiles[1];

    private static decimal? Scale(decimal? value, decimal preset, decimal custom) => value is { } amount
        ? Math.Round(Math.Max(0m, amount * preset * custom), 4, MidpointRounding.AwayFromZero) : null;
}
