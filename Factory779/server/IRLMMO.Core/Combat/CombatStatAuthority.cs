using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Progression;
using static IRLMMO.Core.Combat.CombatPlayerStatTuning;

namespace IRLMMO.Core.Combat;

public sealed record CombatStatBuildRequest(
    string ClassId,
    int ActualLevel,
    int EncounterLevel,
    string? ClassBaseStatsJson,
    string? GrowthAllocationsJson,
    IEnumerable<(string? BaseStatsJson, string? InstanceStatsJson)> EquippedItems,
    string? PassiveStatsJson = null,
    string? TemporaryStatsJson = null,
    IEnumerable<CombatWeaponProfile>? EquippedWeapons = null,
    int? CharacterDevelopmentLevel = null,
    string? TalentRulesJson = null,
    int DungeonSyncLevel = 0);

public static class CombatStatAuthority
{
    private static readonly IReadOnlySet<string> DeprecatedClassBaseKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "defense", "critical_chance", "dodge", "accuracy", "magic_power", "healing_power", "armor", "resistance", "attack_power"
    };

    public static CombatStatSnapshot BuildForEncounterInitiator(CombatStatBuildRequest request)
    {
        if(request.DungeonSyncLevel!=0)return Build(request);
        // A normal encounter locks at the initiator's active class level. Shared
        // development still applies unless the encounter caps that class itself.
        var actualLevel = Math.Max(1, request.ActualLevel);
        if (request.EncounterLevel >= actualLevel)
        {
            var developmentLevel = request.CharacterDevelopmentLevel ?? actualLevel;
            request = request with { EncounterLevel = Math.Max(request.EncounterLevel, developmentLevel) };
        }

        return Build(request);
    }

    public static CombatStatSnapshot Build(CombatStatBuildRequest request)
    {
        var classId = CombatDefinitionCatalog.NormalizeClassId(request.ClassId);
        var actualLevel = Math.Max(1, request.ActualLevel);
        var developmentLevel = Math.Max(actualLevel, Math.Max(1, request.CharacterDevelopmentLevel ?? actualLevel));
        var sync=request.DungeonSyncLevel;
        if(sync is <0 or >50)throw new ArgumentOutOfRangeException(nameof(request.DungeonSyncLevel));
        var primaryStats = sync>0 ? CharacterPrimaryStatPolicy.Build(classId,sync,sync,sync)
            : CharacterPrimaryStatPolicy.Build(classId, actualLevel, developmentLevel, request.EncounterLevel);
        var effectiveLevel = primaryStats.EffectiveClassLevel;
        var mentorSynchronized = primaryStats.MentorSynchronized;

        var classBase = MutableRecognized(CharacterStatCatalog.ParseRecognizedValues(request.ClassBaseStatsJson));
        ClearPrimaryStats(classBase);
        ClearDeprecatedClassBaseStats(classBase);
        Add(classBase, primaryStats.LevelOneStats);

        var levelGrowth = EmptyStats();
        Add(levelGrowth, primaryStats.SharedGrowth);
        Add(levelGrowth, primaryStats.ClassGrowth);

        // Phase 8.3 has no manually allocated stat pool. The historical
        // growth_allocations column remains for schema compatibility only and
        // contributes no combat power.
        var growthAllocation = EmptyStats();

        var equipment = EmptyStats();
        foreach (var item in request.EquippedItems)
        {
            Add(equipment, EverboundEquipmentPolicy.EffectiveBaseStats(item.BaseStatsJson, actualLevel));
            Add(equipment, CharacterStatCatalog.ParseRecognizedValues(item.InstanceStatsJson));
        }

        if (mentorSynchronized)
        {
            var normalization = EquipmentNormalization(actualLevel, effectiveLevel);
            foreach (var key in equipment.Keys.ToList())
            {
                equipment[key] = DecimalRound(equipment[key] * normalization);
            }
        }

        var passive = MutableRecognized(CharacterStatCatalog.ParseRecognizedValues(request.PassiveStatsJson));
        var temporary = MutableRecognized(CharacterStatCatalog.ParseRecognizedValues(request.TemporaryStatsJson));

        if(sync>0){
            ScaleFlatBonuses(equipment,actualLevel,sync);
            ScaleFlatBonuses(passive,actualLevel,sync);
            ScaleFlatBonuses(temporary,actualLevel,sync);
        }
        var baseAndGrowthStats = EmptyStats();
        Add(baseAndGrowthStats, classBase);
        Add(baseAndGrowthStats, levelGrowth);
        Add(baseAndGrowthStats, growthAllocation);
        NormalizeStats(baseAndGrowthStats);

        var withEquipmentStats = Copy(baseAndGrowthStats);
        Add(withEquipmentStats, equipment);
        NormalizeStats(withEquipmentStats);

        var talentScaledStats = ApplyPrimaryStatTalentPercentages(withEquipmentStats, request.TalentRulesJson);

        var withPassiveStats = Copy(talentScaledStats);
        Add(withPassiveStats, passive);
        NormalizeStats(withPassiveStats);
        // Character sheet/passive breakdown should expose the actual dynamic stat
        // delta produced by percentage talents plus any legacy flat passives.
        passive = Difference(withPassiveStats, withEquipmentStats).ToDictionary(
            item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);

        var final = Copy(withPassiveStats);
        Add(final, temporary);
        NormalizeStats(final);

        var baseDerived = BuildPlayerDerived(classId, effectiveLevel, baseAndGrowthStats);
        var withEquipmentDerived = BuildPlayerDerived(classId, effectiveLevel, withEquipmentStats);
        var withPassiveDerived = BuildPlayerDerived(classId, effectiveLevel, withPassiveStats);
        var derived = BuildPlayerDerived(classId, effectiveLevel, final)
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);

        var equipmentNormalization = sync>0 ? BonusRatio(actualLevel,sync) : mentorSynchronized ? EquipmentNormalization(actualLevel, effectiveLevel) : 1m;
        foreach (var item in CombatWeaponDamagePolicy.Aggregate(request.EquippedWeapons, equipmentNormalization))
        {
            derived[item.Key] = item.Value;
        }

        var derivedBreakdown = new CombatDerivedStatBreakdown(
            CombatClassCoefficientCatalog.FormulaVersion,
            Copy(baseDerived),
            Difference(withEquipmentDerived, baseDerived),
            Difference(withPassiveDerived, withEquipmentDerived),
            Difference(derived, withPassiveDerived),
            Copy(derived));

        return new CombatStatSnapshot(
            classId,
            actualLevel,
            effectiveLevel,
            mentorSynchronized,
            classBase,
            levelGrowth,
            growthAllocation,
            equipment,
            passive,
            temporary,
            final,
            derived,
            CombatDefinitionCatalog.FormulaVersion,
            primaryStats,
            derivedBreakdown);
    }

    private static Dictionary<string, decimal> ApplyPrimaryStatTalentPercentages(
        IReadOnlyDictionary<string, decimal> source,
        string? talentRulesJson)
    {
        var result = Copy(source);
        var rules = TalentClassEngineRulePolicy.ParseRecognizedPerRankValues(talentRulesJson);
        Apply("strength", TalentClassEngineRulePolicy.PrimaryStrengthPercentBonus);
        Apply("agility", TalentClassEngineRulePolicy.PrimaryAgilityPercentBonus);
        Apply("stamina", TalentClassEngineRulePolicy.PrimaryStaminaPercentBonus);
        Apply("intelligence", TalentClassEngineRulePolicy.PrimaryIntelligencePercentBonus);
        Apply("spirit", TalentClassEngineRulePolicy.PrimarySpiritPercentBonus);
        NormalizeStats(result);
        return result;

        void Apply(string statKey, string ruleKey)
        {
            if (!rules.TryGetValue(ruleKey, out var percentage) || percentage == 0m) return;
            var baseline = result.TryGetValue(statKey, out var value) ? value : 0m;
            result[statKey] = DecimalRound(Math.Max(0m, baseline * (1m + percentage)));
        }
    }

    /// <summary>
    /// Reprojects only the temporary-stat layer of an already-authored player
    /// snapshot. Base/growth/equipment/passive ownership stays unchanged and
    /// weapon damage remains the existing equipment-authored projection.
    /// </summary>
    public static CombatStatSnapshot ReprojectTemporaryStats(
        CombatStatSnapshot source,
        string? temporaryStatsJson)
    {
        if (string.Equals(source.ClassId, "enemy", StringComparison.OrdinalIgnoreCase))
            return source;

        var temporary = MutableRecognized(CharacterStatCatalog.ParseRecognizedValues(temporaryStatsJson));
        // An authored sync generates both primary levels at the target. Normal mentoring keeps the original class level.
        if(source.PrimaryStatBreakdown is {} p && p.ActualClassLevel!=source.ActualLevel && p.ActualClassLevel==source.EffectiveLevel)
            ScaleFlatBonuses(temporary,source.ActualLevel,source.EffectiveLevel);
        var withoutTemporary = Copy(source.FinalStats);
        foreach (var definition in CharacterStatCatalog.All)
        {
            var existingTemporary = source.Temporary.TryGetValue(definition.Key, out var value) ? value : 0m;
            withoutTemporary[definition.Key] = (withoutTemporary.TryGetValue(definition.Key, out var current) ? current : 0m)
                - existingTemporary;
        }
        NormalizeStats(withoutTemporary);

        var final = Copy(withoutTemporary);
        Add(final, temporary);
        NormalizeStats(final);

        var withoutTemporaryDerived = BuildPlayerDerived(source.ClassId, source.EffectiveLevel, withoutTemporary);
        var derived = BuildPlayerDerived(source.ClassId, source.EffectiveLevel, final)
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
        PreserveWeaponDamage(source.DerivedValues, derived);

        var derivedBreakdown = source.DerivedBreakdown is null
            ? null
            : source.DerivedBreakdown with
            {
                Temporary = Difference(derived, withoutTemporaryDerived),
                Total = Copy(derived)
            };

        return source with
        {
            Temporary = temporary,
            FinalStats = final,
            DerivedValues = derived,
            DerivedBreakdown = derivedBreakdown
        };
    }

    private static void PreserveWeaponDamage(
        IReadOnlyDictionary<string, decimal> source,
        IDictionary<string, decimal> destination)
    {
        foreach (var key in new[]
        {
            CombatWeaponDamagePolicy.PhysicalMinimumKey,
            CombatWeaponDamagePolicy.PhysicalMaximumKey,
            CombatWeaponDamagePolicy.MagicalMinimumKey,
            CombatWeaponDamagePolicy.MagicalMaximumKey
        })
        {
            if (source.TryGetValue(key, out var value)) destination[key] = value;
        }
    }

    public static CombatStatSnapshot BuildEnemy(
        int encounterLevel,
        decimal healthMultiplier = 1m,
        decimal physicalMultiplier = 1m,
        decimal spellMultiplier = 1m,
        decimal armorMultiplier = 1m,
        decimal healingMultiplier = 1m, decimal resistanceMultiplier = 1m)
    {
        var level = Math.Max(1, encounterLevel);
        var final = EmptyStats();
        final["strength"] = 5m + level * 1.55m;
        final["agility"] = 4m + level * 1.25m;
        final["stamina"] = 6m + level * 1.65m;
        final["intelligence"] = 3m + level * 1.15m;
        final["spirit"] = 2m + level * 0.75m;
        final["defense"] = 3m + level * 0.9m;
        final["critical_chance"] = 4m + level * 0.12m;
        final["dodge"] = 3m + level * 0.10m;
        final["accuracy"] = 86m + level * 0.12m;
        final["magic_power"] = level * 1.25m;
        final["healing_power"] = level * 0.7m;
        final["armor"] = (4m + level * 1.7m) * armorMultiplier;
        final["resistance"] = (3m + level * 1.4m) * resistanceMultiplier;
        NormalizeStats(final);

        var derived = BuildEnemyDerived(level, final).ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
        derived["maximum_health"] = DecimalRound(derived["maximum_health"] * healthMultiplier);
        derived["physical_power"] = DecimalRound(derived["physical_power"] * physicalMultiplier);
        derived["spell_power"] = DecimalRound(derived["spell_power"] * spellMultiplier);
        derived["healing_force"] = DecimalRound(derived["healing_force"] * healingMultiplier);

        var empty = EmptyStats();
        return new CombatStatSnapshot(
            "enemy", level, level, false, empty, empty, empty, empty, empty, empty,
            final, derived, CombatDefinitionCatalog.FormulaVersion);
    }

    private static IReadOnlyDictionary<string, decimal> BuildPlayerDerived(
        string classId,
        int level,
        IReadOnlyDictionary<string, decimal> stats)
    {
        decimal S(string key) => stats.TryGetValue(key, out var value) ? Math.Max(0m, value) : 0m;
        var profile = CombatClassCoefficientCatalog.ForClass(classId);
        var strength = S("strength");
        var agility = S("agility");
        var stamina = S("stamina");
        var intelligence = S("intelligence");
        var spirit = S("spirit");

        // These six keys remain readable only as a compatibility bridge for
        // already-issued equipment, passive definitions, and temporary effects.
        // Class definitions and automatic level growth no longer supply them.
        var legacyDefense = S("defense");
        var legacyCritical = S("critical_chance");
        var legacyDodge = S("dodge");
        var legacyAccuracy = S("accuracy");
        var legacyMagicPower = S("magic_power");
        var legacyHealingPower = S("healing_power");
        var armor = S("armor");
        var resistance = S("resistance");

        var maximumHealth = BaseHealth + HealthPerLevel * level + stamina * profile.HealthPerStamina;
        var physicalPower = strength * profile.PhysicalPerStrength + agility * profile.PhysicalPerAgility + S("attack_power");
        var spellPower = intelligence * profile.SpellPerIntelligence + legacyMagicPower;
        var healingForce = spirit * profile.HealingPerSpirit
            + intelligence * profile.HealingPerIntelligence
            + legacyHealingPower;
        var guardStrength = (GuardPerStamina * stamina + GuardPerStrength * strength) * profile.GuardMultiplier
            + legacyDefense;

        var criticalPrimary = S(profile.CriticalPrimaryStatKey);
        var criticalSecondary = S(profile.CriticalSecondaryStatKey);
        var criticalPercentagePoints = profile.BaseCriticalPercentagePoints
            + criticalPrimary / PrimaryCriticalDivisor
            + criticalSecondary / SecondaryCriticalDivisor
            + legacyCritical;
        var dodgePercentagePoints = profile.BaseDodgePercentagePoints + agility / AgilityAvoidanceDivisor + legacyDodge;
        var accuracyPercentagePoints = profile.BaseAccuracyPercentagePoints + agility / AgilityAvoidanceDivisor + legacyAccuracy;

        var physicalDefenseRating = armor + PhysicalDefensePerStamina * stamina + PhysicalDefensePerStrength * strength + legacyDefense;
        var magicalDefenseRating = resistance + MagicalDefensePerStamina * stamina + MagicalDefensePerSpirit * spirit + legacyDefense;
        var mitigationConstant = MitigationBaseDivisor + MitigationDivisorPerLevel * level;
        var physicalMitigation = Cap(Ratio(physicalDefenseRating, mitigationConstant), 0m, MitigationCap);
        var magicalMitigation = Cap(Ratio(magicalDefenseRating, mitigationConstant), 0m, MitigationCap);

        var physicalCommitmentSpeed = Cap(agility * PhysicalSpeedPerAgility + spirit * PhysicalSpeedPerSpirit, 0m, SpeedCap);
        var spellCastSpeed = Cap(intelligence * CastSpeedPerIntelligence + spirit * CastSpeedPerSpirit, 0m, SpeedCap);
        var recoverySpeed = Cap(agility * RecoverySpeedPerAgility + spirit * RecoverySpeedPerSpirit, 0m, SpeedCap);
        var commitmentSpeed = profile.CommitmentMode switch
        {
            "spell" => spellCastSpeed,
            "hybrid" => (physicalCommitmentSpeed + spellCastSpeed) / 2m,
            _ => physicalCommitmentSpeed
        };

        var maximumMana = ManaClassResourcePolicy.UsesMana(classId)
            ? ManaClassResourcePolicy.MaximumMana(intelligence, spirit)
            : 0m;
        var manaRecovery = ManaClassResourcePolicy.UsesMana(classId)
            ? ManaClassResourcePolicy.CombatRecoveryPerSecond(maximumMana)
            : 0m;
        var criticalProtection = Cap(Ratio(guardStrength, CriticalProtectionBaseDivisor + CriticalProtectionDivisorPerLevel * level) * CriticalProtectionRatioMultiplier, 0m, CriticalProtectionCap);
        var attentionModifier = classId switch
        {
            "warrior" => 1.20m + guardStrength / 500m,
            "paladin" => 1.10m + guardStrength / 600m,
            "dark_knight" => 1.25m + guardStrength / 550m,
            "hunter" => 0.90m,
            _ => 1m
        };

        return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["maximum_health"] = DecimalRound(maximumHealth),
            ["physical_power"] = DecimalRound(physicalPower),
            ["spell_power"] = DecimalRound(spellPower),
            ["healing_force"] = DecimalRound(healingForce),
            ["guard_strength"] = DecimalRound(guardStrength),
            ["physical_defense_rating"] = DecimalRound(physicalDefenseRating),
            ["magical_defense_rating"] = DecimalRound(magicalDefenseRating),
            ["maximum_mana"] = DecimalRound(maximumMana),
            ["mana_recovery_per_second"] = DecimalRound(manaRecovery),
            ["critical_probability"] = DecimalRound(Cap(criticalPercentagePoints / 100m, 0m, CriticalChanceCap)),
            ["dodge_probability"] = DecimalRound(Cap(dodgePercentagePoints / 100m, 0m, DodgeChanceCap)),
            ["accuracy_probability"] = DecimalRound(Cap(accuracyPercentagePoints / 100m, AccuracyFloor, AccuracyCap)),
            ["defense_mitigation"] = DecimalRound(Cap(Ratio(legacyDefense, mitigationConstant), 0m, LegacyMitigationCap)),
            ["armor_mitigation"] = DecimalRound(physicalMitigation),
            ["resistance_mitigation"] = DecimalRound(magicalMitigation),
            ["physical_mitigation"] = DecimalRound(physicalMitigation),
            ["magical_mitigation"] = DecimalRound(magicalMitigation),
            ["critical_damage_multiplier"] = CriticalDamageMultiplier,
            ["critical_protection"] = DecimalRound(criticalProtection),
            ["physical_commitment_speed_modifier"] = DecimalRound(physicalCommitmentSpeed),
            ["spell_cast_speed_modifier"] = DecimalRound(spellCastSpeed),
            ["commitment_speed_modifier"] = DecimalRound(commitmentSpeed),
            ["recovery_speed_modifier"] = DecimalRound(recoverySpeed),
            ["attention_modifier"] = DecimalRound(attentionModifier)
        };
    }

    /// <summary>
    /// Enemy formula profile remains explicit and versioned separately. Player
    /// class coefficients must never be silently applied to creature combat.
    /// </summary>
    private static IReadOnlyDictionary<string, decimal> BuildEnemyDerived(
        int level,
        IReadOnlyDictionary<string, decimal> stats)
    {
        decimal S(string key) => stats.TryGetValue(key, out var value) ? value : 0m;
        var strength = S("strength");
        var agility = S("agility");
        var stamina = S("stamina");
        var intelligence = S("intelligence");
        var spirit = S("spirit");
        var defense = S("defense");
        var critical = S("critical_chance");
        var dodge = S("dodge");
        var accuracy = S("accuracy");
        var armor = S("armor");
        var resistance = S("resistance");

        var baseHealth = 72m + level * 12m;
        var physicalPower = strength * 1.55m + agility * 0.60m;
        var spellPower = intelligence * 2.15m + S("magic_power");
        var healingForce = spirit * 1.35m + intelligence * 0.45m + S("healing_power");
        var guardStrength = defense * 1.4m + stamina * 0.7m + strength * 0.25m;
        var criticalProbability = Cap(critical / 100m, 0m, 0.35m);
        var dodgeProbability = Cap(dodge / 100m, 0m, 0.30m);
        var accuracyProbability = Cap(accuracy / 100m, 0.50m, 0.99m);
        var defenseMitigation = Cap(Ratio(defense, 90m + level * 15m) * 0.30m, 0m, 0.25m);
        var armorMitigation = Cap(Ratio(armor, 55m + level * 18m) * 0.60m, 0m, 0.65m);
        var resistanceMitigation = Cap(Ratio(resistance, 55m + level * 18m) * 0.60m, 0m, 0.65m);
        var physicalMitigation = 1m - (1m - defenseMitigation) * (1m - armorMitigation);
        var magicalMitigation = 1m - (1m - defenseMitigation) * (1m - resistanceMitigation);
        var criticalProtection = Cap(Ratio(defense, 90m + level * 15m) * 0.15m, 0m, 0.15m);
        var commitmentSpeedModifier = Cap(Ratio(agility + spirit * 0.4m, 180m + level * 20m) * 0.20m, 0m, 0.20m);
        var recoverySpeedModifier = Cap(Ratio(defense + spirit, 180m + level * 20m) * 0.20m, 0m, 0.20m);

        return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["maximum_health"] = DecimalRound(baseHealth + stamina * 10m),
            ["physical_power"] = DecimalRound(physicalPower),
            ["spell_power"] = DecimalRound(spellPower),
            ["healing_force"] = DecimalRound(healingForce),
            ["guard_strength"] = DecimalRound(guardStrength),
            ["physical_defense_rating"] = DecimalRound(armor + defense),
            ["magical_defense_rating"] = DecimalRound(resistance + defense),
            ["maximum_mana"] = 0m,
            ["mana_recovery_per_second"] = 0m,
            ["critical_probability"] = DecimalRound(criticalProbability),
            ["dodge_probability"] = DecimalRound(dodgeProbability),
            ["accuracy_probability"] = DecimalRound(accuracyProbability),
            ["defense_mitigation"] = DecimalRound(defenseMitigation),
            ["armor_mitigation"] = DecimalRound(armorMitigation),
            ["resistance_mitigation"] = DecimalRound(resistanceMitigation),
            ["physical_mitigation"] = DecimalRound(physicalMitigation),
            ["magical_mitigation"] = DecimalRound(magicalMitigation),
            ["critical_damage_multiplier"] = 2m,
            ["critical_protection"] = DecimalRound(criticalProtection),
            ["physical_commitment_speed_modifier"] = DecimalRound(commitmentSpeedModifier),
            ["spell_cast_speed_modifier"] = DecimalRound(commitmentSpeedModifier),
            ["commitment_speed_modifier"] = DecimalRound(commitmentSpeedModifier),
            ["recovery_speed_modifier"] = DecimalRound(recoverySpeedModifier),
            ["attention_modifier"] = 1m
        };
    }

    // Preserve percentages (including talent/proc chances). A starting budget keeps starter gear from gaining 50x power.
    private static decimal BonusRatio(int source,int target)=>(target+10m)/(source+10m);
    private static void ScaleFlatBonuses(Dictionary<string,decimal> stats,int source,int target){
        if(source==target)return;
        foreach(var stat in CharacterStatCatalog.All)
            if(stat.Format=="number"&&stats.TryGetValue(stat.Key,out var value))
                stats[stat.Key]=DecimalRound(value*BonusRatio(source,target));
    }

    private static decimal EquipmentNormalization(int actualLevel, int effectiveLevel)
    {
        if (actualLevel <= effectiveLevel) return 1m;
        var ratio = (decimal)effectiveLevel / actualLevel;
        return Cap(0.50m + ratio * 0.50m, 0.55m, 1m);
    }

    private static Dictionary<string, decimal> EmptyStats() =>
        CharacterStatCatalog.All.ToDictionary(item => item.Key, _ => 0m, StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, decimal> MutableRecognized(IReadOnlyDictionary<string, decimal> source) =>
        source.ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, decimal> Copy(IReadOnlyDictionary<string, decimal> source) =>
        source.ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);

    private static void ClearPrimaryStats(IDictionary<string, decimal> values)
    {
        foreach (var key in CharacterPrimaryStatPolicy.PrimaryStatKeys)
        {
            if (values.ContainsKey(key)) values[key] = 0m;
        }
    }


    private static void ClearDeprecatedClassBaseStats(IDictionary<string, decimal> values)
    {
        foreach (var key in DeprecatedClassBaseKeys)
        {
            if (values.ContainsKey(key)) values[key] = 0m;
        }
    }

    private static void Add(IDictionary<string, decimal> target, IReadOnlyDictionary<string, decimal> source)
    {
        foreach (var definition in CharacterStatCatalog.All)
        {
            target[definition.Key] = target.TryGetValue(definition.Key, out var current) ? current : 0m;
            if (source.TryGetValue(definition.Key, out var value)) target[definition.Key] += value;
        }
    }

    private static Dictionary<string, decimal> Difference(
        IReadOnlyDictionary<string, decimal> later,
        IReadOnlyDictionary<string, decimal> earlier)
    {
        var keys = later.Keys.Concat(earlier.Keys).Distinct(StringComparer.OrdinalIgnoreCase);
        return keys.ToDictionary(
            key => key,
            key => DecimalRound((later.TryGetValue(key, out var after) ? after : 0m)
                - (earlier.TryGetValue(key, out var before) ? before : 0m)),
            StringComparer.OrdinalIgnoreCase);
    }

    private static void NormalizeStats(IDictionary<string, decimal> values)
    {
        foreach (var key in values.Keys.ToList())
        {
            values[key] = Math.Max(0m, DecimalRound(values[key]));
        }
    }

    private static decimal Ratio(decimal value, decimal constant) => value <= 0m ? 0m : value / (value + constant);
    private static decimal Cap(decimal value, decimal min, decimal max) => Math.Max(min, Math.Min(max, value));
    private static decimal DecimalRound(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
