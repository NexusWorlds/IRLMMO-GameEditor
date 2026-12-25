using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Api.Endpoints;

internal static partial class EditorSnapshotProjection
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static byte[] Build(
        IReadOnlyList<NpcDefinitionEntity> npcs, IReadOnlyList<ItemDefinitionEntity> items,
        IReadOnlyList<ItemDefinitionClassEligibilityEntity> eligibility, IReadOnlyList<NpcMerchantOfferEntity> offers,
        IReadOnlyList<NpcDialogueVersionEntity> versions, IReadOnlyList<NpcDialogueNodeEntity> nodes,
        IReadOnlyList<NpcDialogueChoiceEntity> choices, IReadOnlyList<WorldObjectiveDefinition> objectives,
        IReadOnlyList<CreatureDefinitionEntity> enemies, IReadOnlyList<EnemyArchetypeDefinitionEntity> profiles,
        IReadOnlyList<AbilityDefinitionEntity> abilities, IReadOnlyList<CombatEffectDefinitionEntity> effects,
        IReadOnlyList<ClassDefinitionEntity>? classes = null,
        IReadOnlyList<AbilityDefinitionEntity>? classAbilities = null, EditorProgressionSnapshot? progression = null)
    {
        classes ??= [];
        var questDefinitions = objectives.OrderBy(objective => objective.Key, StringComparer.Ordinal).ToArray();
        var byGrantNpc = questDefinitions.ToLookup(quest => quest.GrantNpcDefinitionId);
        var byTurnInNpc = questDefinitions.ToLookup(quest => quest.TurnInNpcDefinitionId);
        var byNpc = versions.ToLookup(version => version.NpcDefinitionId);
        var byVersion = nodes.ToLookup(node => node.DialogueVersionId);
        var byNode = choices.ToLookup(choice => (choice.DialogueVersionId, choice.NodeId));
        var offersByNpc = offers.ToLookup(offer => offer.NpcDefinitionId);
        var byItem = eligibility.ToLookup(entry => entry.ItemDefinitionId, entry => entry.ClassId);

        object[] Dialogue(NpcDialogueVersionEntity version) => byVersion[version.Id].Select(node => new
        {
            id = node.NodeKey,
            text = node.SpeakerText,
            closeDialogue = node.CloseDialogue,
            choices = byNode[(version.Id, node.Id)].Select(choice => new
            {
                id = choice.ChoiceKey,
                choice.Label,
                nextNodeId = choice.NextNodeKey ?? "",
                action = string.IsNullOrEmpty(choice.NextNodeKey) ? "close" : "",
                serverConditions = ParseJson(choice.ConditionsJson),
                serverEffects = ParseJson(choice.EffectsJson)
            }).ToArray()
        }).ToArray();

        var body = new
        {
            schemaVersion = 1,
            source = "IRLMMO GameServer",
            coverage = new[]
            {
                "NPC definitions, item definitions, merchant offers, creature definitions and persisted enemy abilities.",
                "Compiled world objective catalogue and currently published chapter dialogue graphs.",
                "Server-only rules are retained where available. Generated positions, player state and draft dialogue are excluded."
            },
            npcs = npcs.Select(npc =>
            {
                var variants = byNpc[npc.Id].ToArray();
                // A single editor NPC stores one scene. Every published scene is also
                // included in Story Dialogues, with alternate entry points intact.
                var primary = variants.Length == 1 ? variants[0] : null;
                var appearance = ParseJson(npc.AppearanceJson);
                var npcOffers = offersByNpc[npc.Id].ToArray();
                var grants = byGrantNpc[npc.Id].ToArray();
                var mentorKind = grants.Any(quest => !string.IsNullOrEmpty(quest.UnlockClassId)) ? "Class mentor"
                    : grants.Any(quest => !string.IsNullOrEmpty(quest.UnlockProfessionId)) ? "Profession mentor" : null;
                return new
                {
                    npc.Id,
                    name = npc.DisplayName,
                    npc.Role,
                    npc.Description,
                    greeting = npc.GreetingText,
                    enabled = npc.IsEnabled,
                    mentorKind,
                    appearance = Appearance(appearance),
                    entryDialogueId = primary?.EntryNodeKey ?? "",
                    dialogue = primary is null ? [] : Dialogue(primary),
                    quests = grants.Concat(byTurnInNpc[npc.Id]).Select(quest => quest.Key)
                        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(targetId => new { targetId }).ToArray(),
                    shop = npcOffers.Where(IsEditableItemOffer).Select(offer => new
                    {
                        id = offer.OfferKey,
                        itemId = offer.ItemDefinitionId,
                        price = offer.UnitPrice,
                        quantity = offer.GrantedQuantity,
                        maximumPurchase = offer.MaximumPurchaseQuantity,
                        enabled = offer.IsEnabled,
                        offer.CurrencyType,
                        offer.OfferType,
                        offer.SortOrder,
                        offer.AvailableFrom,
                        offer.AvailableUntil
                    }).ToArray(),
                    server = new
                    {
                        npc.MarkerAssetKey, npc.InteractionRadiusMeters, npc.CanTalk, npc.CanInspect, npc.SpawnScope,
                        appearance,
                        dialogueKeys = variants.Select(variant => variant.DialogueKey).ToArray(),
                        otherOffers = npcOffers.Where(offer => !IsEditableItemOffer(offer)).ToArray()
                    }
                };
            }).ToArray(),
            items = items.Select(item => new
            {
                item.Id,
                item.Name,
                item.Description,
                item.IconKey,
                item.Category,
                equipmentSlot = item.EquipmentSlotType ?? "",
                requiredLevel = item.MinimumClassLevel,
                maximumStack = item.StackLimit,
                stats = IntegerRules(ParseJson(item.BaseStats)),
                server = new
                {
                    item.ItemType, item.Rarity, item.BindingRule, item.IsUnique, item.IsTradeable, item.IsEnabled,
                    item.WeaponDamageMin, item.WeaponDamageMax, item.WeaponDamageType, item.WeaponHandedness,
                    item.ProfessionToolCategory, item.ProfessionToolTier, item.VendorPurchaseValue,
                    item.VendorResaleBasisPoints, classEligibility = byItem[item.Id].ToArray(),
                    baseStats = ParseJson(item.BaseStats), avatarOverrides = ParseJson(item.AvatarOverrides),
                weaponCoating = PublishedWorld.Current.WeaponCoatings.TryGetValue(item.Id,out var coating)
                    ? (JsonElement?)coating : null
                }
            }).ToArray(),
            quests = questDefinitions.Select(ProjectQuest).ToArray(),
            storyDialogues = versions.Select(version => new
            {
                id = version.DialogueKey,
                name = string.IsNullOrWhiteSpace(version.WorkingTitle) ? version.DialogueKey : version.WorkingTitle,
                description = "Published server chapter dialogue.",
                trigger = "Published chapter",
                eventKey = version.ChapterKey,
                entryDialogueId = version.EntryNodeKey,
                dialogue = Dialogue(version),
                server = new
                {
                    version.NpcDefinitionId, version.Version, version.ContentHash,
                    version.ExistingVillageEntryNodeKey, version.GuestEntryNodeKey
                }
            }).ToArray(),
            sourceMap = new Dictionary<string, string[]>
            {
                ["class"] = ["ClassDefinitions: live class", "CombatStatAuthority: synced level preview"],
                ["talent_tree"] = ["TalentTreeDefinitions", "Built-in talent catalogues: fallback definitions"],
                ["talent_node"] = ["TalentNodeDefinitions", "Built-in talent catalogues: fallback definitions"],
                ["recipe"] = ["RecipeDefinitions, RecipeIngredientLines and RecipeOutputLines"],
                ["server_setting"] = ["Numeric tuning values with code paths and applicability"],
                ["class_ability"] = ["AbilityDefinitions: live ability rows", "Built-in class ability catalogues: fallback definitions"],
                ["enemy"] = ["CreatureDefinitions: authored level, spawn health, and archetype assignment",
                    "EnemyArchetypeDefinitions.StatProfileJson: healthMultiplier, physicalPowerMultiplier, spellPowerMultiplier, armorMultiplier, healingMultiplier",
                    "server/IRLMMO.Core/Combat/CombatStatAuthority.cs: base combat curve",
                    "server/IRLMMO.Core/Gameplay/MinorWorldEventCombatTuningPolicy.cs: minor event tuning",
                    "server/IRLMMO.Core/Gameplay/WorldBossFightPolicy.cs and HollowMarshalCombatPolicy.cs: raid tuning"]
            },
            classes = ProjectClasses(classes, ProjectTalents(progression)),
            recipes = ProjectRecipes(progression),
            professions = (progression?.Professions ?? []).OrderBy(entry => entry.Id, StringComparer.Ordinal)
                .ToDictionary(entry => entry.Id, entry => entry.Name),
            serverSettings = ProjectServerSettings(),
            rules = ProjectGameplayRules(),
            lookups = ProjectLookups(classes, (classAbilities ?? []).Concat(abilities).ToArray(), enemies, profiles, items, effects, progression),
            serverBuild = RuleServerBuild,
            classAbilities = ProjectClassAbilities(classes, classAbilities ?? []),
            enemyBaseStatsByLevel = EnemyBaseStatsByLevel.Value,
            enemies = ProjectEnemies(enemies, profiles, abilities, effects,
                items.Any(item => item.Id == CombatRewardPolicy.StarterLootItemDefinitionId && item.IsEnabled))
        };
        var bodyBytes = JsonSerializer.SerializeToUtf8Bytes(body, Json);
        using var document = JsonDocument.Parse(bodyBytes);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("revision", "live-" + Convert.ToHexString(SHA256.HashData(bodyBytes)).ToLowerInvariant()[..16]);
            foreach (var property in document.RootElement.EnumerateObject())
                property.WriteTo(writer);
            writer.WriteEndObject();
        }
        return output.ToArray();
    }

    private static object ProjectQuest(WorldObjectiveDefinition quest)
    {
        var conditions = new List<object>();
        if (!string.IsNullOrEmpty(quest.RequiredClassId))
            conditions.Add(Rule("class", quest.RequiredClassId, 1));
        if (!string.IsNullOrEmpty(quest.PrerequisiteClaimedObjectiveKey))
            conditions.Add(Rule("completedQuest", quest.PrerequisiteClaimedObjectiveKey, 1));
        if (quest.GrantClassPrerequisite is { } prerequisite)
            conditions.Add(Rule("classLevel", prerequisite.ClassId, prerequisite.MinimumLevel));
        if (quest.GrantAnyOwnedClassPrerequisite is { } anyClass)
            conditions.Add(Rule("anyClassLevel", "", anyClass.MinimumLevel));
        if (quest.GrantProfessionPrerequisite is { } profession)
            conditions.Add(Rule("professionLevel", profession.ProfessionId, profession.MinimumLevel));
        foreach (var required in quest.RequiredItems ?? [])
            conditions.Add(Rule("hasItem", required.ItemDefinitionId, required.Quantity));

        var rewards = new List<object>();
        foreach (var item in quest.ItemRewards ?? [])
            rewards.Add(Rule("item", item.ItemDefinitionId, item.Quantity));
        foreach (var itemId in quest.StarterClassItemDefinitionIds ?? [])
            rewards.Add(Rule("item", itemId, 1));
        if (!string.IsNullOrEmpty(quest.BasicToolItemDefinitionId))
            rewards.Add(Rule("item", quest.BasicToolItemDefinitionId, 1));
        if (!string.IsNullOrEmpty(quest.UnlockClassId))
            rewards.Add(Rule("unlockClass", quest.UnlockClassId, 1));
        if (!string.IsNullOrEmpty(quest.UnlockProfessionId))
            rewards.Add(Rule("unlockProfession", quest.UnlockProfessionId, 1));
        if (!string.IsNullOrEmpty(quest.GrantClassCompanionId))
            rewards.Add(Rule("unlockCompanion", quest.GrantClassCompanionId, 1));

        var targetIsItem = quest.CountsInventory && !string.IsNullOrEmpty(quest.TargetItemDefinitionId);
        var target = targetIsItem ? quest.TargetItemDefinitionId : quest.TargetResourceDefinitionId;
        return new
        {
            id = quest.Key,
            name = quest.Title,
            quest.Description,
            type = quest.Category,
            relatedClass = quest.UnlockClassId ?? quest.RequiredClassId,
            relatedProfession = quest.UnlockProfessionId ?? quest.GrantProfessionPrerequisite?.ProfessionId,
            offerNpcId = quest.GrantNpcDefinitionId ?? "",
            turnInNpcId = quest.TurnInNpcDefinitionId ?? "",
            experience = quest.RewardClassExperience,
            conditions,
            objectives = new[] { Rule(targetIsItem ? "collectItem" : quest.TargetKind, target, quest.RequiredCount) },
            rewards,
            server = quest
        };
    }

    private static bool IsEditableItemOffer(NpcMerchantOfferEntity offer) =>
        !string.IsNullOrEmpty(offer.ItemDefinitionId) && IRLMMO.Authoring.ShopRules.Supported(offer.NpcDefinitionId,offer.CurrencyType);

    private static object Rule(string kind, string target, int amount) => new { kind, target, amount };

    private static object[] IntegerRules(JsonElement? source) =>
        source is { ValueKind: JsonValueKind.Object } value
            ? value.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.Number &&
                property.Value.TryGetInt32(out _)).OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => Rule(property.Name, "", property.Value.GetInt32())).ToArray() : [];

    private static JsonElement? ParseJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(value);
        }
        catch (JsonException)
        {
            return JsonSerializer.SerializeToElement(value);
        }
    }

    private static decimal? Number(JsonElement? source, string key) =>
        source is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(key, out var number) &&
        number.ValueKind == JsonValueKind.Number && number.TryGetDecimal(out var result) ? result : null;

    private static object Appearance(JsonElement? source)
    {
        // The editor accepts version 2 avatar indices. Preserve the source payload
        // separately, including sprite-based NPC appearance contracts.
        if (source is not { ValueKind: JsonValueKind.Object } value)
            return new { };
        var bounds = new (string Key, int Min, int Max)[]
        {
            ("hairStyle", 0, 29), ("beardStyle", -1, 9), ("eyesStyle", 0, 19),
            ("browStyle", 0, 9), ("mouthStyle", 0, 9), ("eyewearStyle", -1, 29),
            ("topStyle", 0, 59), ("bottomStyle", 0, 59), ("glovesStyle", 0, 39),
            ("bootsStyle", 0, 29), ("helmetStyle", -1, 64), ("backStyle", -1, 44),
            ("gearRightStyle", -1, 65), ("gearLeftStyle", -1, 44)
        };
        var projected = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, min, max) in bounds)
            if (value.TryGetProperty(key, out var entry) && entry.ValueKind == JsonValueKind.Number &&
                entry.TryGetInt32(out var index) && index >= min && index <= max)
                projected[key] = index;
        foreach (var key in new[] { "skinColor", "hairColor", "beardColor", "browColor" })
            if (value.TryGetProperty(key, out var color) && color.ValueKind == JsonValueKind.String &&
                color.GetString() is { Length: 7 } hex && hex[0] == '#' &&
                int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
                projected[key] = hex;
        if (value.TryGetProperty("renderer", out var renderer) && renderer.ValueKind == JsonValueKind.String)
            projected["renderer"] = renderer;
        if (value.TryGetProperty(EquipmentProfiles.Actor,out var effect) && EquipmentProfiles.ValidEffect(effect,false))
            projected[EquipmentProfiles.Actor]=effect.Clone();
        return projected;
    }
}
