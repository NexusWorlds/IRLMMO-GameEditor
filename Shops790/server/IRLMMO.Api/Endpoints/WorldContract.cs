using System.Text.Json;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Publishing;

// Shared by the editor and the API. Only stable keys and named, editable fields cross the boundary.
public sealed record WorldEdit(string Kind, string Id, string Field, JsonElement Before, JsonElement After)
{
    public WorldEdit Inverse()
    {
        // Newly published IDs may already be in a player's inventory, journal or receipts.
        if (Field=="create" || Field.StartsWith("addOffer/"))
        {
            string path=Field.StartsWith("addOffer/") ? "shop/"+After.GetProperty("id").GetString()+"/enabled" :
                Kind switch { "npc"=>"enabled","item"=>"server/isEnabled","quest"=>"available",_=>"isEnabled" };
            return new(Kind,Id,path,JsonSerializer.SerializeToElement(true),JsonSerializer.SerializeToElement(false));
        }
        return this with { Before = After, After = Before };
    }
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

    public const int CatalogueVersion = 3;

    public static bool Supported(string kind, string id, string field, bool expanded = false)
    {
        string[] p = field.Split('/');
        if (p.Any(x => x.Length is 0 or > 180 || x.Any(char.IsControl))) return false;
        if (expanded && (kind switch
        {
            "npc" => field is "appearance/actorEffect" or "server/markerAssetKey" or "server/canTalk" or "server/canInspect" or "server/interactionRadiusMeters",
            "item" => field is "category" or "server/weaponCoating" or "server/avatarOverrides" or "equipmentSlot" or "server/rarity" or "server/isTradeable" or
                "server/vendorPurchaseValue" or "server/vendorResaleBasisPoints" or "server/isEnabled",
            "enemy" => field is "speciesKey" or "variantKey" or "factionKey" or "rank" or "defaultDisposition" or
                "visualAssetKey" or "encounterArchetypeId" or "difficultyProfileId" or "rewardProfileId" or "affixPoolId",
            "quest" => field is "type" or "cadence" or "rotationGroup" or "minimumActiveClassLevel" or "mailOverflowRewards" ||
                (id != "a_light_beyond_the_veil" && field is "offerNpcId" or "turnInNpcId") ||
                p is ["rewards","item",_,"amount"] or ["conditions","hasItem" or "classLevel" or "anyClassLevel" or "professionLevel",_,"amount"],
            _ => false
        })) return true;
        return kind switch
        {
            "npc" => field is "name" or "role" or "description" or "greeting" or "enabled" ||
                p is ["shop", _, "currencyType" or "price" or "quantity" or "maximumPurchase" or "enabled" or "sortOrder" or "itemId"] ||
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

// The stable contract is a single, zero-based LayerLab layer or an empty object.
// The main hand also accepts left-hand book art used by existing warlock weapons.
public static class EquipmentArt
{
    public const string Path="server/avatarOverrides";
    public static string[] Keys(string? slot)=>slot switch
    {
        "head"=>["helmetStyle"],"face"=>["eyewearStyle"],"back"=>["backStyle"],
        "chest"=>["topStyle"],"hands"=>["glovesStyle"],"legs"=>["bottomStyle"],
        "feet"=>["bootsStyle"],"main_hand"=>["gearRightStyle","gearLeftStyle"],
        "off_hand"=>["gearLeftStyle"],_=>[]
    };

    public static string? Error(string? type,string? slot,JsonElement styles)
    {
        if(styles.ValueKind!=JsonValueKind.Object)return "Use a LayerLab selection or clear the appearance.";
        if (!EquipmentProfiles.Unique(styles)) return "Remove duplicate style or profile fields.";
        var entries = styles.EnumerateObject().Where(p=>p.Name!=EquipmentProfiles.Key).ToArray();
        bool hasProfile = styles.TryGetProperty(EquipmentProfiles.Key,out var map);
        if (entries.Length == 0 && !hasProfile) return null;
        if (entries.Length != 1) return "Select one LayerLab style per item.";
        var field=entries[0];
        if(type!=(slot=="main_hand"?"weapon":"armor") || !Keys(slot).Contains(field.Name))
            return "Choose artwork for the current equipment slot or clear the previous style.";
        // The atlas contains 30 boots even though legacy appearance data allows 40.
        int maximum=field.Name=="bootsStyle"?29:WorldFields.Styles[field.Name].Max;
        if(field.Value.ValueKind!=JsonValueKind.Number || !field.Value.TryGetInt32(out var n) || n<0 ||
            n>maximum && !(EquipmentProfiles.CustomStyle(field.Name,n) &&
                slot==(field.Name=="gearRightStyle"?"main_hand":"off_hand")))
            return "Choose a valid "+field.Name+" from the LayerLab catalogue.";
        if (hasProfile && (map.ValueKind != JsonValueKind.Object || map.EnumerateObject().Count() != 1 ||
            !map.TryGetProperty(field.Name,out var profile) || !EquipmentProfiles.ValidProfile(profile,n)))
            return "Choose a valid matching visual profile for the selected style.";
        return null;
    }
}
