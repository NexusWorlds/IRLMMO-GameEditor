using System.Text.Json;
using System.Collections.ObjectModel;

namespace IRLMMO.GameEditor;

public sealed class PlayerClass : ContentRecord
{
    public string Description { get; set; } = "";
    public string Role { get; set; } = "";
    public string BaseStats { get; set; } = "{}";
    public ObservableCollection<ClassAbility> Abilities { get; set; } = [];
    public ObservableCollection<TalentTree> TalentTrees { get; set; } = [];
    public string PrimaryGrowthStatOne { get; set; } = "";
    public string PrimaryGrowthStatTwo { get; set; } = "";
    public Dictionary<string, decimal> PrimaryAffinity { get; set; } = [];
    public string CombatCoefficients { get; set; } = "{}";
    public IReadOnlyList<ClassLevelStats> LevelStats { get; init; } = [];
    public bool IsStartingClass { get; set; }
    public bool IsEnabled { get; set; } = true;
}

public sealed class ClassAbility : ContentRecord
{
    public string ClassId { get; init; } = "";
    public string Description { get; set; } = "";
    public string IconKey { get; set; } = "";
    public string AudioKey { get; set; } = "";
    public string AcquisitionSource { get; set; } = "";
    public string Category { get; set; } = "";
    public string ActionFamily { get; set; } = "";
    public string TargetRule { get; set; } = "";
    public string FormationReach { get; set; } = "";
    public int CommitmentMilliseconds { get; set; }
    public int RecoveryMilliseconds { get; set; }
    public int CooldownMilliseconds { get; set; }
    public decimal ResourceCost { get; set; }
    public int UnlockLevel { get; set; } = 1;
    public int MaxRank { get; set; } = 1;
    public bool CanBeInterrupted { get; set; }
    public bool CanBeDodged { get; set; }
    public bool CanCritical { get; set; }
    public bool IsFallback { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int DefinitionVersion { get; init; } = 1;
    public string Effects { get; set; } = "[]";
    public string StatusTags { get; set; } = "[]";
    public string Prerequisites { get; set; } = "[]";
    public string ClassEngineRules { get; set; } = "{}";
    public string MentorRules { get; set; } = "{}";
    public string AnimationKeys { get; set; } = "{}";
    public string AiProfile { get; set; } = "{}";
    public string? CatalogSource { get; init; }
    public AbilityValuePreview? ValuePreview { get; init; }
}

public static partial class ContentFiles
{
    internal static IEnumerable<string> ValidateClassRecord(ContentRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.Name))
            yield return $"{record.Id} needs a name.";

        if (record is PlayerClass playerClass)
        {
            if (string.IsNullOrWhiteSpace(playerClass.Role))
                yield return $"{record.Id} needs a role.";
            if (!HasJsonShape(playerClass.BaseStats, JsonValueKind.Object))
                yield return $"{record.Id} base stats need a JSON object.";
            if (!HasJsonShape(playerClass.CombatCoefficients, JsonValueKind.Object))
                yield return $"{record.Id} combat coefficients need a JSON object.";
            if (playerClass.PrimaryAffinity.Count > 0 &&
                (playerClass.PrimaryAffinity.Values.Sum() != 0m ||
                 !playerClass.PrimaryAffinity.ContainsKey(playerClass.PrimaryGrowthStatOne) ||
                 !playerClass.PrimaryAffinity.ContainsKey(playerClass.PrimaryGrowthStatTwo) ||
                 playerClass.PrimaryGrowthStatOne == playerClass.PrimaryGrowthStatTwo))
                yield return $"{record.Id} needs zero-sum affinity and two different primary growth stats.";
            foreach (var error in playerClass.Abilities.SelectMany(ValidateClassRecord))
                yield return error;
            foreach (var error in playerClass.TalentTrees.SelectMany(ValidateTalent))
                yield return error;
            yield break;
        }

        if (record is not ClassAbility ability)
            yield break;
        if (ability.CommitmentMilliseconds < 0 || ability.RecoveryMilliseconds < 0 ||
            ability.CooldownMilliseconds < 0 || ability.ResourceCost < 0)
            yield return $"{ability.Id} needs non-negative timings and resource cost.";
        if (ability.UnlockLevel < 1 || ability.MaxRank < 1)
            yield return $"{ability.Id} needs a positive unlock level and maximum rank.";
        if (ability.IconKey.Length > 128 || ability.AcquisitionSource.Length > 32)
            yield return $"{ability.Id} limits the icon key to 128 characters and acquisition source to 32.";

        foreach (var (label, value, shape) in JsonFields(ability))
            if (!HasJsonShape(value, shape))
                yield return $"{ability.Id} {label} needs a JSON {shape.ToString().ToLowerInvariant()}.";
    }

    private static IEnumerable<(string Label, string Value, JsonValueKind Shape)> JsonFields(ClassAbility ability)
    {
        yield return ("effects", ability.Effects, JsonValueKind.Array);
        yield return ("status tags", ability.StatusTags, JsonValueKind.Array);
        yield return ("prerequisites", ability.Prerequisites, JsonValueKind.Array);
        yield return ("class engine rules", ability.ClassEngineRules, JsonValueKind.Object);
        yield return ("mentor rules", ability.MentorRules, JsonValueKind.Object);
        yield return ("animation keys", ability.AnimationKeys, JsonValueKind.Object);
        yield return ("AI profile", ability.AiProfile, JsonValueKind.Object);
    }

    private static bool HasJsonShape(string value, JsonValueKind shape)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind == shape;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
