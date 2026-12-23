namespace IRLMMO.GameEditor;

public sealed class EnemyScaling
{
    public string ArchetypeId { get; init; } = "";
    public EnemyMultipliers Archetype { get; init; } = new();
    public EnemyBaseOverrides BaseAtLevelOne { get; init; } = new();
    public EnemyPrimaryOverrides PrimaryAtLevelOne { get; init; } = new();
    public decimal LateGameGrowth { get; set; } = 1m;
    public const int GrowthAnchorLevel = 50;

    public EnemyMultipliers Encounter { get; init; } = new();
    public string? EncounterSource { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DifficultyTemplate { get; set; }
    public int? RaidBaseHealth { get; set; }
    public int? RaidHealthPerFighter { get; set; }
    public int? MinimumRaidSize { get; set; }
    public int? MinimumRaidLevel { get; set; }

    internal EnemyCombatValues PreviewAt(int level, EnemyCombatValues atLevel, EnemyCombatValues atOne, int fighters)
    {
        var progress = Math.Clamp((level - 1m) / (GrowthAnchorLevel - 1), 0m, 1m);
        var growth = 1m + (LateGameGrowth - 1m) * progress;

        decimal Primary(decimal stock, decimal first, decimal? authored) =>
            Math.Max(0m, Round((authored ?? first) + (stock - first) * growth));

        static decimal Offset(decimal stock, decimal first, decimal? authored) =>
            authored.HasValue ? authored.Value - first + stock : stock;

        var primary = PrimaryAtLevelOne;
        var strength = Primary(atLevel.Strength, atOne.Strength, primary.Strength);
        var agility = Primary(atLevel.Agility, atOne.Agility, primary.Agility);
        var stamina = Primary(atLevel.Stamina, atOne.Stamina, primary.Stamina);
        var intelligence = Primary(atLevel.Intelligence, atOne.Intelligence, primary.Intelligence);
        var spirit = Primary(atLevel.Spirit, atOne.Spirit, primary.Spirit);
        var defense = Primary(atLevel.Defense, atOne.Defense, primary.Defense);

        // Apply changes using the enemy coefficients in CombatStatAuthority.BuildEnemyDerived.
        // Retain the server snapshot's level bonuses and the draft's direct stat offsets.
        var basis = atLevel with
        {
            Strength = strength,
            Agility = agility,
            Stamina = stamina,
            Intelligence = intelligence,
            Spirit = spirit,
            Defense = defense,
            MaxHealth = Math.Max(0m, Round(Offset(atLevel.MaxHealth, atOne.MaxHealth, BaseAtLevelOne.Health)
                + (stamina - atLevel.Stamina) * 10m)),
            AttackPower = Math.Max(0m, Round(Offset(atLevel.AttackPower, atOne.AttackPower, BaseAtLevelOne.AttackPower)
                + (strength - atLevel.Strength) * 1.55m + (agility - atLevel.Agility) * 0.60m)),
            SpellPower = Math.Max(0m, Round(Offset(atLevel.SpellPower, atOne.SpellPower, BaseAtLevelOne.SpellPower)
                + (intelligence - atLevel.Intelligence) * 2.15m)),
            HealingPower = Math.Max(0m, Round(Offset(atLevel.HealingPower, atOne.HealingPower, BaseAtLevelOne.Healing)
                + (spirit - atLevel.Spirit) * 1.35m + (intelligence - atLevel.Intelligence) * 0.45m)),
            Armor = Math.Max(0m, Offset(atLevel.Armor, atOne.Armor, BaseAtLevelOne.Armor)),
            MagicResistance = Math.Max(0m, Offset(atLevel.MagicResistance, atOne.MagicResistance, BaseAtLevelOne.MagicResistance))
        };
        return Preview(basis, fighters);
    }

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    internal EnemyCombatValues Preview(EnemyCombatValues basis, int fighters)
    {
        static decimal Scaled(decimal value, decimal archetype, decimal encounter) =>
            Math.Round(value * archetype * encounter, 4, MidpointRounding.AwayFromZero);

        var health = RaidBaseHealth is { } baseHealth && RaidHealthPerFighter is { } perFighter
            ? baseHealth + (decimal)perFighter * fighters
            : Scaled(basis.MaxHealth, Archetype.Health, Encounter.Health);
        return basis with
        {
            MaxHealth = health,
            AttackPower = Scaled(basis.AttackPower, Archetype.AttackPower, Encounter.AttackPower),
            SpellPower = Scaled(basis.SpellPower, Archetype.SpellPower, Encounter.SpellPower),
            Armor = Math.Max(0m, Scaled(basis.Armor, Archetype.Armor, Encounter.Armor)),
            MagicResistance = Math.Max(0m, Scaled(basis.MagicResistance, Archetype.MagicResistance, Encounter.MagicResistance)),
            HealingPower = Scaled(basis.HealingPower, Archetype.Healing, Encounter.Healing)
        };
    }
}

public sealed class EnemyPrimaryOverrides
{
    public decimal? Strength { get; set; }
    public decimal? Agility { get; set; }
    public decimal? Stamina { get; set; }
    public decimal? Intelligence { get; set; }
    public decimal? Spirit { get; set; }
    public decimal? Defense { get; set; }

    internal bool IsValid => Strength is not < 0 && Agility is not < 0 && Stamina is not < 0 &&
        Intelligence is not < 0 && Spirit is not < 0 && Defense is not < 0;
}

public sealed class EnemyBaseOverrides
{
    public decimal? Health { get; set; }
    public decimal? AttackPower { get; set; }
    public decimal? SpellPower { get; set; }
    public decimal? Armor { get; set; }
    public decimal? MagicResistance { get; set; }
    public decimal? Healing { get; set; }

    internal bool IsValid => Health is not < 0 && AttackPower is not < 0 && SpellPower is not < 0 &&
        Armor is not < 0 && MagicResistance is not < 0 && Healing is not < 0;
}

public sealed class EnemyMultipliers
{
    public decimal Health { get; set; } = 1;
    public decimal AttackPower { get; set; } = 1;
    public decimal SpellPower { get; set; } = 1;
    public decimal Armor { get; set; } = 1;
    public decimal MagicResistance { get; set; } = 1;
    public decimal Healing { get; set; } = 1;

    internal bool IsValid =>
        Health >= 0 && AttackPower >= 0 && SpellPower >= 0 && Armor >= 0 && MagicResistance >= 0 && Healing >= 0;
}

public sealed record EnemyCombatValues(decimal MaxHealth, decimal AttackPower, decimal SpellPower, decimal Armor,
    decimal MagicResistance, decimal HealingPower, decimal Strength, decimal Agility, decimal Stamina,
    decimal Intelligence, decimal Spirit, decimal Defense, decimal CriticalChance, decimal Dodge, decimal Accuracy)
{
    internal decimal GuardStrength => Defense * 1.4m + Stamina * 0.7m + Strength * 0.25m;

    internal decimal Mitigation(int level, bool magical)
    {
        static decimal Ratio(decimal value, decimal constant) => value <= 0m ? 0m : value / (value + constant);

        var defense = Math.Clamp(Ratio(Defense, 90m + level * 15m) * 0.30m, 0m, 0.25m);
        var armor = Math.Clamp(Ratio(magical ? MagicResistance : Armor, 55m + level * 18m) * 0.60m, 0m, 0.65m);
        return 1m - (1m - defense) * (1m - armor);
    }
}
