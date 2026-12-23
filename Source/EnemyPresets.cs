using System.Text.Json;

namespace IRLMMO.GameEditor;

internal sealed record EnemyDifficultyPreset(string Name, string Encounter, string Group, decimal Health,
    decimal Power, decimal Armor, decimal Resistance, int? RaidBase = null, int? RaidPerFighter = null)
{
    public string Label => $"{Name}  |  {Encounter}";

    internal string Summary
    {
        get
        {
            var health = RaidBase is { } raidBase
                ? $"{raidBase:N0} HP + {RaidPerFighter:N0} HP per fighter"
                : $"{Health:0.##}× health";
            return $"{Group} · {health} · {Power:0.###}× attack and spell power · " +
                $"{Armor:0.##}× armor · {Resistance:0.##}× magic resistance";
        }
    }

    internal void Apply(Enemy enemy)
    {
        var scaling = enemy.Stats.Scaling ??= new EnemyScaling { ArchetypeId = enemy.EncounterArchetypeId };
        scaling.DifficultyTemplate = Name;
        scaling.Encounter.Health = Health;
        scaling.Encounter.AttackPower = Power;
        scaling.Encounter.SpellPower = Power;
        scaling.Encounter.Armor = Armor;
        scaling.Encounter.MagicResistance = Resistance;
        scaling.RaidBaseHealth = RaidBase;
        scaling.RaidHealthPerFighter = RaidPerFighter;
        scaling.MinimumRaidSize = RaidBase.HasValue ? 10 : null;
        scaling.MinimumRaidLevel = RaidBase.HasValue ? 48 : null;
    }
}

internal sealed record EnemyAbilityPreset(EnemyAbility Ability, string Category, bool IsNew = false)
{
    public string Label => Ability.Name;
}

internal sealed record EnemyMechanicPreset(string Label, string Category, string Summary, string Trigger,
    decimal Threshold, string? AbilityKey = null, string? SummonName = null, int SummonCount = 0,
    decimal? EnrageMultiplier = null, string? Announcement = null, string? PhaseName = null);

internal static class EnemyPresets
{
    internal const string HealthTrigger = "Health at or below (%)";
    internal const string TimeTrigger = "Elapsed time (seconds)";

    internal static IReadOnlyList<EnemyDifficultyPreset> Difficulties { get; } =
    [
        new("Roadside", "Regular World Encounter", "1 player", 1m, 1m, 1m, 1m),
        new("Vanguard Elite", "World Event / World Dungeon Enemy", "3–5 players", 3.2m, 1.25m, 1.15m, 1.10m),
        new("Dreadlord", "World Event Boss", "3–5 players", 6m, 1.45m, 1.25m, 1.20m),
        new("Nightmare", "World Dungeon Boss", "3–5 players", 8m, 1.60m, 1.35m, 1.25m),
        new("Cataclysm", "Instanced Dungeon Boss", "5-player party", 11m, 1.80m, 1.45m, 1.35m),
        new("Worldbreaker", "World Boss", "10+ fighters, level 48+", 1m, 4.875m, 1.65m, 1.35m, 30_000, 25_000)
    ];

    internal static IReadOnlyList<EnemyMechanicPreset> Mechanics { get; } =
    [
        new("Opening Tell", "Elite", "Warn the party with a Heavy Tell eight seconds into the fight.",
            TimeTrigger, 8, "enemy_heavy_tell"),
        new("Cornered Beast", "Elite", "A wounded enemy braces and answers with a Guarded Crash at 45% HP.",
            HealthTrigger, 45, "enemy_guarded_crash"),
        new("Rallying Call", "Elite", "At 50% HP, give an ally a chance to recover with Support Pulse.",
            HealthTrigger, 50, "enemy_support_pulse"),
        new("Call for Backup", "Elite", "At 50% HP, announce and summon one chosen reinforcement.",
            HealthTrigger, 50, SummonName: "reinforcement", SummonCount: 1, Announcement: "Reinforcements are coming!"),
        new("Raise the Guard", "Event / Dungeon Boss", "Bone Warden-inspired add wave. Summon two chosen guards at 70% HP.",
            HealthTrigger, 70, SummonName: "guard", SummonCount: 2, Announcement: "Rise and defend me!"),
        new("Second Guard Wave", "Event / Dungeon Boss", "Set up the Bone Warden-style second wave at 35% HP.",
            HealthTrigger, 35, SummonName: "guard", SummonCount: 2, Announcement: "More guards! To me!"),
        new("Webbed Ground", "Event / Dungeon Boss", "Frozen Spider-inspired phase at 70% HP. An interruptible web cast delays its target.",
            HealthTrigger, 70, "editor_enemy_web_snare", Announcement: "Webs spread across the floor!", PhaseName: "Webbed Ground"),
        new("Shelter from the Storm", "Event / Dungeon Boss", "At 40% HP, warn the group and start an interruptible party-wide spell.",
            HealthTrigger, 40, "editor_enemy_frost_volley", Announcement: "The air turns bitterly cold."),
        new("Last Stand", "Event / Dungeon Boss", "Announce an enrage at 25% HP with a proposed 25% damage increase.",
            HealthTrigger, 25, EnrageMultiplier: 1.25m, Announcement: "The enemy lashes out in desperation!"),
        new("Hold the Line", "World Boss", "Marshal-inspired interrupt check. Start the boss's shield cast at 30 seconds.",
            TimeTrigger, 30, "enemy_marshal_hold_the_line"),
        new("Armor Break", "World Boss", "Marshal-inspired enrage at four minutes with a proposed 50% outgoing damage increase.",
            TimeTrigger, 240, EnrageMultiplier: 1.50m, Announcement: "The boss breaks its armor and presses the attack!"),
        new("Eruption", "World Boss", "Cinderback's raid-wide finisher at 5% HP. The six-second cast gives the raid time to react.",
            HealthTrigger, 5, "enemy_eruption")
    ];

    private static IReadOnlyList<EnemyAbilityPreset> BuiltIns { get; } =
    [
        Make("enemy_basic_strike", "Basic Strike", "Melee", "Standard opening attack.",
            "enemy_single", 1100, 3400, false, Effect("physical_contact", "damage", 6, .70m)),
        Make("enemy_heavy_tell", "Heavy Tell", "Melee", "A windup that can be interrupted.",
            "enemy_single", 2400, 10000, true, Effect("physical_contact", "damage", 12, 1.35m)),
        Make("enemy_skirmish_dart", "Skirmish Dart", "Ranged", "A quick hit that delays the target's action.",
            "enemy_single", 1750, 8500, true, Effect("physical_contact", "damage", 8, .95m),
            Delay(400)),
        Make("enemy_arcane_burst", "Arcane Burst", "Magic", "Magic damage aimed down a formation line.",
            "enemy_line", 2250, 10500, true, Effect("magical_contact", "damage", 10, 1.05m)),
        Make("enemy_guarded_crash", "Guarded Crash", "Defense", "A physical attack with a brief guard window.",
            "enemy_single", 2100, 11000, true, Effect("physical_contact", "damage", 10, 1.15m),
            Effect("guard_window", "guard", null, .40m, 4000)),
        Make("enemy_support_pulse", "Support Pulse", "Support", "Heal the lowest-health ally.",
            "ally_lowest_health", 2000, 11500, true, Effect("healing", "heal", 10, .55m)),
        Make("enemy_marshal_headsmans_strike", "Headsman's Strike", "Boss", "A heavy strike. Guard, dodge or shield the target.",
            "enemy_single", 3000, 12000, false, Effect("physical_contact", "damage", 12, 1.35m)),
        Make("enemy_marshal_hold_the_line", "Hold the Line", "Boss", "Interrupt the Marshal's order before he raises his shield.",
            "self", 4000, 40000, true, Effect("marshal_hold_the_line_shield", "shielding", null, null)),
        Make("enemy_stunning_gaze", "Stunning Gaze", "Control", "Stops the target from acting for the effect duration.",
            "enemy_single", 1500, 15000, true, Effect("enemy_stun", "control", null, null, 3000)),
        Make("enemy_eruption", "Eruption", "Boss", "Cinderback's raid-wide finisher. Defeat the boss or prepare to absorb the hit.",
            "enemy_all", 6000, 0, false, Effect("world_boss_eruption", "damage", null, null)),
        Make("editor_enemy_claw_rend", "Claw Rend", "Melee", "A heavy, dodgeable claw swipe for beasts.",
            "enemy_single", 1900, 9400, true, Effect("physical_contact", "damage", 9, 1.15m)),
        Make("editor_enemy_boulder_hurl", "Boulder Hurl", "Ranged", "A slow, hard-hitting physical projectile for giants or siege enemies.",
            "enemy_single", 2600, 13000, true, Effect("physical_contact", "damage", 12, 1.25m)),
        Make("editor_enemy_frost_volley", "Frost Volley", "Magic", "An interruptible volley that hits the whole opposing group.",
            "enemy_all", 3600, 19000, true, Effect("magical_contact", "damage", 8, .75m)),
        Make("editor_enemy_web_snare", "Web Snare", "Control", "A web catches one fighter and delays their next action.",
            "enemy_single", 2400, 16000, true, Delay(900)),
        Make("editor_enemy_sturdy_hide", "Sturdy Hide", "Defense", "A brief defensive stance for beasts and other sturdy enemies.",
            "self", 1500, 16000, true, Effect("guard_window", "guard", null, .35m, 5500)),
        Make("editor_enemy_rallying_howl", "Rallying Howl", "Support", "A pack leader restores a small amount of health to nearby allies.",
            "ally_all", 2250, 18000, true, Effect("healing", "heal", 8, .40m))
    ];

    internal static IReadOnlyList<EnemyAbilityPreset> Abilities(ContentSnapshot snapshot)
    {
        var defaults = BuiltIns.ToDictionary(preset => preset.Ability.AbilityKey, StringComparer.OrdinalIgnoreCase);
        var presets = new Dictionary<string, EnemyAbilityPreset>(defaults, StringComparer.OrdinalIgnoreCase);
        foreach (var group in snapshot.Enemies.SelectMany(enemy => enemy.Abilities)
                     .Where(ability => !string.IsNullOrWhiteSpace(ability.AbilityKey))
                     .GroupBy(ability => ability.AbilityKey, StringComparer.OrdinalIgnoreCase))
        {
            var ability = group.OrderByDescending(row => row.Effects.Count).First();
            if (defaults.TryGetValue(group.Key, out var fallback) && ability.Effects.Count == 0)
                continue;
            presets[group.Key] = new(ability, fallback?.Category ?? Category(ability), fallback?.IsNew ?? false);
        }
        return presets.Values.OrderBy(preset => preset.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal static EnemyAbility AddAbility(Enemy enemy, EnemyAbilityPreset preset)
    {
        var existing = enemy.Abilities.FirstOrDefault(ability =>
            string.Equals(ability.AbilityKey, preset.Ability.AbilityKey, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing;

        var ability = ContentFiles.CopyAbility(preset.Ability, "enemy_ability_" + Guid.NewGuid().ToString("N"));
        enemy.Abilities.Add(ability);
        return ability;
    }

    internal static EnemyMechanic AddMechanic(Enemy enemy, EnemyMechanicPreset preset,
        IReadOnlyList<EnemyAbilityPreset> abilities, Enemy? summon)
    {
        var existing = enemy.Mechanics.FirstOrDefault(rule => rule.Name.Equals(preset.Label, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing;
        if (preset.SummonName is not null && (summon is null || summon.Id == enemy.Id))
            throw new ArgumentException("Choose another enemy to summon.", nameof(summon));

        var rule = new EnemyMechanic
        {
            Id = "mechanic_" + Guid.NewGuid().ToString("N"), Name = preset.Label, Trigger = preset.Trigger,
            Threshold = preset.Threshold, Once = true
        };
        if (preset.Announcement is { } announcement)
            rule.Actions.Add(new EnemyAction { Kind = "Announce", TargetKey = announcement });
        if (preset.PhaseName is { } phaseName)
        {
            var phase = enemy.Phases.FirstOrDefault(phase =>
                phase.Name.Equals(phaseName, StringComparison.OrdinalIgnoreCase));
            if (phase is null)
            {
                phase = new EnemyPhase
                {
                    Id = "phase_" + Guid.NewGuid().ToString("N"), Name = phaseName, StartsAtHealthPercent = preset.Threshold
                };
                enemy.Phases.Add(phase);
            }
            rule.Actions.Add(new EnemyAction { Kind = "Enter phase", PhaseId = phase.Id });
        }
        if (preset.AbilityKey is { } key)
        {
            var ability = AddAbility(enemy, abilities.First(value =>
                string.Equals(value.Ability.AbilityKey, key, StringComparison.OrdinalIgnoreCase)));
            rule.Actions.Add(new EnemyAction { Kind = "Cast ability", AbilityId = ability.Id });
        }
        if (preset.SummonName is not null && summon is not null)
            rule.Actions.Add(new EnemyAction
            {
                Kind = "Summon enemy", TargetKey = string.IsNullOrWhiteSpace(summon.CreatureDefinitionId)
                    ? summon.Id : summon.CreatureDefinitionId, Amount = preset.SummonCount
            });
        if (preset.EnrageMultiplier is { } multiplier)
            rule.Actions.Add(new EnemyAction { Kind = "Enrage", Amount = multiplier });

        enemy.Mechanics.Add(rule);
        return rule;
    }

    internal static string SuggestedAbilityCategory(Enemy enemy)
    {
        var species = $"{enemy.SpeciesKey} {enemy.Name}";
        if (new[] { "bear", "wolf", "boar", "cat", "spider", "stalker", "beast" }
            .Any(token => species.Contains(token, StringComparison.OrdinalIgnoreCase)))
            return "Melee";

        return enemy.EncounterArchetypeId.ToLowerInvariant() switch
        {
            "caster" => "Magic",
            "ranged" or "skirmisher" => "Ranged",
            "defender" => "Defense",
            "support" => "Support",
            _ => "Melee"
        };
    }

    private static string Category(EnemyAbility ability)
    {
        string? ServerText(string property) =>
            ability.AdditionalFields?.TryGetValue("server", out var server) == true &&
                server.ValueKind == JsonValueKind.Object && server.TryGetProperty(property, out var value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        var family = ServerText("actionFamily");
        if (family == "mechanic")
            return "Boss";
        if (family == "support" || ability.TargetRule.StartsWith("ally_", StringComparison.Ordinal))
            return "Support";
        if (family == "spell" || ability.Effects.Any(effect => effect.EffectKey.Contains("magical", StringComparison.Ordinal)))
            return "Magic";
        if (ability.Effects.Any(effect => effect.EffectKey == "commitment_delay"))
            return "Control";
        if (ServerText("formationReach") is "any" or "rear" || ability.RangeMeters > 5m)
            return "Ranged";
        if (ability.TargetRule == "self" || ability.Effects.Any(effect => effect.EffectKey is "guard_window" or "shield"))
            return "Defense";
        return "Melee";
    }

    private static EnemyEffect Effect(string key, string kind, decimal? value, decimal? coefficient, int duration = 0) =>
        new()
        {
            EffectKey = key,
            Kind = key switch
            {
                "physical_contact" => "physical_damage",
                "magical_contact" => "magical_damage",
                "guard_window" => "shielding",
                "healing" => "healing",
                _ => kind
            },
            BaseValue = value, Coefficient = coefficient, DurationMilliseconds = duration
        };

    private static EnemyEffect Delay(int milliseconds) => new()
    {
        Kind = "commitment_delay", EffectKey = "commitment_delay",
        AdditionalFields = new() { ["server"] = JsonSerializer.SerializeToElement(new { effectId = "commitment_delay", milliseconds }) }
    };

    private static EnemyAbilityPreset Make(string key, string name, string category, string description, string target,
        int cast, int cooldown, bool interruptible, params EnemyEffect[] effects)
    {
        var canAvoidOrCrit = target != "self" && !target.StartsWith("ally_", StringComparison.Ordinal) && key is not ("enemy_eruption" or "enemy_stunning_gaze");
        var family = category switch
        {
            "Magic" => "spell",
            "Support" => "support",
            "Boss" when key != "enemy_marshal_headsmans_strike" => "mechanic",
            _ => "attack"
        };
        var reach = target == "self" ? "self" : family == "support" ? "ally_any" :
            category is "Ranged" or "Magic" or "Boss" or "Control" ? "any" : "front";
        return new(new EnemyAbility
        {
            Id = key, AbilityKey = key, Name = name, Description = description, TargetRule = target,
            Telegraph = key == "enemy_basic_strike" ? "" : name,
            CommitmentMilliseconds = cast, CooldownMilliseconds = cooldown, CanBeInterrupted = interruptible,
            CanBeDodged = canAvoidOrCrit, CanCritical = canAvoidOrCrit && category != "Control", Effects = new(effects),
            AdditionalFields = new() { ["server"] = JsonSerializer.SerializeToElement(new { actionFamily = family, formationReach = reach }) }
        }, category, key.StartsWith("editor_", StringComparison.Ordinal));
    }
}
