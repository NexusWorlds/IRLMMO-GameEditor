using System.Text;

namespace IRLMMO.GameEditor;

internal static partial class ExportInstructions
{
    private static Route ProgressionTarget(RecordChange change, string? field, string[] keys)
    {
        var record = change.Before ?? change.After;
        var selector = $"id={change.Id}";
        if (change.Category == "server_setting")
        {
            var repository = Text(Property(record, "repository")) ?? Server;
            var source = Text(Property(record, "file"));
            var symbol = Text(Property(record, "symbol"));
            if (source is null || symbol is null)
                return new("review", new(Server, "", "Setting owner", Selector: selector),
                    "Resolve the setting’s code owner before applying the change.", "Verify the source of the setting.");
            return new(repository == Client ? "client-code" : "server-code", new(repository, source, symbol, Selector: selector),
                "Compare the value in the indicated code with before. Apply the new value and build the indicated repository.",
                "Verify the gameplay rule at its range or level boundaries.");
        }
        if (change.Category == "recipe")
        {
            const string config = "ProfessionsRecipesModelConfiguration.cs";
            if (field is "ingredients" or "outputs")
            {
                var output = field == "outputs";
                var row = Text(Property(RowAt(change, keys, Math.Min(2, keys.Length)), "id"));
                var selection = row is null ? $"recipe_definition_id={change.Id}" : $"recipe_definition_id={change.Id}, id={row}";
                return Data(change, config, output ? "RecipeOutputLineEntity" : "RecipeIngredientLineEntity",
                    output ? "recipe_output_lines" : "recipe_ingredient_lines", selection, Snake(keys.ElementAtOrDefault(2)),
                    apply: "Apply the before/after recipe lines by stable row ID in a guarded transaction, preserving unlisted rows.");
            }
            var revision = Property(record, "rowVersion")?.GetRawText();
            return Data(change, config, "RecipeDefinitionEntity", "recipe_definitions",
                revision is null || change.Operation == "add" ? selector : $"{selector}, row_version={revision}", Snake(field),
                apply: change.Operation == "add"
                    ? "Create the recipe and its ingredient and output lines together using the after record."
                    : "Compare the recipe row version and before values, then prepare a guarded migration. Advance row_version on update.");
        }
        var tree = change.Category == "talent_tree";
        if (Text(Property(record, "catalogSource")) is { Length: > 0 } catalogue)
            return Code("server/IRLMMO.Core/Progression/" + catalogue + ".cs", catalogue,
                "Apply the listed edits to the built-in talent definition.",
                "Pull the updated content and test the talent in game.", selector);
        return Data(change, "CharacterProgressionModelConfiguration.cs",
            tree ? "TalentTreeDefinitionEntity" : "TalentNodeDefinitionEntity",
            tree ? "talent_tree_definitions" : "talent_node_definitions", selector,
            field == "name" ? "display_name" : Snake(field),
            apply: "Compare before values and prepare a guarded migration. Store rules as JSON values and advance definition_version.");
    }

    private static string? Snake(string? key)
    {
        if (key is null)
            return null;
        var column = new StringBuilder();
        foreach (var character in key)
        {
            if (char.IsUpper(character))
                column.Append('_');
            column.Append(char.ToLowerInvariant(character));
        }
        return column.ToString();
    }
}
