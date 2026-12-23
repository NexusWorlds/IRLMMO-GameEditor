namespace IRLMMO.GameEditor;

public static partial class ContentFiles
{
    internal static IEnumerable<string> ValidateEnemy(Enemy enemy, ContentSnapshot snapshot)
    {
        var label = "Enemy " + enemy.Id;
        if (string.IsNullOrWhiteSpace(enemy.Name))
            yield return label + " needs a name.";

        var stats = enemy.Stats;
        if (stats.Level is <= 0 || stats.MinimumEncounterLevel <= 0 || stats.MaximumEncounterLevel < stats.MinimumEncounterLevel)
            yield return label + " needs a valid encounter level range and a positive level when specified.";
        if (stats.MaxHealth is <= 0 || stats.AttackPower is < 0 || stats.SpellPower is < 0 ||
            stats.Armor is < 0 || stats.MagicResistance is < 0 ||
            stats.AttackPowerMultiplier is < 0 || stats.ArmorMultiplier is < 0 ||
            stats.HealthPerAdditionalPlayerPercent is < 0 || stats.DamagePerAdditionalPlayerPercent is < 0)
            yield return label + " needs positive health and non-negative combat stats when specified.";
        if (stats.Scaling is { } scaling && (!scaling.PrimaryAtLevelOne.IsValid || scaling.LateGameGrowth < 1m || !scaling.BaseAtLevelOne.IsValid || !scaling.Archetype.IsValid || !scaling.Encounter.IsValid ||
            (scaling.MinimumRaidSize.HasValue && (scaling.RaidBaseHealth is null or < 0 || scaling.RaidHealthPerFighter is null or < 0))))
            yield return label + " needs non-negative stats, multipliers and raid health, with late-game growth at least 1×.";
        if (stats.Modifiers.Any(modifier => string.IsNullOrWhiteSpace(modifier.Kind)))
            yield return label + " has a modifier without a stat key.";

        var movement = enemy.Movement;
        if (movement.RespawnSeconds < 0 || movement.SpawnWeight < 0 || movement.AlertSeconds < 0 ||
            movement.DetectionRadiusMeters < 0 || movement.InteractionRadiusMeters < 0 ||
            movement.AggroRadiusMeters < 0 || movement.EncounterTriggerRadiusMeters < 0 || movement.LeashRadiusMeters < 0 ||
            movement.PursuitSpeedMetersPerSecond < 0 || movement.ReturnSpeedMetersPerSecond < 0)
            yield return label + " has a negative spawn, movement, or radius value.";

        foreach (var error in ValidatePlacements(enemy.Placements, label))
            yield return error;

        var itemIds = snapshot.Items.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        if (enemy.WorldBossLoot is { } raid)
        {
            if (raid.WeaponChancePercent is < 0 or > 100 || raid.AscendantHumanMinimum < 1 ||
                raid.StandardGold < 0 || raid.AscendantGold < 0 ||
                raid.Distribution is not (EnemyLoot.GroupRoll or EnemyLoot.Everyone))
                yield return label + " has invalid World Boss loot settings.";

            if (raid.BonusRewards is { } bonus && (bonus.Any(row => !itemIds.Contains(row.ItemDefinitionId)
                || row.ChancePercent is < 0 or > 100 || row.MinimumActiveClassLevel is < 1 or > 50
                || row.Distribution is not ("personal" or "raid_roll"))
                || bonus.Select(row => (row.ItemDefinitionId, row.Distribution)).Distinct().Count() != bonus.Count))
                yield return label + " has invalid or duplicate independent raid bonus drops.";

            if (!ValidPool(raid.StandardWeapons, raid.WeaponChancePercent > 0)
                || !ValidPool(raid.AscendantWeapons, raid.WeaponChancePercent > 0)
                || !ValidPool(raid.Pets, raid.WeaponChancePercent < 100))
                yield return label + " needs known, distinct items in every World Boss loot pool that can drop.";
        }

        bool ValidPool(IReadOnlyCollection<string> pool, bool required) =>
            (!required || pool.Count > 0) && pool.All(itemIds.Contains) && pool.Distinct().Count() == pool.Count;

        if (enemy.Experience < 0 || enemy.Gold < 0)
            yield return label + " cannot award negative XP or gold.";
        foreach (var drop in enemy.Loot)
        {
            if (!itemIds.Contains(drop.ItemId))
                yield return label + $" has a drop for an unknown item ({drop.ItemId}).";
            if (drop.ChancePercent is < 0 or > 100 || drop.MinimumQuantity <= 0 || drop.MaximumQuantity < drop.MinimumQuantity)
                yield return label + $" has an invalid drop chance or quantity range ({drop.ItemId}).";
            if (drop.Distribution is not (EnemyLoot.GroupRoll or EnemyLoot.Everyone))
                yield return label + $" needs Group Roll or Everyone for drop distribution ({drop.ItemId}).";
            if (!string.IsNullOrWhiteSpace(drop.RequiredQuestId) && !snapshot.Quests.Any(quest => quest.Id == drop.RequiredQuestId))
                yield return label + $" has a drop referencing an unknown quest ({drop.RequiredQuestId}).";
        }

        foreach (var ability in enemy.Abilities)
        {
            if (string.IsNullOrWhiteSpace(ability.Name) || string.IsNullOrWhiteSpace(ability.TargetRule) ||
                ability.CommitmentMilliseconds < 0 || ability.CooldownMilliseconds < 0 || ability.RangeMeters < 0)
                yield return label + " has an ability with missing text or invalid timing or range.";
            foreach (var effect in ability.Effects)
            {
                if (effect.EffectKey == "enemy_stun" && effect.DurationMilliseconds <= 0)
                    yield return label + " needs a positive stun duration in milliseconds.";
                if (string.IsNullOrWhiteSpace(effect.Kind) || effect.DurationMilliseconds < 0 || effect.TickIntervalMilliseconds < 0 ||
                    effect.TickIntervalMilliseconds > effect.DurationMilliseconds)
                    yield return label + $" has an invalid effect type or timing on {ability.Name}.";
            }
        }

        var abilityIds = enemy.Abilities.Select(ability => ability.Id).ToHashSet(StringComparer.Ordinal);
        var phaseIds = enemy.Phases.Select(phase => phase.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var phase in enemy.Phases)
            if (string.IsNullOrWhiteSpace(phase.Name) || phase.StartsAtHealthPercent is < 0 or > 100)
                yield return label + " has a phase with a missing name or an invalid health percentage.";

        foreach (var rule in enemy.Mechanics)
        {
            var ruleLabel = label + $" rule {rule.Name}";
            if (string.IsNullOrWhiteSpace(rule.Name) || string.IsNullOrWhiteSpace(rule.Trigger) ||
                rule.Threshold < 0 || (rule.Trigger == "Health at or below (%)" && rule.Threshold > 100))
                yield return ruleLabel + " has a missing name, trigger, or out-of-range trigger value.";
            if ((rule.PhaseId.Length > 0 || rule.Trigger == "Phase start") && !phaseIds.Contains(rule.PhaseId))
                yield return ruleLabel + " needs a valid phase.";
            if (rule.Conditions.Any(condition => string.IsNullOrWhiteSpace(condition.Field) ||
                string.IsNullOrWhiteSpace(condition.Comparison) || string.IsNullOrWhiteSpace(condition.Value)))
                yield return ruleLabel + " has an incomplete condition.";
            if (rule.Actions.Count == 0)
                yield return ruleLabel + " needs at least one action.";

            foreach (var action in rule.Actions)
            {
                if (string.IsNullOrWhiteSpace(action.Kind) || action.DurationMilliseconds < 0)
                    yield return ruleLabel + " has an action with a missing type or negative duration.";
                if ((action.AbilityId.Length > 0 || action.Kind == "Cast ability") && !abilityIds.Contains(action.AbilityId))
                    yield return ruleLabel + " references an unknown or missing ability.";
                if ((action.PhaseId.Length > 0 || action.Kind == "Enter phase") && !phaseIds.Contains(action.PhaseId))
                    yield return ruleLabel + " references an unknown or missing phase.";
                if ((action.Kind is "Summon enemy" or "Apply effect" or "Announce") && string.IsNullOrWhiteSpace(action.TargetKey))
                    yield return ruleLabel + $" needs a target or text for {action.Kind}.";
            }
        }
    }

    private static void CheckEnemyRows(Enemy enemy)
    {
        CheckRows(enemy.Stats.Modifiers, enemy.Placements, enemy.Loot);
        CheckIds(enemy.Abilities, ability => ability.Id, "enemy ability");
        CheckIds(enemy.Phases, phase => phase.Id, "enemy phase");
        CheckIds(enemy.Mechanics, mechanic => mechanic.Id, "enemy mechanic");
        foreach (var ability in enemy.Abilities)
            CheckRows(ability.Effects);
        foreach (var mechanic in enemy.Mechanics)
            CheckRows(mechanic.Conditions, mechanic.Actions);
    }
}
