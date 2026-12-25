using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IRLMMO.GameEditor;

public static partial class ContentFiles
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true
    };

    public static ContentSnapshot OpenSnapshot(string path) => ReadSnapshotQuestSchedules(CheckSnapshot(Read<ContentSnapshot>(path)));

    internal static ContentSnapshot OpenSnapshot(Stream stream) =>
        ReadSnapshotQuestSchedules(CheckSnapshot(JsonSerializer.Deserialize<ContentSnapshot>(stream, Json)
            ?? throw new InvalidDataException("The server returned an empty snapshot.")));

    private static ContentSnapshot ReadSnapshotQuestSchedules(ContentSnapshot snapshot)
    {
        foreach (var quest in snapshot.Quests)
        {
            if (quest.HasExplicitCadence || quest.AdditionalFields is null
                || !quest.AdditionalFields.TryGetValue("server", out var server) || server.ValueKind != JsonValueKind.Object)
                continue;

            if (server.TryGetProperty("schedule", out var schedule) && schedule.ValueKind == JsonValueKind.Object
                && schedule.TryGetProperty("cadence", out var cadence))
            {
                quest.Cadence = cadence.ToString() switch
                {
                    "0" or "Daily" => "Daily",
                    "1" or "Weekly" => "Weekly",
                    var value => value
                };
                if (schedule.TryGetProperty("rotationGroup", out var group) && group.ValueKind == JsonValueKind.String)
                    quest.RotationGroup = group.GetString();
            }
            if (server.TryGetProperty("minimumActiveClassLevel", out var level)
                && level.ValueKind == JsonValueKind.Number && level.TryGetInt32(out var minimum))
                quest.MinimumActiveClassLevel = minimum;
            if (server.TryGetProperty("mailOverflowRewards", out var mail))
                quest.MailOverflowRewards = mail.ValueKind == JsonValueKind.True;
        }
        NormalizeBrambleReagents(snapshot);
        return snapshot;
    }

    public static EditorDraft OpenDraft(string path)
    {
        var draft = Read<EditorDraft>(path);
        if (draft.FormatVersion != 1)
            throw new InvalidDataException("This draft format is not supported.");

        CheckSnapshot(draft.Baseline);
        CheckSnapshot(draft.Working);
        if (draft.Baseline.Revision != draft.Working.Revision ||
            draft.Baseline.Source != draft.Working.Source)
            throw new InvalidDataException("The draft and its baseline come from different snapshots.");

        if (draft.GraphLayouts is not null && draft.GraphLayouts.Values.Any(layout =>
            layout is null || layout.Values.Any(point => point is null || !double.IsFinite(point.X) ||
                !double.IsFinite(point.Y) || Math.Abs(point.X) > 100000 || Math.Abs(point.Y) > 100000)))
            throw new InvalidDataException("The draft contains an invalid bubble position.");
        if (draft.Storyboard is not null)
            CheckStoryboard(draft.Storyboard);
        NormalizeBrambleReagents(draft.Baseline);
        NormalizeBrambleReagents(draft.Working);
        // Upgrade the original half-second collection preset only. Leave custom durations and doors intact.
        if (draft.Dungeons is { } library)
            foreach (var obj in library.Dungeons.SelectMany(map => map.Objects))
                if (obj.Kind == DungeonObjectKind.Rescue &&
                    obj.InteractionVisual is { Transition: DungeonTransition.Fade, DurationMilliseconds: 500 } fade)
                    fade.DurationMilliseconds = DungeonInteractionVisual.RescueFadeMs;
        return draft;
    }

    private static void NormalizeBrambleReagents(ContentSnapshot snapshot)
    {
        foreach (var quest in snapshot.Quests)
            NormalizeBrambleReagents(quest, snapshot);
    }

    private static void NormalizeBrambleReagents(Quest quest, ContentSnapshot snapshot)
    {
        // Early ritual snapshots used icon keys for these existing items.
        if (quest.Id is not ("bramble.ritual.cinderback" or "bramble.ritual.hollow_marshal")) return;
        foreach (var rule in quest.Conditions.Concat(quest.Objectives))
        {
            if (rule.Kind is not ("hasItem" or "collectItem")) continue;
            var id = (quest.Id, rule.Target) switch
            {
                ("bramble.ritual.cinderback", "inventory.material.ore.chromite") => "chromite_ore",
                ("bramble.ritual.cinderback", "inventory.material.herb.brightroot") => "brightroot",
                ("bramble.ritual.hollow_marshal", "inventory.material.ore.graveiron") => "graveiron_ore",
                ("bramble.ritual.hollow_marshal", "inventory.material.herb.moonleaf") => "moonleaf",
                _ => null
            };
            if (id is not null && snapshot.Items.Any(item => item.Id == id))
                rule.Target = id;
        }
    }

    public static ContentSnapshot Copy(ContentSnapshot snapshot) =>
        JsonSerializer.Deserialize<ContentSnapshot>(JsonSerializer.SerializeToUtf8Bytes(snapshot, Json), Json)!;

    internal static ContentRecord CopyRecord(ContentRecord record) =>
        (ContentRecord)JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(record, record.GetType(), Json),
            record.GetType(), Json)!;

    internal static EnemyAbility CopyAbility(EnemyAbility ability, string id)
    {
        var copy = JsonSerializer.SerializeToNode(ability, Json)!.AsObject();
        copy["id"] = id;
        return copy.Deserialize<EnemyAbility>(Json)!;
    }

    internal static JsonElement SerializeRecord(ContentRecord record) =>
        JsonSerializer.SerializeToElement(record, record.GetType(), Json);

    internal static ContentRecord ReadPendingRecord(PendingRecordDraft pending, ContentSnapshot? snapshot = null)
    {
        var type = (CatalogueKind)pending.Section switch
        {
            CatalogueKind.Npc => typeof(Npc),
            CatalogueKind.Item => typeof(Item),
            CatalogueKind.Quest => typeof(Quest),
            CatalogueKind.StoryDialogue => typeof(StoryDialogue),
            CatalogueKind.Enemy => typeof(Enemy),
            CatalogueKind.PlayerClass => typeof(PlayerClass),
            CatalogueKind.Recipe when pending.Record.TryGetProperty("classId", out _) => typeof(ClassAbility),
            CatalogueKind.Recipe => typeof(Recipe),
            CatalogueKind.ServerSetting => typeof(ServerSetting),
            _ => throw new InvalidDataException("The draft has an unknown pending record type.")
        };
        if (pending.Record.Deserialize(type, Json) is not ContentRecord record || string.IsNullOrWhiteSpace(record.Id))
            throw new InvalidDataException("The draft has an invalid pending record.");
        if (record is Quest quest && snapshot is not null)
            NormalizeBrambleReagents(quest, snapshot);
        return record;
    }

    internal static bool RecordsMatch(ContentRecord first, ContentRecord second) =>
        JsonNode.DeepEquals(JsonSerializer.SerializeToNode(first, first.GetType(), Json),
            JsonSerializer.SerializeToNode(second, second.GetType(), Json));

    internal static bool DialogueMatches(DialogueScript first, DialogueScript second) =>
        first.EntryDialogueId == second.EntryDialogueId &&
        JsonNode.DeepEquals(JsonSerializer.SerializeToNode(first.Dialogue, Json), JsonSerializer.SerializeToNode(second.Dialogue, Json));

    internal static IEnumerable<string> ValidatePlacement(Npc npc) => ValidatePlacements(npc.Placements, "NPC " + npc.Id);

    private static IEnumerable<string> ValidatePlacements(IEnumerable<NpcPlacement>? placements, string label)
    {
        if (placements is null)
            yield break;

        foreach (var placement in placements)
        {
            if (placement.Latitude.HasValue != placement.Longitude.HasValue ||
                placement.Latitude is < -90 or > 90 || placement.Longitude is < -180 or > 180 ||
                !double.IsFinite(placement.Latitude ?? 0) || !double.IsFinite(placement.Longitude ?? 0))
                yield return $"{label} needs both latitude and longitude within GPS bounds.";
            if (placement.LocalX.HasValue != placement.LocalY.HasValue ||
                !double.IsFinite(placement.LocalX ?? 0) || !double.IsFinite(placement.LocalY ?? 0))
                yield return $"{label} needs both local X and Y as finite coordinates.";
            if (placement.Latitude is null && placement.LocalX is null &&
                string.IsNullOrWhiteSpace(placement.Area) && string.IsNullOrWhiteSpace(placement.Anchor) &&
                string.IsNullOrWhiteSpace(placement.Notes))
                yield return $"{label} has a placement without a location or description.";
        }
    }

    internal static IEnumerable<string> ValidateItem(Item item)
    {
        var label = "Item " + item.Id;
        if (string.IsNullOrWhiteSpace(item.Name))
            yield return label + " needs a name.";
        if (item.MaximumStack < 1 || item.RequiredLevel < 1)
            yield return label + " needs a positive stack limit and required level.";

        foreach (var action in item.Actions)
        {
            if (string.IsNullOrWhiteSpace(action.Key))
                yield return label + " has an action with no key.";
            if (string.IsNullOrWhiteSpace(action.Label))
                yield return label + " has an action with no label.";
        }

        foreach (var stat in item.Stats)
        {
            if (string.IsNullOrWhiteSpace(stat.Kind)) yield return label + " stat needs a type.";
            if (stat.Kind is "everbound_max_level" or "everbound_min_level")
                if (stat.Amount is < 1 or > 50)
                    yield return label + " Everbound levels must be whole numbers from 1 to 50.";
        }
        var max = item.Stats.FirstOrDefault(row => row.Kind == "everbound_max_level");
        var min = item.Stats.FirstOrDefault(row => row.Kind == "everbound_min_level");
        if (min is not null && (max is null || min.Amount > max.Amount))
            yield return label + " Everbound minimum level requires a maximum level at least as large.";
        foreach (var effect in item.Effects)
            if (string.IsNullOrWhiteSpace(effect.Kind))
                yield return label + " effect needs a type.";
    }

    public static void SaveDraft(string path, ContentSnapshot baseline, ContentSnapshot working,
        Dictionary<string, Dictionary<string, GraphPosition>>? graphLayouts = null, Storyboard? storyboard = null,
        PendingRecordDraft? pending = null, DungeonProject? dungeons = null, List<IRLMMO.Authoring.Award>? achievements = null) =>
        Write(path, new EditorDraft(1, baseline, working, graphLayouts, storyboard, pending, dungeons, achievements));

    public static void Export(string path, ContentSnapshot baseline, ContentSnapshot working) =>
        Export(path, baseline, working, Compare(baseline, working));

    internal static void Export(string path, ContentSnapshot baseline, ContentSnapshot working, IReadOnlyList<RecordChange> changes)
    {
        var problems = Validate(working);
        if (problems.Count > 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, problems));

        if (changes.Count == 0)
            throw new InvalidDataException("There are no changes to export.");

        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(baseline, Json)));
        Write(path, new ChangeSet(1, baseline.Revision, baseline.Source, baseline.ServerRevision,
            baseline.AndroidRevision, hash, DateTimeOffset.UtcNow.ToString("O"), baseline.SourceMap,
            changes.Select(ExportInstructions.Describe).ToArray()));
    }

    public static List<RecordChange> Compare(ContentSnapshot baseline, ContentSnapshot working)
    {
        List<RecordChange> changes = [];
        AddChanges("npc", baseline.Npcs, working.Npcs, changes);
        AddChanges("item", baseline.Items, working.Items, changes);
        AddChanges("quest", baseline.Quests, working.Quests, changes);
        AddChanges("story_dialogue", baseline.StoryDialogues, working.StoryDialogues, changes);
        AddChanges("enemy", baseline.Enemies, working.Enemies, changes);
        CompareProgression(baseline, working, changes);
        return changes;
    }

    private static void AddChanges<T>(string category, IEnumerable<T> baseline,
        IEnumerable<T> working, List<RecordChange> changes) where T : ContentRecord
    {
        var before = baseline.ToDictionary(record => record.Id, StringComparer.Ordinal);
        var after = working.ToDictionary(record => record.Id, StringComparer.Ordinal);

        foreach (var id in before.Keys.Union(after.Keys).Order(StringComparer.Ordinal))
        {
            var original = before.TryGetValue(id, out var oldRecord)
                ? JsonSerializer.SerializeToElement(oldRecord, Json) : (JsonElement?)null;
            var revised = after.TryGetValue(id, out var newRecord)
                ? JsonSerializer.SerializeToElement(newRecord, Json) : (JsonElement?)null;

            if (original is not null && revised is not null &&
                JsonNode.DeepEquals(JsonNode.Parse(original.Value.GetRawText()), JsonNode.Parse(revised.Value.GetRawText())))
                continue;

            var operation = original is null ? "add" : revised is null ? "remove" : "update";
            changes.Add(new(category, id, operation, original, revised));
        }
    }

    public static List<string> Validate(ContentSnapshot snapshot)
    {
        List<string> problems = [];
        foreach (var record in snapshot.Classes)
            problems.AddRange(ValidateClassRecord(record));
        foreach (var recipe in snapshot.Recipes)
            problems.AddRange(ValidateRecipe(recipe, snapshot));
        problems.AddRange(ValidateSettings(snapshot.ServerSettings));
        var npcIds = snapshot.Npcs.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var itemIds = snapshot.Items.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var questIds = snapshot.Quests.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var offerIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var npc in snapshot.Npcs)
        {
            var label = "NPC " + npc.Id;
            RequireText(npc.Name, label + " needs a name.");
            problems.AddRange(ValidatePlacement(npc));
            CheckDialogue(npc, label);

            foreach (var tint in Appearance.TintFields)
            {
                var value = (string)typeof(Appearance).GetProperty(tint.Property)!.GetValue(npc.Appearance)!;
                if (!HexColor().IsMatch(value))
                    problems.Add(label + " needs a hex colour for " + tint.Label.ToLowerInvariant() + ".");
            }

            var shopItems = new HashSet<string>(StringComparer.Ordinal);
            foreach (var offer in npc.Shop)
            {
                var path = label + " offer " + offer.Id;
                if(!IRLMMO.Authoring.ShopRules.Supported(npc.Id,offer.Tender))problems.Add(path+" uses an unsupported currency.");
                if(offer.Enabled && IRLMMO.Authoring.ShopRules.ReservedPet(offer.ItemId))problems.Add(path+" is exclusive to Pipkin.");
                if (!offerIds.Add(offer.Id))
                    problems.Add(path + " must have a unique offer ID.");
                RequireLink(offer.ItemId, itemIds, path + " item");
                if (!shopItems.Add(offer.ItemId))
                    problems.Add(path + " duplicates another offer for the same item.");
                if (offer.Price <= 0 || offer.Quantity <= 0 || offer.MaximumPurchase <= 0)
                    problems.Add(path + " needs a positive price, quantity, and purchase limit.");
            }

            foreach (var link in npc.Quests)
                RequireLink(link.TargetId, questIds, label + " quest link");
        }

        foreach (var enemy in snapshot.Enemies)
            problems.AddRange(ValidateEnemy(enemy, snapshot));

        foreach (var story in snapshot.StoryDialogues)
        {
            var label = "Story dialogue " + story.Id;
            RequireText(story.Name, label + " needs a name.");
            if (story.Dialogue.Count == 0)
                problems.Add(label + " needs at least one line.");
            if (story.Trigger == "Major event" && string.IsNullOrWhiteSpace(story.EventKey))
                problems.Add(label + " needs an event key.");
            CheckDialogue(story, label);
        }

        foreach (var item in snapshot.Items)
            problems.AddRange(ValidateItem(item));

        foreach (var quest in snapshot.Quests)
        {
            var label = "Quest " + quest.Id;
            RequireText(quest.Name, label + " needs a name.");
            if (!VeilkeeperQuest.IsGuide(quest, quest.OfferNpcId))
                RequireLink(quest.OfferNpcId, npcIds, label + " offer NPC", optional: true);
            if (!VeilkeeperQuest.IsGuide(quest, quest.TurnInNpcId))
                RequireLink(quest.TurnInNpcId, npcIds, label + " turn-in NPC", optional: true);
            if (quest.Experience < 0 || quest.Gold < 0)
                problems.Add(label + " cannot award negative XP or gold.");
            if (quest.Cadence is not ("Once" or "Daily" or "Weekly"))
                problems.Add(label + " must use the Once, Daily, or Weekly schedule.");
            if (!string.IsNullOrWhiteSpace(quest.RotationGroup)
                && (quest.Cadence == "Once" || quest.RotationGroup.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('_' or '-' or '.'))))
                problems.Add(label + " needs a Daily or Weekly schedule and a rotation group ID using letters, digits, dots, dashes, or underscores.");
            if (quest.MinimumActiveClassLevel < 0)
                problems.Add(label + " cannot require a negative active class level.");

            CheckRules(quest.Conditions, label + " condition");
            CheckRules(quest.Objectives, label + " objective");
            CheckRules(quest.Rewards, label + " reward");
            problems.AddRange(QuestFlow.Validate(quest));
            foreach (var rule in quest.Conditions.Concat(quest.Objectives).Concat(quest.Rewards))
            {
                if (rule.Kind is "item" or "hasItem" or "collectItem")
                    RequireLink(rule.Target, itemIds, label + " rule item");
                if (rule.Kind == "completedQuest")
                    RequireLink(rule.Target, questIds, label + " prerequisite quest");
            }
        }

        return problems;

        void CheckDialogue(DialogueScript script, string label)
        {
            var nodes = script.Dialogue.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
            if (script.Dialogue.Count > 0 || script.EntryDialogueId.Length > 0)
                RequireLink(script.EntryDialogueId, nodes, label + " entry dialogue");

            foreach (var node in script.Dialogue)
            {
                RequireText(node.Text, label + " dialogue " + node.Id + " needs text.");
                foreach (var choice in node.Choices)
                {
                    var path = label + " dialogue " + node.Id + " choice " + choice.Id;
                    RequireText(choice.Label, path + " needs a label.");
                    if (choice.Condition.StartsWith(DialogueConditions.ItemPrefix, StringComparison.Ordinal))                     {                         if (!DialogueConditions.TryItem(choice, out var item, out var quantity) || quantity < 1)                             problems.Add(path + " needs a valid item quantity.");                         else RequireLink(item, itemIds, path + " required item");                     }                     if (DialogueConditions.TryFlag(choice, out var flag, out _) && string.IsNullOrWhiteSpace(flag))                         problems.Add(path + " needs a story flag key.");
                    RequireLink(choice.NextNodeId, nodes, path + " target node", optional: true);
                    RequireLink(choice.QuestId, questIds, path + " quest", optional: true);
                    if (choice.NextNodeId.Length == 0 && string.IsNullOrWhiteSpace(choice.Action))
                        problems.Add(path + " needs a target node or action.");
                    if (choice.Action is "offerQuest" or "turnInQuest" && choice.QuestId.Length == 0)
                        problems.Add(path + " needs a quest.");
                }
            }
        }

        void CheckRules(IEnumerable<ContentRule> rules, string label)
        {
            foreach (var rule in rules)
                RequireText(rule.Kind, label + " needs a type.");
        }

        void RequireText(string value, string error)
        {
            if (string.IsNullOrWhiteSpace(value))
                problems.Add(error);
        }

        void RequireLink(string id, HashSet<string> ids, string label, bool optional = false)
        {
            if (!(optional && id.Length == 0) && !ids.Contains(id))
                problems.Add($"{label} points to an unknown ID ({(id.Length == 0 ? "blank" : id)}).");
        }
    }

    private static void CheckStoryboard(Storyboard storyboard)
    {
        CheckIds(storyboard.Beats, beat => beat.Id, "storyboard card");
        CheckRows(storyboard.Links);
        var ids = storyboard.Beats.Select(beat => beat.Id).ToHashSet(StringComparer.Ordinal);
        if (storyboard.Beats.Any(beat => !Enum.IsDefined(beat.Kind)) ||
            storyboard.Links.Any(link => link.From == link.To || !ids.Contains(link.From) || !ids.Contains(link.To)) ||
            storyboard.Links.Count != storyboard.Links.Distinct().Count())
            throw new InvalidDataException("The draft contains an invalid storyboard link or card.");
    }

    private static ContentSnapshot CheckSnapshot(ContentSnapshot snapshot)
    {
        if (snapshot.SchemaVersion != 1 || string.IsNullOrWhiteSpace(snapshot.Revision) ||
            string.IsNullOrWhiteSpace(snapshot.Source))
            throw new InvalidDataException("A version 1 snapshot needs schemaVersion, revision, and source.");

        CheckIds(snapshot.Npcs, entry => entry.Id, "NPC");
        CheckIds(snapshot.Items, entry => entry.Id, "item");
        CheckIds(snapshot.Quests, entry => entry.Id, "quest");
        CheckIds(snapshot.StoryDialogues, entry => entry.Id, "story dialogue");
        CheckIds(snapshot.Enemies, entry => entry.Id, "enemy");
        CheckIds(snapshot.Classes, entry => entry.Id, "class");
        NormalizeProgression(snapshot);
        CheckIds(snapshot.Classes.SelectMany(entry => entry.Abilities), entry => entry.Id, "class ability");
        var trees = snapshot.Classes.SelectMany(entry => entry.TalentTrees).ToArray();
        CheckIds(trees, entry => entry.Id, "talent tree");
        CheckIds(trees.SelectMany(tree => tree.Nodes), entry => entry.Id, "talent node");
        CheckIds(snapshot.Recipes, entry => entry.Id, "recipe");
        CheckIds(snapshot.ServerSettings, entry => entry.Id, "server setting");
        foreach (var enemy in snapshot.Enemies)
            CheckEnemyRows(enemy);
        foreach (var story in snapshot.StoryDialogues)
        {
            CheckIds(story.Dialogue, node => node.Id, "story dialogue node");
            foreach (var node in story.Dialogue)
                CheckIds(node.Choices, choice => choice.Id, "story dialogue choice");
        }
        foreach (var npc in snapshot.Npcs)
        {
            if (npc.Placements is not null)
                CheckRows(npc.Placements);
            CheckIds(npc.Dialogue, node => node.Id, "dialogue node");
            CheckIds(npc.Shop, offer => offer.Id, "shop offer");
            CheckIds(npc.Quests, link => link.TargetId, "NPC quest link", allowBlank: true);
            foreach (var node in npc.Dialogue)
                CheckIds(node.Choices, choice => choice.Id, "dialogue choice");

            foreach (var field in Appearance.StyleFields)
            {
                var value = field.Read(npc.Appearance);
                if (!field.Supports(value))
                    throw new InvalidDataException($"{npc.Id} has an unsupported {field.Label} style index ({value}).");
            }
        }

        foreach (var item in snapshot.Items)
        {
            CheckRows(item.Stats, item.Effects, item.Actions);
        }

        foreach (var quest in snapshot.Quests)
        {
            CheckRows(quest.Conditions, quest.Objectives, quest.Rewards);
            CheckIds(QuestFlow.Steps(quest), step => step.Id, "quest step");
            if (quest.Flow is not null)
                CheckRows(quest.Flow);
        }

        return snapshot;
    }

    private static void CheckRows(params System.Collections.IEnumerable[] collections)
    {
        foreach (var collection in collections)
        foreach (var entry in collection)
            if (entry is null)
                throw new InvalidDataException("Snapshot lists cannot contain null rows.");
    }

    private static void CheckIds<T>(IEnumerable<T> records, Func<T, string> selector,
        string description, bool allowBlank = false)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (record is null)
                throw new InvalidDataException($"The snapshot contains an empty {description} row.");

            var id = selector(record);
            if (allowBlank && id.Length == 0)
                continue;
            if (!SafeId().IsMatch(id) || !set.Add(id))
                throw new InvalidDataException($"Invalid or repeated {description} ID ({id}).");
        }
    }

    [GeneratedRegex(@"^[a-zA-Z0-9_][a-zA-Z0-9_.:-]{0,127}$")]
    private static partial Regex SafeId();

    [GeneratedRegex(@"^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();

    private static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Json) ??
        throw new InvalidDataException("The file contains no content.");

    private static void Write<T>(string path, T payload) =>
        WriteAtomic(path, temporary =>
        {
            using var stream = File.Create(temporary);
            JsonSerializer.Serialize(stream, payload, Json);
        });

    internal static void WriteAtomic(string path, Action<string> write)
    {
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            write(temporaryPath);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
