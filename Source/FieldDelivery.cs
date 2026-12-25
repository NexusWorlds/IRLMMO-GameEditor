using System.Text.Json;

namespace IRLMMO.GameEditor;

internal enum DeliveryKind { Server, Packs, Manual }
internal sealed record FieldDelivery(DeliveryKind Kind, string Title, string Steps, bool Blocked = false)
{
    internal static readonly FieldDelivery Discovery = new(DeliveryKind.Manual, "Manual · NPC discoveries",
        "Choose Export for server. Integrate NpcDiscoveries.json into the server project and rebuild.");
    internal static readonly FieldDelivery Layout = new(DeliveryKind.Packs, "Client pack · UI layout",
        "Save the layout JSON. Include the export in Release Centre → Prepare content and check the selected platforms.");
    internal static readonly FieldDelivery Lesson = new(DeliveryKind.Packs, "Client pack · Tutorials",
        "Export Tutorials.json and include it in Prepare content. A course draft stays on this computer.");
    internal static readonly FieldDelivery Dungeon = new(DeliveryKind.Server, "Server · Send to Test",
        "Use Map Editor → Send to Test with the dungeon code. Verify the replacement in Test before publishing.");
    internal static FieldDelivery Awards(ContentSnapshot snapshot) => new(DeliveryKind.Server, "Server · Achievement catalogue",
        (snapshot.AdditionalFields?.ContainsKey("worldAwards") == true ? "" : "Refresh the live snapshot first. ") +
        "Select the complete catalogue in Publish world. Check unlocks and rewards before confirming.");
    internal static FieldDelivery Manual(string why) => new(DeliveryKind.Manual, "Manual · Individual exports", why);
    internal FieldDelivery WithArtNote(string property) =>
        property is "MarkerAssetKey" or "AudioKey" or "IconKey" or "Icon" or "VisualAssetKey" or "SpriteKey" or "AssetKey"
            ? this with { Steps = Steps + " This field selects an asset key. Ship new or replacement files separately in a client pack." }
            : this;
}

// One review per visible record, shared by all of its editors and grid cells.
internal sealed class RecordDelivery
{
    private readonly HashSet<string> direct = new(StringComparer.Ordinal);
    private readonly FieldDelivery? wholeRecord;
    private readonly bool live;
    private readonly bool creation;
    private readonly bool authored;
    private readonly bool structures;
    private readonly string category;
    private readonly bool expanded;
    private readonly ContentRecord current;

    internal RecordDelivery(ContentSnapshot snapshot, ContentRecord edit, Func<string, bool> dungeonOnly)
    {
        current = edit;
        expanded = WorldReview.Expanded(snapshot);
        live = snapshot.Source == "IRLMMO GameServer" && snapshot.AdditionalFields?.ContainsKey("worldRelease") == true;
        (string, IEnumerable<ContentRecord>) group = edit switch
        {
            Npc => ("npc", snapshot.Npcs),
            StoryDialogue => ("story_dialogue", snapshot.StoryDialogues),
            Quest => ("quest", snapshot.Quests),
            Item => ("item", snapshot.Items),
            Enemy => ("enemy", snapshot.Enemies),
            Recipe => ("recipe", snapshot.Recipes),
            ServerSetting => ("server_setting", snapshot.ServerSettings),
            PlayerClass => ("class", snapshot.Classes),
            ClassAbility => ("class_ability", snapshot.Classes.SelectMany(c => c.Abilities)),
            TalentTree => ("talent_tree", snapshot.Classes.SelectMany(c => c.TalentTrees)),
            TalentNode => ("talent_node", snapshot.Classes.SelectMany(c => c.TalentTrees).SelectMany(t => t.Nodes)),
            _ => ("", Array.Empty<ContentRecord>())
        };
        var (kind, records) = group;
        category=kind;
        if(edit is Quest { Festival:not null }){
            wholeRecord=new(DeliveryKind.Server,"Server · Seasonal settings","Save the quest and sync Frostlight settings. Send Village map changes for the idol quest journal.");
            return;
        }
        structures=WorldReview.CanCreate(snapshot);
        var original = records.FirstOrDefault(r => r.Id == edit.Id);
        if ((original == null && edit is Quest q && DungeonQuestRules.Uses(q)) ||
            ((original == null || ContentFiles.BundledNpc(original)) && edit is (Npc or Enemy or Quest) && dungeonOnly(kind)))
        {
            wholeRecord = FieldDelivery.Dungeon;
            return;
        }
        creation=structures && original==null && edit is Npc or Quest or Item or Enemy;
        authored=structures && edit is Quest && WorldReview.Listed(snapshot,"authoredQuestIds",edit.Id);
        if(edit is Item or Npc && WorldReview.EffectIssue(kind,original==null?null:Serialize(original),Serialize(edit),snapshot) is {} effectIssue)
        {
            wholeRecord=FieldDelivery.Manual(effectIssue);
            return;
        }
        if(edit is Item && WorldReview.VisualIssue(original==null?null:Serialize(original),Serialize(edit),snapshot) is {} visualIssue)
        {
            wholeRecord=FieldDelivery.Manual(visualIssue);
            return;
        }
        if(creation || authored)
        {
            if(WorldReview.UnsupportedPart(kind,Serialize(edit)) is {} reasonPart)
                wholeRecord=FieldDelivery.Manual("Use Individual exports for "+reasonPart+".");
            return;
        }
        var change = new RecordChange(kind, edit.Id, original == null ? "add" : "update",
            original == null ? null : Serialize(original), Serialize(edit));
        if (WorldReview.ReviewRecord(change, direct, expanded,structures)?.Reason is {} reason)
            wholeRecord = FieldDelivery.Manual(reason);
    }

    private static JsonElement Serialize(ContentRecord row)
    {
        // CompareProgression publishes these children as independent records.
        var fields = ContentFiles.HeaderExclusions(row);
        if (fields.Length == 0)
            return JsonSerializer.SerializeToElement(row, row.GetType(), WorldReview.Json);
        var node = JsonSerializer.SerializeToNode(row, row.GetType(), WorldReview.Json)!.AsObject();
        foreach (var field in fields) node.Remove(field);
        return JsonSerializer.SerializeToElement(node);
    }

    internal FieldDelivery For(object context, string property)
    {
        string field = string.Join("/", property.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
        if(context is ShopOffer && IRLMMO.Authoring.ShopRules.Seasonal(current.Id))
            return new(DeliveryKind.Server,"Server · Seasonal settings","Save this NPC and sync Frostlight settings.");
        if(context is ShopOffer && field=="tender")field="currencyType";
        var path = PathFor(context, field);
        if((wholeRecord==null || creation || authored) && structures && path!=null)
        {
            bool supports=creation && IRLMMO.Publishing.WorldFields.Supported(category,current.Id,path,true) ||
                creation && current is Item && field is "itemType" or "weaponDamageMin" or "weaponDamageMax" or "weaponDamageType" or "weaponHandedness" ||
                current is Npc && context is ShopOffer && path.StartsWith("shop/") ||
                current is Item && path.StartsWith("stats/") && field is "kind" or "amount";
            if((creation || authored) && current is Quest)
                supports=context is ContentRule rule ? rule.Kind is "collectItem" or "inventory_items" or "defeatEnemy" or "combat_victory" or
                    "resource_definition" or "crafting_recipe" or "class" or "classLevel" or "anyClassLevel" or "professionLevel" or "hasItem" or "completedQuest" or "item" :
                    field is "name" or "description" or "type" or "relatedClass" or "relatedProfession" or "offerNpcId" or "turnInNpcId" or
                        "minimumActiveClassLevel" or "cadence" or "rotationGroup" or "experience" or "mailOverflowRewards";
            if(supports && wholeRecord!=null)return new FieldDelivery(DeliveryKind.Server,"Server field · record blocked",
                "Other edits block this record. "+wholeRecord.Steps,true).WithArtNote(property);
            if(supports)return new FieldDelivery(DeliveryKind.Server,"Server · Publish world",
                "Save and select the complete record with any linked new records. Server preview checks IDs and requirements. Use existing packed artwork.").WithArtNote(property);
        }
        if (wholeRecord != null)
        {
            if (path != null && direct.Contains(path))
                return new FieldDelivery(DeliveryKind.Server,"Server field · record blocked",
                    "This field supports Publish world. Revert the manual changes first or export the whole record. " + wholeRecord.Steps,true).WithArtNote(property);
            return wholeRecord.WithArtNote(property);
        }
        if (path != null && direct.Contains(path))
            return new FieldDelivery(DeliveryKind.Server, "Server · Publish world",
                (live ? "" : "Refresh the live snapshot first. ") +
                "Save the record, then review this change in Release Centre → Publish world. " +
                (path == "loot" ? "The full loot table is sent together." : "Keep unsupported edits out of this record to publish directly."))
                .WithArtNote(property);
        if(current is Quest q && q.Id==VeilkeeperQuest.QuestId && property is "OfferNpcId" or "TurnInNpcId")
            return FieldDelivery.Manual("This quest uses the special ghost guide. Reassigning the guide needs a change to the quest logic.");
        if(current is Quest && path=="objectives/0/amount")
            return FieldDelivery.Manual("Only simple single counts publish directly. For ingredient totals, change the quantities under Requirements.");
        if(!expanded && path != null && current is Quest or Enemy or Item or Npc &&
            IRLMMO.Publishing.WorldFields.Supported(current is Quest ? "quest" : current is Enemy ? "enemy" : current is Item ? "item" : "npc",current.Id,path,true))
            return new FieldDelivery(DeliveryKind.Manual,"Server update · R3","Install World Publishing R3 once and refresh the server snapshot. The current snapshot does not support direct publishing of this field.");
        return FieldDelivery.Manual("Publish world does not support this change. Use Individual exports to review the server data or logic that must change. Editing this field keeps the record together.").WithArtNote(property);
    }

    private string? PathFor(object source, string field)
    {
        if (ReferenceEquals(source, current))
        {
            if(current is Npc && field is "markerAssetKey" or "canTalk" or "canInspect" or "interactionRadiusMeters" ||
               current is Item && field is "rarity" or "isTradeable" or "isEnabled" or "vendorPurchaseValue" or "vendorResaleBasisPoints")
                return "server/"+field;
            return field;
        }
        return (current, source) switch
        {
            (Npc npc, Appearance a) when npc.Appearance == a => $"appearance/{field}",
            (Npc npc, ShopOffer offer) when npc.Shop.Contains(offer) => $"shop/{offer.Id}/{field}",
            (DialogueScript script, DialogueNode line) when script.Dialogue.Contains(line) => $"dialogue/{line.Id}/{field}",
            (DialogueScript script, DialogueChoice choice) when
                script.Dialogue.FirstOrDefault(line => line.Choices.Contains(choice)) is {} owner =>
                    $"dialogue/{owner.Id}/choices/{choice.Id}/{field}",
            (Quest quest, ContentRule rule) when quest.Objectives.Count == 1 && quest.Objectives[0] == rule =>
                $"objectives/0/{field}",
            (Quest quest, ContentRule rule) when quest.Conditions.Contains(rule) =>
                WorldReview.RulePath("conditions",rule.Kind,rule.Target)+"/"+field,
            (Quest quest, ContentRule rule) when quest.Rewards.Contains(rule) =>
                WorldReview.RulePath("rewards",rule.Kind,rule.Target)+"/"+field,
            (Item item, ContentRule stat) when item.Stats.Contains(stat) => $"stats/{stat.Kind}/{field}",
            (Recipe recipe, RecipeLine line) when recipe.Ingredients.Contains(line) => $"ingredients/{line.Id}/{field}",
            (Recipe recipe, RecipeLine line) when recipe.Outputs.Contains(line) => $"outputs/{line.Id}/{field}",
            (Enemy enemy, EnemyStats stats) when enemy.Stats == stats => $"stats/{field}",
            (Enemy enemy, EnemyMovement movement) when enemy.Movement == movement => $"movement/{field}",
            (Enemy enemy, EnemyLoot row) when enemy.Loot.Contains(row) => "loot",
            _ => null
        };
    }
}
