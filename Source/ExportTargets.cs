namespace IRLMMO.GameEditor;

internal static partial class ExportInstructions
{
    private const string Server = "IRLMMO.GameServer";
    private const string Editor = "IRLMMO.GameEditor";
    private const string Client = "IRLMMO.Android";
    private const string Config = "server/IRLMMO.Infrastructure/Data/Configurations/";
    private const string Combat = "server/IRLMMO.Core/Combat/";
    private const string Gameplay = "server/IRLMMO.Core/Gameplay/";
    private const string Session = "server/IRLMMO.Infrastructure/Gameplay/CombatSessionService.SessionStart.cs";

    private static Route TargetFor(RecordChange change, FieldChange field)
    {
        var keys = field.Path.Length == 0 ? [] : field.Path[1..].Split('/');
        var first = keys.ElementAtOrDefault(0);
        var second = keys.ElementAtOrDefault(1);
        var selector = $"id={change.Id}";

        if (first is "server" or "serverMechanics" or "combatRewards")
            return Review("This path is snapshot metadata. Resolve the editable field and its runtime owner before applying changes.");

        return change.Category switch
        {
            "npc" => NpcTarget(),
            "item" => ItemTarget(),
            "quest" => QuestTarget(change, first),
            "story_dialogue" => StoryTarget(),
            "enemy" => EnemyTarget(),
            "class" => ClassTarget(change, first, selector),
            "class_ability" => ClassAbilityTarget(change, first, selector),
            "recipe" or "talent_tree" or "talent_node" or "server_setting" => ProgressionTarget(change, first, keys),
            _ => Review("Resolve the owner of this record type before applying changes.")
        };

        Route NpcTarget()
        {
            if (first is "type" or "mentorKind")
                return new("editor-only", new(Editor, "CatalogueMetadata.cs", first == "type" ? "NpcType" : "NpcMentor",
                        Selector: selector),
                    "Keep this classification in the editor draft.",
                    "Open the NPC catalogue and verify that this NPC appears under the selected classification filter.");

            if (first is "dialogue" or "entryDialogueId")
            {
                var linkedKeys = Property(Property(change.Before ?? change.After, "server"), "dialogueKeys");
                var chapterKey = linkedKeys is { ValueKind: System.Text.Json.JsonValueKind.Array } list && list.GetArrayLength() == 1
                    ? Text(list[0]) : null;
                return DialogueTarget(chapterKey, selector);
            }

            if (first == "quests")
            {
                var beforeIds = LinkedQuestIds(field.Before).ToHashSet(StringComparer.Ordinal);
                var afterIds = LinkedQuestIds(field.After).ToHashSet(StringComparer.Ordinal);
                var affected = beforeIds.Except(afterIds).Concat(afterIds.Except(beforeIds)).Order(StringComparer.Ordinal).ToArray();
                var apply = $"Apply grant or turn-in assignments for NPC {change.Id} using the before and after lists.";
                if (affected.Length == 1)
                    return QuestCatalogue(affected[0], "GrantNpcDefinitionId / TurnInNpcDefinitionId", apply);
                var anchors = affected.Select(id =>
                {
                    var location = QuestExportLocations.Find(id);
                    return location is null ? id : $"{id} at {Gameplay}{location.File} ({location.Symbol})";
                });
                return QuestCatalogue(change.Id, "GrantNpcDefinitionId / TurnInNpcDefinitionId",
                    affected.Length == 0 ? apply : apply + " Affected quests: " + string.Join(", ", anchors) + ".");
            }

            if (first == "placements")
                return new("review", new(Server, Config + "NpcsModelConfiguration.cs", "NpcSpawnEntity",
                        "npc_spawns", $"npc_definition_id={change.Id}"),
                    "Resolve the intended placement rule and world or village scope before changing spawns. The exported placement is a design proposal.",
                    "Check the NPC spawns with the intended scope and coordinates in a test world.");

            if (first == "shop")
            {
                var offer = RowAt(change, keys, Math.Min(2, keys.Length));
                var id = Text(Property(offer, "id"));
                return Data(change, "NpcsModelConfiguration.cs", "NpcMerchantOfferEntity", "npc_merchant_offers",
                    id is null ? $"npc_definition_id={change.Id}, item_definition_id is set" : $"offer_key={id}, npc_definition_id={change.Id}",
                    keys.ElementAtOrDefault(2) switch
                    {
                        "itemId" => "item_definition_id", "price" => "unit_price", "quantity" => "granted_quantity",
                        "currencyType" => "currency_type", "maximumPurchase" => "maximum_purchase_quantity", "enabled" => "is_enabled",
                        "sortOrder" => "sort_order", "availableFrom" => "available_from", "availableUntil" => "available_until", _ => null
                    },
                    apply: "Apply the listed offer edits by offer key, preserving unlisted offers.",
                    verify: "Check the affected item, currency, price and quantity in the NPC's shop.");
            }

            var column = first switch
            {
                "name" => "display_name", "role" => "role", "description" => "description",
                "greeting" => "greeting_text", "enabled" => "is_enabled", "appearance" => "appearance", _ => null
            };
            return column is not null || first is null
                ? Data(change, "NpcsModelConfiguration.cs", "NpcDefinitionEntity", "npc_definitions", selector, column,
                    first == "appearance" ? JsonSubpath(keys, 1) : null,
                    verify: first == "greeting" ? "Interact with this NPC and verify its greeting." : null)
                : Review("Locate the NPC field in the snapshot projection before preparing a patch.");
        }

        Route ItemTarget()
        {
            if (first == "sourceNotes")
                return new("editor-only", new(Editor, "ItemSourcesEditor.cs", "Source notes", Selector: selector),
                    "Retain these acquisition notes in the editor draft and export.", "Open the item's Sources tab.");
            if (first is "actions" or "effects")
                return new("review", new(Client, "app/src/main/java/com/nexusworlds/irlmmo/InventoryModels.kt", "Inventory item contract",
                        Selector: selector),
                    "Resolve the item action or effect in the client and its server validation before adding the behavior.",
                    "In a test client confirm the intended action appears and the server enforces the effect.");
            var column = first switch
            {
                "name" => "name", "description" => "description", "category" => "category", "iconKey" => "icon_key",
                "equipmentSlot" => "equipment_slot_type", "requiredLevel" => "minimum_class_level",
                "maximumStack" => "stack_limit", "stats" => "base_stats", _ => null
            };
            if (column is null && first is not null)
                return Review("Locate the item field in the snapshot projection before preparing a patch.");
            if (first == "stats")
            {
                var kind = Text(Property(RowAt(change, keys, Math.Min(2, keys.Length)), "kind"));
                return Data(change, "InventoryEconomyModelConfiguration.cs", "ItemDefinitionEntity", "item_definitions",
                    selector, column, kind is null ? null : "/" + Escape(kind),
                    apply: "Translate stat rows into base_stats keys and numbers. Preserve keys outside the exported changes.");
            }
            return Data(change, "InventoryEconomyModelConfiguration.cs", "ItemDefinitionEntity", "item_definitions", selector, column,
                verify: first == "iconKey" ? "Verify the key resolves in Android InventoryIconResolver and the item shows the intended icon." : null);
        }

        Route StoryTarget()
        {
            if (Text(Property(change.After ?? change.Before, "trigger")) != "Published chapter")
                return new("review", new(Editor, "StoryPopups.cs", "StoryDialogueEditor", Selector: selector),
                    "Treat this as a story popup authoring change. Confirm the runtime integration for its trigger before deployment.",
                    "Preview the screens and check their order and trigger in a test client.");
            var version = Property(Property(change.Before, "server"), "version");
            var source = $"dialogue_key={change.Id}, status=published" +
                (version is { ValueKind: System.Text.Json.JsonValueKind.Number } number ? $", version={number.GetRawText()}" : "");
            return DialogueTarget(change.Id, source);
        }

        Route DialogueTarget(string? chapterId, string source)
        {
            if (chapterId is null)
                return new("review", new(Server, "server/IRLMMO.Infrastructure/Villages/PlayerVillageStoryService.DialogueContent.cs",
                        "LoadPublishedDialogueAsync", Selector: source),
                    "Identify the intended published chapter or the server rule that generates the dialogue before applying this edit.",
                    "Open the intended conversation and verify its changed lines and replies.");

            var choice = first == "dialogue" && keys.ElementAtOrDefault(2) == "choices";
            var node = first == "dialogue";
            var table = choice ? "npc_dialogue_choices" : node ? "npc_dialogue_nodes" : "npc_dialogue_versions";
            var entity = choice ? "NpcDialogueChoiceEntity" : node ? "NpcDialogueNodeEntity" : "NpcDialogueVersionEntity";
            var nodeId = node ? Text(Property(RowAt(change, keys, Math.Min(2, keys.Length)), "id")) : null;
            var choiceId = choice ? Text(Property(RowAt(change, keys, Math.Min(4, keys.Length)), "id")) : null;
            var column = (choice ? keys.ElementAtOrDefault(4) : node ? keys.ElementAtOrDefault(2) : first) switch
            {
                "text" => "speaker_text", "closeDialogue" => "close_dialogue", "label" => "label",
                "nextNodeId" => "next_node_key", "serverConditions" => "conditions_json", "serverEffects" => "effects_json",
                "entryDialogueId" => "entry_node_key", "eventKey" => "chapter_key", "name" when !node => "working_title", _ => null
            };
            if (source.StartsWith("id=", StringComparison.Ordinal))
                source = $"dialogue_key={chapterId}, status=published";
            if (nodeId is not null)
                source += $", node_key={nodeId}";
            if (choiceId is not null)
                source += $", choice_key={choiceId}";
            return new("server-data", new(Server, Config + "StoryDialogueModelConfiguration.cs", entity, table, source, column),
                "Use the published version as the baseline. Prepare and validate a new dialogue version, preserving unedited entry routes, conditions and effects before publishing.",
                "Select the published chapter in a test world and follow the affected branch, including any alternate entry route.");
        }

        Route EnemyTarget()
        {
            var scaling = Property(Property(change.After ?? change.Before, "stats"), "scaling");
            var key = Text(Property(change.After ?? change.Before, "creatureDefinitionId")) ?? change.Id;
            var creature = $"id={key}";
            var raidKey = Text(Property(change.After ?? change.Before, "encounterKey"))
                ?? Text(Property(scaling, "encounterSource"));
            var raidProfile = raidKey switch
            {
                "cinderback" => "Cinderback", "hollow_marshal" => "HollowMarshal", "angel" => "Angel",
                _ => null
            };

            if (first == "stats" && second == "scaling")
            {
                var setting = keys.ElementAtOrDefault(2);
                var template = Text(Property(scaling, "difficultyTemplate"));
                if (raidProfile is not null && (setting is null or "archetype" or "encounter" or
                    "raidBaseHealth" or "raidHealthPerFighter" or "difficultyTemplate"))
                    return Code(Gameplay + "WorldBossCombatProfiles.cs", $"WorldBossCombatProfiles.{raidProfile}",
                        $"Apply the draft values only to the {raidKey} profile. Use its BaseMultipliers, Balance, BaseHealth or HealthPerFighter; extend only this profile if a stat needs a separate setting. Do not change the generic boss archetype or another raid profile.",
                        "Check the selected boss at two raid sizes and verify every other raid profile retains its current values.", creature);
                if (template is not null && (setting is null or "difficultyTemplate" or "encounter" or
                    "raidBaseHealth" or "raidHealthPerFighter" or "minimumRaidSize" or "minimumRaidLevel"))
                    return new("review", new(Server, Session, "CombatSessionService encounter setup", Selector: creature),
                        $"Review the {template} template and apply its final draft multipliers to this encounter. Confirm the mode and avoid stacking with an existing difficulty multiplier.",
                        "Compare two levels or raid sizes with the draft preview. Verify another creature keeps its existing tuning.");
                if (setting == "archetype" && Text(Property(scaling, "archetypeId")) is { } archetype)
                {
                    if (keys.ElementAtOrDefault(3) == "magicResistance")
                        return Review("Resolve the per-creature resistance override in the combat stat calculation before applying this multiplier.");
                    var member = keys.ElementAtOrDefault(3) switch
                    {
                        "health" => "healthMultiplier", "attackPower" => "physicalPowerMultiplier", "spellPower" => "spellPowerMultiplier",
                        "armor" => "armorMultiplier", "healing" => "healingMultiplier", _ => null
                    };
                    return Data(change, "CombatModelConfiguration.cs", "EnemyArchetypeDefinitionEntity", "enemy_archetype_definitions",
                        $"id={archetype}", "stat_profile", member is null ? null : "/" + member,
                        apply: $"The archetype is shared. For a {key}-only edit, use a dedicated profile or per-creature override before applying the multiplier.",
                        verify: $"Verify {key} uses the intended multiplier in combat and another enemy using {archetype} keeps its original tuning.");
                }

                if (setting is "raidBaseHealth" or "raidHealthPerFighter" or "encounter")
                {
                    var encounter = Text(Property(scaling, "encounterSource"));
                    var authority = "MinorWorldEventCombatTuningPolicy";
                    return Code(Gameplay + authority + ".cs", authority,
                        $"Apply the tuning under the rule for {encounter ?? key}. Check whether the current constant is shared and scope the edit to the selected enemy.",
                        "Check the selected encounter at two levels or roster sizes and verify another encounter retains its stats.", creature);
                }

                return Code(Combat + "CombatStatAuthority.cs", "CombatStatAuthority.BuildEnemy",
                    $"Implement the preview inputs as an override for {key} and pass it through {Session} and server/IRLMMO.Infrastructure/Gameplay/CombatSessionService.EncounterSpawns.cs. " +
                    "For lateGameGrowth use EnemyScaling.PreviewAt in the editor as the reference: 1 + (multiplier - 1) × clamp((level - 1) / 49, 0, 1). Scale primary stat gains from level 1 before deriving combat stats.",
                    "Compare level 1, a mid-level, and level 50 with the editor preview. Verify another creature retains the default curve.", creature);
            }

            if (first == "abilities")
            {
                var ability = RowAt(change, keys, Math.Min(2, keys.Length));
                var id = Text(Property(ability, "abilityKey")) ?? Text(Property(ability, "id"));
                if (raidProfile is not null)
                    return Code(Gameplay + "WorldBossCombatProfiles.cs", $"WorldBossCombatProfiles.{raidProfile}",
                        $"Apply the {id ?? "ability assignment"} change only to {raidKey}. For a shared ability create a unique boss ability definition and assign it in this profile or its dedicated mechanic handler. Preserve other raids and the shared ability definition.",
                        "Test this boss's attacks and verify the other boss encounters use their original abilities.", creature);
                if (id?.StartsWith("editor_enemy_", StringComparison.Ordinal) == true)
                    return new("review", new(Server, Combat + "CombatDefinitionCatalog.cs", "CombatDefinitionCatalog.Abilities",
                            "ability_definitions", $"id={id}"),
                        $"Create the proposed ability definition and wire its targeting, effects and assignment for {key}.",
                        "Test the target, cast, effect values and interrupt behavior in combat.");
                var member = keys.ElementAtOrDefault(2);
                if (id is null || member is null or "abilityKey" or "id")
                    return new("review", new(Server, Config + "CombatModelConfiguration.cs",
                            "EnemyArchetypeDefinitionEntity.FallbackAbilityId / SpecialAbilityId", "enemy_archetype_definitions",
                            $"creature_definitions.{creature} -> encounter_archetype_id"),
                        "Resolve the changed ability assignments and whether they come from the archetype or encounter policy.",
                        "Confirm the edited creature uses the intended abilities in combat.");

                var column = member switch
                {
                    "name" => "display_name", "description" => "description", "targetRule" => "target_rule",
                    "commitmentMilliseconds" => "commitment_milliseconds", "cooldownMilliseconds" => "cooldown_milliseconds",
                    "canBeInterrupted" => "can_be_interrupted", "canBeDodged" => "can_be_dodged", "canCritical" => "can_critical",
                    "effects" => "effects", _ => null
                };
                if (column is null)
                    return Review($"Confirm the runtime implementation of {member} for ability {id} before applying it.");
                return Data(change, "CombatModelConfiguration.cs", "AbilityDefinitionEntity", "ability_definitions",
                    $"id={id}", column, apply: "Check whether the ability is shared or supplied by an encounter policy. Preserve untouched effect entries and translate projected effect fields to the stored contract.",
                    verify: $"Run a combat test for {key} and confirm the changed behavior of {id}.");
            }

            if (first == "worldBossLoot")
            {
                var boss = Text(Property(change.After ?? change.Before, "encounterKey")) ?? key;
                return Code(Gameplay + "WorldBossLootOverrides.json", "WorldBossLootTable.ProfileFor",
                    $"Apply the exported worldBossLoot object under the {boss} key in WorldBossLootOverrides.json.",
                    "Pull a new snapshot and verify the selected boss uses the edited table in a staff test fight.", boss);
            }

            if (first == "loot")
                return Code(Gameplay + "EnemyLootOverrides.json", "EnemyLootProfileCatalog.Profiles",
                    $"Apply the exported loot array under the {key} creature definition key.",
                    "Win a fight and check the drop distribution and any required quest.", creature);

            if (first is "mechanics" or "phases" or "placements" or "experience" or "gold" or "encounterKey")
                return new("review", new(Server, Session, "CombatSessionService encounter setup", Selector: creature),
                    "Resolve the selected creature's encounter or reward policy before applying this draft rule.",
                    "Exercise the affected encounter trigger, spawn, or reward in a test fight.");

            if (first == "stats" && second is not ("level" or "maxHealth" or "minimumEncounterLevel" or "maximumEncounterLevel"))
                return Code(Combat + "CombatStatAuthority.cs", "CombatStatAuthority.BuildEnemy",
                    $"Check how this proposed stat is consumed and implement the change for {key} at the combat calculation entry point.",
                    "Run combat for this creature and verify the requested stat at its intended level.", creature);

            var fieldName = first is "stats" or "movement" ? second : first;
            var mapped = fieldName switch
            {
                "name" => "display_name", "description" => "description", "speciesKey" => "species_key",
                "variantKey" => "variant_key", "factionKey" => "faction_key", "rank" => "rank",
                "defaultDisposition" => "default_disposition", "visualAssetKey" => "visual_asset_key",
                "encounterArchetypeId" => "encounter_archetype_id", "difficultyProfileId" => "difficulty_profile_id",
                "rewardProfileId" => "reward_profile_id", "affixPoolId" => "affix_pool_id",
                "isEnabled" => "is_enabled", "isWorldSpawnEligible" => "is_world_spawn_eligible",
                "level" => "level", "maxHealth" => "max_health",
                "minimumEncounterLevel" => "minimum_encounter_level", "maximumEncounterLevel" => "maximum_encounter_level",
                "detectionRadiusMeters" => "detection_radius_meters", "interactionRadiusMeters" => "interaction_radius_meters",
                "aggroRadiusMeters" => "aggro_radius_meters", "encounterTriggerRadiusMeters" => "encounter_trigger_radius_meters",
                "leashRadiusMeters" => "leash_radius_meters", "pursuitSpeedMetersPerSecond" => "pursuit_speed_meters_per_second",
                "returnSpeedMetersPerSecond" => "return_speed_meters_per_second", "alertSeconds" => "alert_seconds",
                "respawnSeconds" => "respawn_seconds", "spawnWeight" => "spawn_weight", _ => null
            };
            return mapped is not null || first is null
                ? Data(change, "CreaturesModelConfiguration.cs", "CreatureDefinitionEntity", "creature_definitions", creature, mapped)
                : Review($"Resolve the creature field {field.Path} before preparing a patch.");
        }

        Route Review(string apply) => new("review",
            new(Server, "server/IRLMMO.Api/Endpoints/EditorSnapshotProjection.cs", "EditorSnapshotProjection.Build", Selector: selector),
            apply, "Confirm the intended state in a test environment before deployment.");
    }

    private static Route Data(RecordChange change, string config, string entity, string table, string selector, string? column,
        string? jsonPath = null, string? apply = null, string? verify = null)
    {
        apply ??= change.Operation switch
        {
            "add" => "Check the record key is available and prepare a guarded data migration using the after record.",
            "remove" => "Confirm references and choose safe retirement or removal using the before record.",
            _ => "Compare the live value with before, then prepare a guarded data migration for only the listed fields."
        };
        return new("server-data", new(Server, Config + config, entity, table, selector, column, jsonPath), apply,
            verify ?? "Refresh the game editor snapshot and compare the selected record and listed fields with after.");
    }

    private static IEnumerable<string> LinkedQuestIds(System.Text.Json.JsonElement? value)
    {
        if (value is { ValueKind: System.Text.Json.JsonValueKind.Array } array)
            return array.EnumerateArray().Select(row => Text(Property(row, "targetId"))).OfType<string>();
        return Text(value) is { } id ? [id] : [];
    }

    private static string? JsonSubpath(string[] keys, int start) => keys.Length > start ? "/" + string.Join('/', keys.Skip(start)) : null;

    private static Route Code(string file, string symbol, string apply, string verify, string selector) =>
        new("server-code", new(Server, file, symbol, Selector: selector), apply, verify);

    private static Route QuestTarget(RecordChange change, string? field)
    {
        if (field is "relatedClass" or "relatedProfession")
            return new("editor-only", new(Editor, "CatalogueMetadata.cs", "QuestClass / QuestProfession", Selector: change.Id),
                "Keep the catalogue classification in the draft. Use quest conditions or rewards to change game rules.",
                "Verify the record appears under the chosen quest filter.");

        var member = field switch
        {
            "name" => "Title", "description" => "Description", "type" => "Category",
            "offerNpcId" => "GrantNpcDefinitionId", "turnInNpcId" => "TurnInNpcDefinitionId",
            "experience" => "RewardClassExperience", "conditions" => "Grant prerequisites / RequiredItems",
            "cadence" => "Schedule.Cadence", "rotationGroup" => "Schedule.RotationGroup",
            "minimumActiveClassLevel" => "MinimumActiveClassLevel", "mailOverflowRewards" => "MailOverflowRewards",
            "objectives" => "TargetKind / TargetItemDefinitionId / TargetResourceDefinitionId / RequiredCount",
            "rewards" => "ItemRewards / unlock rewards", _ => null
        };
        var directive = field switch
        {
            "cadence" => "Set Schedule to null for Once, or use the Daily or Weekly WorldObjectiveCadence and the chosen rotation group.",
            "rotationGroup" => "Set Schedule.RotationGroup to the shared group ID, using null for an empty group.",
            "flow" or "gold" => "Resolve runtime support for this draft quest field before implementing it.",
            _ => "Update the quest definition using the before value as the guard and the after value as the intended result."
        };
        return QuestCatalogue(change.Id, member, directive);
    }

    private static Route QuestCatalogue(string key, string? member, string apply)
    {
        var location = QuestExportLocations.Find(key);
        return Code(Gameplay + (location?.File ?? "WorldObjectiveCatalog.cs"),
            (location?.Symbol ?? "WorldObjectiveCatalog.StarterDefinitions") + (member is null ? "" : $" / {member}"),
            apply, "Accept, progress, and complete the affected quest in a test world and verify its changed requirement or reward.", $"quest={key}");
    }
}
