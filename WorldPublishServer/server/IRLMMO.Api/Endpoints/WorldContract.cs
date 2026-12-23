using System.Text.Json;

namespace IRLMMO.Publishing;

// Shared by the editor and the API. Only stable keys and named, editable fields cross the boundary.
public sealed record WorldEdit(string Kind, string Id, string Field, JsonElement Before, JsonElement After)
{
    public WorldEdit Inverse() => this with { Before = After, After = Before };
    public string Target => $"{Kind} / {Id} / {Field}";
}

public sealed record WorldRequest(string Action, string Revision = "", WorldEdit[]? Changes = null,
    string Note = "", string Ticket = "");
public sealed record WorldPreview(string Ticket, string Revision, WorldEdit[] Changes, string Note);
public sealed record WorldHistory(long Number, string Note, Guid Actor, DateTimeOffset Published, int Count, long? Reverts);

public static class WorldFields
{
    public static readonly string[] Settings = [
        "first_level_band_meters", "outer_level_band_meters",
        "quest_xp_multiplier", "quest_xp_overlevel", "quest_xp_floor",
        "combat_gold_floor", "combat_gold_base", "combat_gold_per_level",
        "combat_xp_too_easy", "combat_xp_easy", "combat_xp_balanced", "combat_xp_tough", "combat_xp_impossible"
    ];

    public static bool Supported(string kind, string id, string field)
    {
        string[] p = field.Split('/');
        if (p.Any(x => x.Length is 0 or > 180 || x.Any(char.IsControl))) return false;
        return kind switch
        {
            "npc" => field is "name" or "role" or "description" or "greeting" or "enabled" ||
                p is ["shop", _, "price" or "quantity" or "maximumPurchase" or "enabled" or "sortOrder" or "itemId"] ||
                p is ["appearance", _] && (Styles.ContainsKey(p[1]) || p[1] is "skinColor" or "hairColor" or "beardColor" or "browColor"),
            "story_dialogue" => field=="name" || p is ["dialogue", _, "text"] ||
                p is ["dialogue", _, "choices", _, "label"],
            "item" => field is "name" or "description" or "requiredLevel" or "maximumStack" or "iconKey" ||
                p is ["stats", _, "amount"],
            "quest" => field is "name" or "description" or "experience" or "objectives/0/amount",
            "enemy" => field is "name" or "description" or "isEnabled" or "isWorldSpawnEligible" or "loot" or
                "stats/level" or "stats/maxHealth" or "stats/minimumEncounterLevel" or "stats/maximumEncounterLevel" ||
                p is ["movement", "detectionRadiusMeters" or "interactionRadiusMeters" or "aggroRadiusMeters" or
                    "encounterTriggerRadiusMeters" or "leashRadiusMeters" or "pursuitSpeedMetersPerSecond" or
                    "returnSpeedMetersPerSecond" or "alertSeconds" or "respawnSeconds" or "spawnWeight"],
            "recipe" => field is "name" or "description" or "requiredProfessionLevel" or "requiredToolTier" or
                "minimumStationTier" or "recipeTier" or "baseProfessionExperience" or "isEnabled" ||
                p is ["ingredients" or "outputs", _, "quantityPerCraft" or "itemDefinitionId"],
            "class" => field is "name" or "description",
            "class_ability" => field is "name" or "description" or "iconKey" or "resourceCost" or "unlockLevel" or
                "cooldownMilliseconds" or "commitmentMilliseconds" or "recoveryMilliseconds" or "canBeInterrupted" or
                "canBeDodged" or "canCritical",
            "talent_tree" or "talent_node" => field is "name" or "description" or "iconKey" or "displayOrder",
            "server_setting" => field=="value" && Settings.Contains(id),
            "achievement" => id=="catalogue" && field=="definitions",
            _ => false
        };
    }

    public static readonly Dictionary<string,(int Min,int Max)> Styles = new()
    {
        ["hairStyle"]=(0,29), ["beardStyle"]=(-1,9), ["eyesStyle"]=(0,19), ["browStyle"]=(0,9),
        ["mouthStyle"]=(0,9), ["eyewearStyle"]=(-1,29), ["topStyle"]=(0,59), ["bottomStyle"]=(0,59),
        ["glovesStyle"]=(0,39), ["bootsStyle"]=(0,39), ["helmetStyle"]=(-1,64), ["backStyle"]=(-1,44),
        ["gearRightStyle"]=(-1,65), ["gearLeftStyle"]=(-1,44)
    };
}
