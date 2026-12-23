using System.Text.Json;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Publishing;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class WorldMutation
{
    private static string Key(WorldEdit e, string current, int limit=64, bool optional=false)
    {
        var value=Text(e,current,limit,optional);
        Require(value.All(c=>char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-'),"Invalid catalogue key.");
        return value;
    }

    private static string Option(WorldEdit e, string current, params string[] choices)
    {
        var chosen=Text(e,current,100);
        Require(choices.Contains(chosen),"Choose a supported value.");
        return chosen;
    }

    private static void NpcSetting(WorldEdit e,NpcDefinitionEntity npc)
    {
        switch(e.Field)
        {
            case "server/canTalk": npc.CanTalk=Read(e,npc.CanTalk); break;
            case "server/canInspect": npc.CanInspect=Read(e,npc.CanInspect); break;
            case "server/interactionRadiusMeters": npc.InteractionRadiusMeters=Number(e,npc.InteractionRadiusMeters,1,500); break;
            case "server/markerAssetKey": npc.MarkerAssetKey=Key(e,npc.MarkerAssetKey,160); break;
            default: throw Unsupported();
        }
    }

    private static void ValidateWornArt(ItemDefinitionEntity item,JsonElement styles)
    {
        if(EquipmentArt.Error(item.ItemType,item.EquipmentSlotType,styles) is {} reason)
            throw new InvalidDataException(item.Id+" · "+reason);
    }

    private static void ItemSetting(WorldEdit e,ItemDefinitionEntity item)
    {
        switch (e.Field)
        {
            case EquipmentArt.Path:
                using(var stored=JsonDocument.Parse(item.AvatarOverrides))
                    Require(JsonElement.DeepEquals(stored.RootElement,e.Before),"The worn style changed. Refresh the snapshot.");
                Require(e.After.ValueKind==JsonValueKind.Object,"Invalid LayerLab assignment.");
                item.AvatarOverrides=e.After.GetRawText();
                break;
            case "category": item.Category=Key(e,item.Category); break;
            case "equipmentSlot":
                var slot=Key(e,item.EquipmentSlotType ?? "",32);
                Require(item.ItemType switch
                {
                    "armor" => slot is "head" or "face" or "back" or "chest" or "hands" or "waist" or "legs" or "feet" or "off_hand",
                    "accessory" => slot is "neck" or "ring_1" or "ring_2",
                    "weapon" => slot=="main_hand",
                    "companion" => slot=="pet",
                    _ => false
                }, "This slot is incompatible with the item type.");
                item.EquipmentSlotType=slot;
                break;
            case "server/rarity": item.Rarity=Option(e,item.Rarity,"common","uncommon","rare","epic","legendary"); break;
            case "server/isTradeable": item.IsTradeable=Read(e,item.IsTradeable); break;
            case "server/isEnabled": item.IsEnabled=Read(e,item.IsEnabled); break;
            case "server/vendorPurchaseValue" when item.VendorPurchaseValue is {} price:
                item.VendorPurchaseValue=Number(e,price,0,100000000); break;
            case "server/vendorResaleBasisPoints": item.VendorResaleBasisPoints=Number(e,item.VendorResaleBasisPoints,0,10000); break;
            default: throw Unsupported();
        }
    }

    private void CreatureSetting(WorldEdit e,CreatureDefinitionEntity row)
    {
        switch(e.Field)
        {
            case "speciesKey": row.SpeciesKey=Key(e,row.SpeciesKey); break;
            case "factionKey": row.FactionKey=Key(e,row.FactionKey); break;
            case "variantKey": row.VariantKey=Key(e,row.VariantKey,100); break;
            case "visualAssetKey": row.VisualAssetKey=Key(e,row.VisualAssetKey,160); break;
            case "rank": row.Rank=Option(e,row.Rank,"normal","standard","elite","rare","rare_elite","champion","boss","world_boss"); break;
            case "defaultDisposition": row.DefaultDisposition=Option(e,row.DefaultDisposition,"passive","neutral","hostile"); break;
            case "encounterArchetypeId":
                var id=Key(e,row.EncounterArchetypeId);
                Require(All<EnemyArchetypeDefinitionEntity>().Any(a=>a.Id==id),"Choose an existing archetype.");
                row.EncounterArchetypeId=id; break;
            case "difficultyProfileId": row.DifficultyProfileId=Option(e,row.DifficultyProfileId,"home_distance_range_v1","standard_open_world","authored_fixed"); break;
            case "rewardProfileId": row.RewardProfileId=Option(e,row.RewardProfileId,"world_event_boss","standard","standard_creature",
                "humanoid_cloth_standard","humanoid_cloth_heavy","humanoid_cloth_textile_heavy","world_event_group","world_event_standard","humanoid_cloth_robed"); break;
            case "affixPoolId": row.AffixPoolId=Option(e,row.AffixPoolId,"none"); break;
            default: throw Unsupported();
        }
    }

    private PublishedWorld.QuestEdit QuestSetting(WorldEdit e, PublishedWorld.QuestEdit saved, WorldObjectiveDefinition quest)
    {
        switch(e.Field)
        {
            case "type": return saved with { Category=Key(e,quest.Category) };
            case "minimumActiveClassLevel": return saved with {Level=Number(e,quest.MinimumActiveClassLevel,0,50)};
            case "mailOverflowRewards": return saved with {Mail=Read(e,quest.MailOverflowRewards)};
            case "cadence": return saved with {Cadence=Option(e,quest.Schedule?.Cadence.ToString() ?? "Once","Once","Daily","Weekly")};
            case "rotationGroup": return saved with {Rotation=Key(e,quest.Schedule?.RotationGroup ?? "",80,true)};
            case "offerNpcId": case "turnInNpcId":
                bool grant=e.Field=="offerNpcId";
                var previous=grant ? quest.GrantNpcDefinitionId : quest.TurnInNpcDefinitionId;
                Require(!string.IsNullOrEmpty(previous) && All<NpcDefinitionEntity>().Any(n=>n.Id==previous),
                    "Scripted quest endpoints cannot be reassigned.");
                var npcId=Key(e,previous,160);
                var npc=Get<NpcDefinitionEntity>(n=>n.Id==npcId);
                return grant ? saved with {Giver=npcId} : saved with {Receiver=npcId, ReceiverName=npc.DisplayName};
        }
        var parts=e.Field.Split('/');
        if (parts.Length!=4 || parts[3]!="amount") throw Unsupported();
        var target=parts[2];
        switch (parts[1])
        {
            case "classLevel" when quest.GrantClassPrerequisite is {} c && c.ClassId==target:
                return saved with {ClassLevel=Number(e,c.MinimumLevel,1,50)};
            case "anyClassLevel" when target=="_" && quest.GrantAnyOwnedClassPrerequisite is {} a:
                return saved with {AnyLevel=Number(e,a.MinimumLevel,1,50)};
            case "professionLevel" when quest.GrantProfessionPrerequisite is {} p && p.ProfessionId==target:
                return saved with {ProfessionLevel=Number(e,p.MinimumLevel,1,100)};
            case "hasItem" when quest.RequiredItems is {} items && items.Count(i=>i.ItemDefinitionId==target)==1:
                var inputs=new Dictionary<string,int>(saved.Ingredients ?? []);
                inputs[target]=Number(e,items.Single(i=>i.ItemDefinitionId==target).Quantity,1,9999);
                return saved with {Ingredients=inputs};
            case "item" when quest.ItemRewards is {} rewards && rewards.Count(i=>i.ItemDefinitionId==target)==1:
                var outputs=new Dictionary<string,int>(saved.Rewards ?? []);
                outputs[target]=Number(e,rewards.Single(i=>i.ItemDefinitionId==target).Quantity,1,9999);
                return saved with {Rewards=outputs};
            default: throw Unsupported();
        }
    }

    private void ValidateCatalogue(WorldEdit[] edits)
    {
        foreach(var group in edits.Where(e=>e.Kind=="quest").GroupBy(e=>e.Id))
        {
            Require(WorldObjectiveCatalog.TryGet(group.Key,out var original),"Quest no longer exists.");
            var saved=next.Quests[group.Key];
            var proposed=saved.Apply(original);
            if(group.Any(e=>e.Field is "rotationGroup" or "cadence"))
                Require(proposed.Schedule!=null || string.IsNullOrEmpty(saved.Rotation ?? original.Schedule?.RotationGroup),
                    "Clear the rotation group when changing to Once.");
            foreach(var edit in group.Where(e=>e.Field is "offerNpcId" or "turnInNpcId"))
            {
                var target=edit.Field=="offerNpcId" ? proposed.GrantNpcDefinitionId : proposed.TurnInNpcDefinitionId;
                Require(All<NpcDefinitionEntity>().Any(n=>n.Id==target && n.IsEnabled && n.CanTalk),
                    "Choose an enabled NPC who can talk.");
            }
        }
    }
}
