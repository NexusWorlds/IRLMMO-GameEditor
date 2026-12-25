using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.GameEditor;

internal sealed record ContentReconciliation(ContentSnapshot Working, int ConfirmedRecords,
    IReadOnlyList<string> Conflicts);

public static partial class ContentFiles
{
    private readonly record struct ContentValue(bool Exists, JsonNode? Node)
    {
        internal bool Matches(ContentValue other) => Exists == other.Exists && JsonNode.DeepEquals(Node, other.Node);
    }

    internal static ContentReconciliation Reconcile(ContentSnapshot baseline, ContentSnapshot draft, ContentSnapshot server, IRLMMO.Publishing.WorldEdit[]? accepted=null)
    {
        var working = Copy(server);
        var conflicts = new List<string>();
        var confirmed = 0;
        var submitted=accepted is { Length:>0 } ? Compare(baseline,draft)
            .ToLookup(r=>(r.Category,r.Id)) : null;
        MergeRecords("NPC", baseline.Npcs, draft.Npcs, working.Npcs);
        MergeRecords("Item", baseline.Items, draft.Items, working.Items);
        MergeRecords("Quest", baseline.Quests, draft.Quests, working.Quests);
        MergeRecords("Story popup", baseline.StoryDialogues, draft.StoryDialogues, working.StoryDialogues);
        MergeRecords("Enemy", baseline.Enemies, draft.Enemies, working.Enemies);
        MergeRecords("Class", baseline.Classes, draft.Classes, working.Classes);
        MergeRecords("Recipe", baseline.Recipes, draft.Recipes, working.Recipes);
        MergeRecords("Server setting", baseline.ServerSettings, draft.ServerSettings, working.ServerSettings);
        return new(working, confirmed, conflicts);

        void MergeRecords<T>(string category, IEnumerable<T> before, IEnumerable<T> after,
            ObservableCollection<T> destination) where T : ContentRecord
        {
            var original = before.ToDictionary(record => record.Id, StringComparer.Ordinal);
            var proposed = after.ToDictionary(record => record.Id, StringComparer.Ordinal);
            var published = destination.ToDictionary(record => record.Id, StringComparer.Ordinal);
            foreach (var id in original.Keys.Union(proposed.Keys))
            {
                var oldRecord = original.GetValueOrDefault(id);
                var newRecord = proposed.GetValueOrDefault(id);
                if (oldRecord is not null && newRecord is not null && RecordsMatch(oldRecord, newRecord))
                    continue;

                var liveRecord = published.GetValueOrDefault(id);
                var oldNode = new ContentValue(oldRecord is not null, JsonSerializer.SerializeToNode(oldRecord, Json));
                var newNode = new ContentValue(newRecord is not null, JsonSerializer.SerializeToNode(newRecord, Json));
                var liveNode = new ContentValue(liveRecord is not null, JsonSerializer.SerializeToNode(liveRecord, Json));
                if(liveRecord!=null && newRecord!=null && accepted!=null &&
                    accepted.Any(a=>a.Kind==category.ToLowerInvariant() && a.Id==id &&
                        (a.Field is "create" or "definition" or "statSet" || a.Field.StartsWith("addOffer/"))))
                {
                    // Check the complete submitted group again so later draft changes survive refresh.
                    var delta=submitted?[(category.ToLowerInvariant(),id)].FirstOrDefault();
                    if(delta!=null && WorldReview.ReviewWorld(delta,baseline,draft) is { Reason:null } group &&
                        group.Edits.All(edit=>accepted.Any(a=>a.Target==edit.Target && JsonElement.DeepEquals(a.After,edit.After))))
                    {
                        confirmed++;
                        continue;
                    }
                }
                var merge = MergeContent(oldNode, newNode, liveNode);
                if (merge.Conflict)
                {
                    conflicts.Add($"{category} {newRecord?.Name ?? oldRecord?.Name ?? id} ({id})");
                    continue;
                }
                if (merge.Value.Matches(liveNode))
                {
                    confirmed++;
                    continue;
                }
                if (!merge.Value.Exists)
                {
                    destination.Remove(liveRecord!);
                }
                else if (merge.Value.Node.Deserialize<T>(Json) is { } result)
                {
                    if (liveRecord is null)
                        destination.Add(result);
                    else
                        destination[destination.IndexOf(liveRecord)] = result;
                }
            }
        }
    }

    private static (ContentValue Value, bool Conflict) MergeContent(ContentValue original, ContentValue draft, ContentValue server)
    {
        if (draft.Matches(original) || draft.Matches(server))
            return (server, false);
        if (original.Matches(server))
            return (draft, false);
        if (original.Node is JsonArray originalRows && draft.Node is JsonArray draftRows && server.Node is JsonArray liveRows &&
            TryIndexRecords(originalRows, out var originalById) && TryIndexRecords(draftRows, out var draftById) &&
            TryIndexRecords(liveRows, out var liveById))
        {
            var mergedRows = MergeContent(new(true, originalById), new(true, draftById), new(true, liveById));
            return mergedRows.Conflict
                ? (default, true)
                : (new(true, new JsonArray(mergedRows.Value.Node!.AsObject().Select(row => row.Value?.DeepClone()).ToArray())), false);
        }
        if (original.Node is not JsonObject before || draft.Node is not JsonObject after || server.Node is not JsonObject live)
            return (default, true);

        var merged = (JsonObject)live.DeepClone();
        foreach (var key in before.Select(entry => entry.Key).Union(after.Select(entry => entry.Key), StringComparer.Ordinal))
        {
            var beforeValue = ReadProperty(before, key);
            var draftValue = ReadProperty(after, key);
            var liveValue = ReadProperty(live, key);
            var field = MergeContent(beforeValue, draftValue, liveValue);
            if (field.Conflict)
                return (default, true);
            if (!field.Value.Exists)
                merged.Remove(key);
            else
                merged[key] = field.Value.Node?.DeepClone();
        }
        return (new(true, merged), false);
    }

    private static bool TryIndexRecords(JsonArray rows, out JsonObject byId)
    {
        byId = new JsonObject();
        foreach (var row in rows)
        {
            if (row is not JsonObject obj || obj["id"] is not JsonValue key ||
                !key.TryGetValue<string>(out var id) || string.IsNullOrWhiteSpace(id) || byId.ContainsKey(id))
                return false;
            byId.Add(id, obj.DeepClone());
        }
        return true;
    }

    // A property set to JSON null is different from a property missing from the document.
    private static ContentValue ReadProperty(JsonObject record, string key) =>
        new(record.TryGetPropertyValue(key, out var value), value);

    // Synchronisation folds linked map records into the baseline. An existing bundled
    // NPC with no world projection travels with its map on edits as well as on creation.
    internal static bool BundledNpc(ContentRecord? original) =>
        original is Npc { Placements: null or { Count: 0 } } &&
        original.AdditionalFields?.ContainsKey("server") != true;

    internal static (IReadOnlyList<RecordChange> World, int DungeonOnly) WorldChanges(ContentSnapshot baseline, ContentSnapshot working,
        IEnumerable<DungeonDefinition> dungeons)
    {
        var localRecords = DungeonOnlyKeys(working, dungeons);
        var changes = Compare(baseline, working);
        // Local speech is packaged with placements. Keep it out of world catalogue writes.
        static JsonElement? WithoutSpeech(JsonElement? value){
            if(value is not {} row||(!row.TryGetProperty("localRemarks",out _)&&!row.TryGetProperty("speechIntervalSeconds",out _)))return value;
            var obj=JsonNode.Parse(row.GetRawText())!.AsObject();
            obj.Remove("localRemarks");
            obj.Remove("speechIntervalSeconds");
            return JsonSerializer.SerializeToElement(obj);
        }
        var bundled = baseline.Npcs.Where(BundledNpc).Select(n => n.Id).ToHashSet();
        var world = changes.Where(change => !localRecords.Contains((change.Category, change.Id)) ||
            (change.Operation != "add" && !(change.Category == "npc" && bundled.Contains(change.Id))))
            .Select(c=>c.Category=="npc"?c with {Before=WithoutSpeech(c.Before),After=WithoutSpeech(c.After)}:c)
            .Where(c=>c.Category!="npc"||c.Before==null||c.After==null||
                !JsonNode.DeepEquals(JsonNode.Parse(c.Before.Value.GetRawText()),JsonNode.Parse(c.After.Value.GetRawText()))).ToArray();
        return (world, changes.Count - world.Length);
    }

    internal static HashSet<(string Category, string Id)> DungeonOnlyKeys(ContentSnapshot working, IEnumerable<DungeonDefinition> dungeons)
    {
        var maps = dungeons.ToArray();
        var localRecords = maps.SelectMany(dungeon => DungeonFiles.Dependencies(dungeon, working))
            .Where(link => link.Record is Enemy { IsWorldSpawnEligible: false, Placements.Count: 0 } or
                Npc { Placements: null or { Count: 0 } })
            .Select(link => (link.Category, link.Record.Id)).ToHashSet();
        foreach (var quest in maps.SelectMany(dungeon => DungeonFiles.LocalQuests(dungeon, working)))
            localRecords.Add(("quest", quest.Id));
        foreach(var quest in working.Quests.Where(DungeonQuestRules.Uses))localRecords.Add(("quest",quest.Id));
        return localRecords;
    }
}
