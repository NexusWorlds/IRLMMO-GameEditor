using System.Globalization;
using System.Text.Json;

namespace IRLMMO.GameEditor;

internal static partial class ExportInstructions
{
    private sealed record Route(string Scope, ChangeTarget Target, string Apply, string Verify);

    internal static RecordChange Describe(RecordChange change)
    {
        // Create and remove carry their complete payload in the enclosing record.
        var fields = change.Operation == "update"
            ? Changes(change.Before, change.After, "").ToArray()
            : [new FieldChange("", change.Operation, null, null)];

        return change with
        {
            Instructions = fields.GroupBy(field => TargetFor(change, field))
                .Select(group => new ChangeInstruction(group.Key.Scope, group.Key.Target, group.Key.Apply, group.Key.Verify, group.ToArray()))
                .ToArray()
        };
    }

    private static IEnumerable<FieldChange> Changes(JsonElement? before, JsonElement? after, string path)
    {
        if (before is { } oldValue && after is { } newValue)
        {
            if (JsonElement.DeepEquals(oldValue, newValue))
                yield break;

            if (oldValue.ValueKind == JsonValueKind.Object && newValue.ValueKind == JsonValueKind.Object)
            {
                var names = oldValue.EnumerateObject().Select(property => property.Name)
                    .Union(newValue.EnumerateObject().Select(property => property.Name), StringComparer.Ordinal);
                foreach (var name in names)
                {
                    foreach (var child in Changes(Property(oldValue, name), Property(newValue, name), path + "/" + Escape(name)))
                        yield return child;
                }
                yield break;
            }

            if (oldValue.ValueKind == JsonValueKind.Array && newValue.ValueKind == JsonValueKind.Array
                && SameRows(oldValue, newValue))
            {
                for (var i = 0; i < oldValue.GetArrayLength(); i++)
                {
                    foreach (var child in Changes(oldValue[i], newValue[i], path + "/" + i.ToString(CultureInfo.InvariantCulture)))
                        yield return child;
                }
                yield break;
            }
        }

        yield return new(path, before is null ? "add" : after is null ? "remove" : "replace", before, after);
    }

    // Replaced or reordered collections use one array-level edit so an index never selects a different record.
    private static bool SameRows(JsonElement before, JsonElement after)
    {
        if (before.GetArrayLength() != after.GetArrayLength())
            return false;

        foreach (var (oldRow, newRow) in before.EnumerateArray().Zip(after.EnumerateArray()))
        {
            var key = RowKey(oldRow);
            if (key is null || key != RowKey(newRow))
                return false;
        }
        return true;
    }

    private static string? RowKey(JsonElement row) =>
        Text(Property(row, "id")) ?? Text(Property(row, "key")) ?? Text(Property(row, "flowId"))
        ?? Text(Property(row, "targetId")) ?? Text(Property(row, "effectKey"));

    private static string Escape(string token) => token.Replace("~", "~0").Replace("/", "~1");
    private static string Unescape(string token) => token.Replace("~1", "/").Replace("~0", "~");
    private static JsonElement? Property(JsonElement? value, string name) =>
        value is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var property) ? property : null;
    private static string? Text(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text && !string.IsNullOrWhiteSpace(text.GetString()) ? text.GetString() : null;

    private static JsonElement? ReadAt(JsonElement? root, string[] tokens, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var token = Unescape(tokens[i]);
            root = root is { ValueKind: JsonValueKind.Array } array && int.TryParse(token, out var index)
                && index >= 0 && index < array.GetArrayLength() ? array[index] : Property(root, token);
        }
        return root;
    }

    private static JsonElement? RowAt(RecordChange change, string[] tokens, int count) =>
        ReadAt(change.After, tokens, count) ?? ReadAt(change.Before, tokens, count);
}
