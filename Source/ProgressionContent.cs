using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace IRLMMO.GameEditor;

public sealed record AbilityValuePreview(int Level, decimal ResourceCost, string ResourceName, string TargetLine,
    string TimingLine, IReadOnlyList<string> EffectLines, IReadOnlyList<string> ConditionalLines, CooldownPreview? Cooldown = null);

public sealed record ClassLevelStats(int Level, Dictionary<string, decimal> Primary, Dictionary<string, decimal> Derived);

public sealed class TalentTree : ContentRecord
{
    public string ClassId { get; init; } = "";
    public string TreeType { get; set; } = "";
    public string Description { get; set; } = "";
    public string IconKey { get; set; } = "";
    public int DisplayOrder { get; set; }
    public string ContentVersion { get; set; } = "";
    public int DefinitionVersion { get; init; }
    public bool IsEnabled { get; set; }
    public string? CatalogSource { get; init; }
    public ObservableCollection<TalentNode> Nodes { get; set; } = [];
}

public sealed class TalentNode : ContentRecord
{
    public string TalentTreeId { get; init; } = "";
    public string Description { get; set; } = "";
    public string IconKey { get; set; } = "";
    public string NodeType { get; set; } = "";
    public int RowIndex { get; set; }
    public int ColumnIndex { get; set; }
    public int DisplayOrder { get; set; }
    public int MaxRank { get; set; } = 1;
    public int MinimumClassLevel { get; set; } = 1;
    public int MinimumTreeRanksSpent { get; set; }
    public string Prerequisites { get; set; } = "[]";
    public string? MutualExclusionGroupKey { get; set; }
    public string PassiveStatsPerRank { get; set; } = "{}";
    public string EffectReferences { get; set; } = "[]";
    public string ClassEngineRules { get; set; } = "{}";
    public string? GrantedAbilityId { get; set; }
    public string ServerEffectSummary { get; set; } = "";
    public string ContentVersion { get; set; } = "";
    public int DefinitionVersion { get; init; }
    public bool IsEnabled { get; set; }
    public string? CatalogSource { get; init; }
}

public sealed class Recipe : ContentRecord
{
    private string professionId = "";
    public string Description { get; set; } = "";
    public string ProfessionId
    {
        get => professionId;
        set { professionId = value; NotifyPropertyChanged(nameof(Profession)); }
    }
    [JsonIgnore] public string Profession => CatalogueMetadata.Humanize(ProfessionId);
    public int RequiredProfessionLevel { get; set; } = 1;
    public string RequiredToolCategory { get; set; } = "";
    public int RequiredToolTier { get; set; } = 1;
    public string ServiceDefinitionKey { get; set; } = "";
    public int MinimumStationTier { get; set; } = 1;
    public int RecipeTier { get; set; } = 1;
    public long BaseProfessionExperience { get; set; } = 10;
    public string LearningSourceType { get; set; } = "starter_objective";
    public string? LearningSourceKey { get; set; }
    public bool IsStarter { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int ContentVersion { get; set; } = 1;
    public long RowVersion { get; init; } = 1;
    public ObservableCollection<RecipeLine> Ingredients { get; init; } = [];
    public ObservableCollection<RecipeLine> Outputs { get; init; } = [];
}

public sealed class RecipeLine : ContentObject
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public int LineNumber { get; set; } = 1;
    public string ItemDefinitionId { get; set; } = "";
    public int QuantityPerCraft { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BindingRuleOverride { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InstanceStats { get; set; }
}

public sealed class ServerSetting : ContentRecord
{
    public string Category { get; init; } = "";
    public string Description { get; init; } = "";
    public decimal Value { get; set; }
    public string Unit { get; init; } = "";
    public decimal Minimum { get; init; }
    public decimal Maximum { get; init; }
    public bool WholeNumber { get; init; }
    public string File { get; init; } = "";
    public string Symbol { get; init; } = "";
    public string Repository { get; init; } = "IRLMMO.GameServer";
}

public static partial class ContentFiles
{
    private static void NormalizeProgression(ContentSnapshot snapshot)
    {
        if (snapshot.ClassAbilities is not { Count: > 0 } legacy)
            return;

        var classes = snapshot.Classes.ToDictionary(entry => entry.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var ability in legacy)
        {
            if (!classes.TryGetValue(ability.ClassId, out var owner))
                throw new InvalidDataException($"Ability {ability.Id} refers to unknown class {ability.ClassId}.");
            if (!owner.Abilities.Any(entry => entry.Id == ability.Id))
                owner.Abilities.Add(ability);
        }
        snapshot.ClassAbilities = null;
    }

    private static void CompareProgression(ContentSnapshot baseline, ContentSnapshot working, List<RecordChange> changes)
    {
        AddChanges("class", Headers(baseline.Classes),
            Headers(working.Classes), changes);
        AddChanges("class_ability", Headers(Abilities(baseline)), Headers(Abilities(working)), changes);
        AddChanges("talent_tree", Headers(Trees(baseline)), Headers(Trees(working)), changes);
        AddChanges("talent_node", Trees(baseline).SelectMany(tree => tree.Nodes),
            Trees(working).SelectMany(tree => tree.Nodes), changes);
        AddChanges("recipe", baseline.Recipes, working.Recipes, changes);
        AddChanges("server_setting", baseline.ServerSettings, working.ServerSettings, changes);

        static IEnumerable<ClassAbility> Abilities(ContentSnapshot snapshot) =>
            snapshot.Classes.SelectMany(entry => entry.Abilities);
        static IEnumerable<TalentTree> Trees(ContentSnapshot snapshot) =>
            snapshot.Classes.SelectMany(entry => entry.TalentTrees);
    }

    internal static string[] HeaderExclusions(ContentRecord row) => row switch
    {
        PlayerClass => ["abilities", "talentTrees", "levelStats"],
        ClassAbility => ["valuePreview"],
        TalentTree => ["nodes"],
        _ => []
    };

    private static IEnumerable<T> Headers<T>(IEnumerable<T> records) where T : ContentRecord
    {
        foreach (var record in records)
        {
            var header = JsonSerializer.SerializeToNode(record, Json)!.AsObject();
            foreach (var key in HeaderExclusions(record))
                header.Remove(key);
            yield return header.Deserialize<T>(Json)!;
        }
    }

    private static IEnumerable<string> ValidateTalent(TalentTree tree)
    {
        if (string.IsNullOrWhiteSpace(tree.Name) || string.IsNullOrWhiteSpace(tree.TreeType))
            yield return $"{tree.Id} needs a name and tree type.";
        foreach (var node in tree.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Name) || string.IsNullOrWhiteSpace(node.NodeType))
                yield return $"{node.Id} needs a name and node type.";
            if (node.MaxRank < 1 || node.MinimumClassLevel < 1 || node.MinimumTreeRanksSpent < 0 ||
                node.RowIndex < 0 || node.ColumnIndex < 0)
                yield return $"{node.Id} has invalid rank, level, or position.";
            if (!HasJsonShape(node.Prerequisites, JsonValueKind.Array) || !HasJsonShape(node.EffectReferences, JsonValueKind.Array) ||
                !HasJsonShape(node.PassiveStatsPerRank, JsonValueKind.Object) || !HasJsonShape(node.ClassEngineRules, JsonValueKind.Object))
                yield return $"{node.Id} has invalid talent JSON.";
        }
    }

    internal static IEnumerable<Npc> EligibleRecipeTrainers(Recipe recipe, ContentSnapshot content)
    {
        if (!content.Lookups.TryGetValue("recipe.trainer", out var set))
            return content.Npcs;
        var ids = set.Options.Where(option => option.Description == recipe.ProfessionId)
            .Select(option => option.Id).ToHashSet(StringComparer.Ordinal);
        return content.Npcs.Where(npc => ids.Contains(npc.Id));
    }

    internal static IEnumerable<string> ValidateRecipeLearningSource(Recipe recipe, Recipe? previous, ContentSnapshot content)
    {
        if (previous is not null && previous.LearningSourceType == recipe.LearningSourceType &&
            previous.LearningSourceKey == recipe.LearningSourceKey)
            yield break;

        var key = recipe.LearningSourceKey;
        if (recipe.LearningSourceType is "starter_objective" or "quest_reward" &&
            !content.Quests.Any(row => row.Id == key))
            yield return "Choose an unlock quest from the quest catalogue.";
        else if (recipe.LearningSourceType == "profession_trainer" && !EligibleRecipeTrainers(recipe, content).Any(row => row.Id == key))
            yield return "Choose a trainer NPC from the NPC catalogue.";
        else if (recipe.LearningSourceType == "recipe_item" && !content.Items.Any(row => row.Id == key))
            yield return "Choose the item that teaches the recipe from the item catalogue.";
    }

    internal static IEnumerable<string> ValidateRecipe(Recipe recipe, ContentSnapshot content)
    {
        if (string.IsNullOrWhiteSpace(recipe.Name) || string.IsNullOrWhiteSpace(recipe.ProfessionId))
            yield return $"{recipe.Id} needs a name and profession.";
        if (content.Professions.Count > 0 && !content.Professions.ContainsKey(recipe.ProfessionId))
            yield return $"{recipe.Id} refers to unknown profession {recipe.ProfessionId}.";
        if (recipe.RequiredProfessionLevel < 1 || recipe.RequiredToolTier < 1 || recipe.MinimumStationTier < 1 ||
            recipe.RecipeTier < 1 || recipe.BaseProfessionExperience < 0 || recipe.ContentVersion < 1)
            yield return $"{recipe.Id} has invalid level, tier, XP, or content version.";
        if (recipe.IsEnabled && recipe.Outputs.Count == 0)
            yield return $"{recipe.Id} needs an output item.";
        foreach (var lines in new[] { recipe.Ingredients, recipe.Outputs })
        {
            if (lines.Select(line => line.LineNumber).Distinct().Count() != lines.Count)
                yield return $"{recipe.Id} has duplicate line numbers within a recipe section.";
            foreach (var line in lines)
            {
                if (!Guid.TryParse(line.Id, out _) || line.LineNumber < 1 || line.QuantityPerCraft < 1 ||
                    !content.Items.Any(item => item.Id == line.ItemDefinitionId))
                    yield return $"{recipe.Id} line {line.LineNumber} needs a valid item and positive quantity.";
                if (line.InstanceStats is { } stats && !HasJsonShape(stats, JsonValueKind.Object))
                    yield return $"{recipe.Id} line {line.LineNumber} needs an instance-stats JSON object.";
            }
        }
    }

    private static IEnumerable<string> ValidateSettings(IEnumerable<ServerSetting> rows)
    {
        var settings = rows.ToDictionary(setting => setting.Id, StringComparer.Ordinal);
        foreach (var error in settings.Values.SelectMany(ValidateSetting))
            yield return error;
        var cutoffs = new[] { "too_easy", "easy", "balanced", "tough" }
            .Select(key => settings.GetValueOrDefault("combat_xp_cutoff_" + key)).OfType<ServerSetting>().ToArray();
        if (cutoffs.Zip(cutoffs.Skip(1)).Any(pair => pair.First.Value >= pair.Second.Value))
            yield return "The four combat XP level cutoffs must be in ascending order.";
        if (settings.TryGetValue("derived_AccuracyFloor", out var floor) &&
            settings.TryGetValue("derived_AccuracyCap", out var cap) && floor.Value > cap.Value)
            yield return "The accuracy floor must be at or below the accuracy cap.";
    }

    internal static IEnumerable<string> ValidateSetting(ServerSetting setting)
    {
        if (setting.Value < setting.Minimum || setting.Value > setting.Maximum ||
            (setting.WholeNumber && decimal.Truncate(setting.Value) != setting.Value))
            yield return $"{setting.Name} must be {(setting.WholeNumber ? "a whole number " : "")}between {setting.Minimum} and {setting.Maximum}.";
    }
}
