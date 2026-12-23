using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Combat;
using IRLMMO.Authoring;
using IRLMMO.Publishing;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class WorldMutation
{
    private static void Appearance(WorldEdit e, NpcDefinitionEntity npc, string key)
    {
        var data=EditorNpcAvatar.Editable(npc.AppearanceJson);
        if (WorldFields.Styles.TryGetValue(key,out var bounds))
            data[key]=Number(e,data[key]?.GetValue<int>() ?? throw Unsupported(),bounds.Min,bounds.Max);
        else
        {
            var color=Text(e,data[key]?.GetValue<string>() ?? throw Unsupported(),7);
            Require(color.Length==7 && color[0]=='#' && color.Skip(1).All(Uri.IsHexDigit),"Choose an RGB colour.");
            data[key]=color;
        }
        npc.AppearanceJson=data.ToJsonString();
    }

    private void Enemy(WorldEdit e)
    {
        var row=Get<CreatureDefinitionEntity>(r=>r.Id==e.Id);
        switch (e.Field)
        {
            case "speciesKey": case "variantKey": case "factionKey": case "rank": case "defaultDisposition":
            case "visualAssetKey": case "encounterArchetypeId": case "difficultyProfileId": case "rewardProfileId": case "affixPoolId":
                CreatureSetting(e,row); break;
            case "name": row.DisplayName=Text(e,row.DisplayName); break;
            case "description": row.Description=Text(e,row.Description,2000,true); break;
            case "isEnabled": row.IsEnabled=Read(e,row.IsEnabled); break;
            case "isWorldSpawnEligible": row.IsWorldSpawnEligible=Read(e,row.IsWorldSpawnEligible); break;
            case "stats/level": row.Level=Number(e,row.Level,1,1000); break;
            case "stats/maxHealth": row.MaxHealth=Number(e,row.MaxHealth,1,100000000); break;
            case "stats/minimumEncounterLevel": row.MinimumEncounterLevel=Number(e,row.MinimumEncounterLevel,1,1000); break;
            case "stats/maximumEncounterLevel": row.MaximumEncounterLevel=Number(e,row.MaximumEncounterLevel,1,1000); break;
            case "movement/detectionRadiusMeters": row.DetectionRadiusMeters=Number(e,row.DetectionRadiusMeters,0,5000); break;
            case "movement/interactionRadiusMeters": row.InteractionRadiusMeters=Number(e,row.InteractionRadiusMeters,0,500); break;
            case "movement/aggroRadiusMeters": row.AggroRadiusMeters=Number(e,row.AggroRadiusMeters,0,500); break;
            case "movement/encounterTriggerRadiusMeters": row.EncounterTriggerRadiusMeters=Number(e,row.EncounterTriggerRadiusMeters,0,500); break;
            case "movement/leashRadiusMeters": row.LeashRadiusMeters=Number(e,row.LeashRadiusMeters,0,5000); break;
            case "movement/pursuitSpeedMetersPerSecond": row.PursuitSpeedMetersPerSecond=Number(e,row.PursuitSpeedMetersPerSecond,0,100); break;
            case "movement/returnSpeedMetersPerSecond": row.ReturnSpeedMetersPerSecond=Number(e,row.ReturnSpeedMetersPerSecond,0,100); break;
            case "movement/alertSeconds": row.AlertSeconds=Number(e,row.AlertSeconds,0,3600); break;
            case "movement/respawnSeconds": row.RespawnSeconds=Number(e,row.RespawnSeconds,0,604800); break;
            case "movement/spawnWeight": row.SpawnWeight=Number(e,row.SpawnWeight,0,100000); break;
            case "loot":
                var drops=Read(e,EnemyLootProfileCatalog.Profiles.GetValueOrDefault(e.Id) ?? []);
                Require(drops.Length<=100,"Too many drop rules.");
                foreach(var drop in drops)
                {
                    Require(drop!=null && drop.IsValid() && drop.MaximumQuantity<=9999, "Invalid drop range or distribution.");
                    CheckItem(drop.ItemId);
                    if(!string.IsNullOrEmpty(drop.RequiredQuestId))
                        Require(next.CreatedQuests.ContainsKey(drop.RequiredQuestId) || WorldObjectiveCatalog.TryGet(drop.RequiredQuestId,out _),"Missing loot quest "+drop.RequiredQuestId);
                }
                next.Loot[e.Id]=drops;
                break;
            default: throw Unsupported();
        }
        row.UpdatedAt=DateTimeOffset.UtcNow;
    }

    private void Recipe(WorldEdit e,string[] path)
    {
        var row=Get<RecipeDefinitionEntity>(r=>r.Id==e.Id);
        switch (path[0])
        {
            case "name": row.Name=Text(e,row.Name,120); break;
            case "description": row.Description=Text(e,row.Description,2000,true); break;
            case "requiredProfessionLevel": row.RequiredProfessionLevel=Number(e,row.RequiredProfessionLevel,1,1000); break;
            case "requiredToolTier": row.RequiredToolTier=Number(e,row.RequiredToolTier,0,100); break;
            case "minimumStationTier": row.MinimumStationTier=Number(e,row.MinimumStationTier,0,100); break;
            case "recipeTier": row.RecipeTier=Number(e,row.RecipeTier,1,100); break;
            case "baseProfessionExperience": row.BaseProfessionExperience=Number(e,row.BaseProfessionExperience,0,1000000); break;
            case "isEnabled": row.IsEnabled=Read(e,row.IsEnabled); break;
            case "ingredients":
                var input=Get<RecipeIngredientLineEntity>(r=>r.RecipeDefinitionId==row.Id && r.Id.ToString()==path[1]);
                if (path[2]=="quantityPerCraft")input.QuantityPerCraft=Number(e,input.QuantityPerCraft,1,9999);
                else input.ItemDefinitionId=Text(e,input.ItemDefinitionId,180);
                CheckItem(input.ItemDefinitionId);
                break;
            case "outputs":
                var output=Get<RecipeOutputLineEntity>(r=>r.RecipeDefinitionId==row.Id && r.Id.ToString()==path[1]);
                if (path[2]=="quantityPerCraft")output.QuantityPerCraft=Number(e,output.QuantityPerCraft,1,9999);
                else output.ItemDefinitionId=Text(e,output.ItemDefinitionId,180);
                CheckItem(output.ItemDefinitionId);
                break;
            default: throw Unsupported();
        }
    }

    private void Quest(WorldEdit e)
    {
        if(!WorldObjectiveCatalog.IsBuiltIn(e.Id) || !WorldObjectiveCatalog.TryGet(e.Id,out var quest))
            throw new InvalidDataException("Send dungeon missions with their map.");
        var saved=next.Quests.GetValueOrDefault(e.Id) ?? new PublishedWorld.QuestEdit();
        next.Quests[e.Id]=e.Field switch
        {
            "name" => saved with { Name=Text(e,quest.Title,120) },
            "description" => saved with { Description=Text(e,quest.Description,3000) },
            "experience" => saved with { Experience=Number(e,quest.RewardClassExperience,0,1000000) },
            "objectives/0/amount" when quest.ProgressSteps is not {Count:>0} && quest.RequiredItems is not {Count:>0}
                => saved with { Count=Number(e,quest.RequiredCount,1,100000) },
            _ => QuestSetting(e,saved,quest)
        };
    }

    private void Awards(WorldEdit e)
    {
        var previous=next.ActiveAwards;
        var proposed=Award.Validate(Read(e,previous));
        foreach(var old in previous)
            Require(proposed.Any(a=>a.Key==old.Key && a.Scope==old.Scope),
                $"Keep the scope of {old.Key}. Disable a retired achievement instead of removing it.");
        foreach(var a in proposed)
        {
            Require(a.Description.Length<=2000 && a.Icon.Length<=180,"Check the achievement description or icon.");
            if(!string.IsNullOrEmpty(a.ItemId))CheckItem(a.ItemId);
        }
        next.Awards=proposed;
    }

    private void Tune(WorldEdit e)
    {
        decimal current=e.Id switch
        {
            "first_level_band_meters"=>CreatureRangeZonePolicy.FirstBandRadiusMeters,
            "outer_level_band_meters"=>CreatureRangeZonePolicy.OuterBandWidthMeters,
            "quest_xp_multiplier"=>QuestExperiencePolicy.BaseMultiplier,
            "quest_xp_overlevel"=>QuestExperiencePolicy.OverlevelReductionPerLevel,
            "quest_xp_floor"=>QuestExperiencePolicy.MinimumOverlevelMultiplier,
            "combat_gold_floor"=>CombatRewardPolicy.MinimumBaseGold,
            "combat_gold_base"=>CombatRewardPolicy.FlatBaseGold,
            "combat_gold_per_level"=>CombatRewardPolicy.GoldPerEncounterLevel,
            "combat_xp_too_easy"=>CombatRewardPolicy.TooEasyExperienceMultiplier,
            "combat_xp_easy"=>CombatRewardPolicy.EasyExperienceMultiplier,
            "combat_xp_balanced"=>CombatRewardPolicy.BalancedExperienceMultiplier,
            "combat_xp_tough"=>CombatRewardPolicy.ToughExperienceMultiplier,
            "combat_xp_impossible"=>CombatRewardPolicy.ImpossibleExperienceMultiplier,
            _=>throw Unsupported()
        };
        bool band=e.Id.EndsWith("_meters",StringComparison.Ordinal);
        bool gold=e.Id.StartsWith("combat_gold_",StringComparison.Ordinal);
        decimal max=band?100000:gold?1000000:e.Id=="quest_xp_multiplier"?10:e.Id.StartsWith("combat_xp_")?20:1;
        var value=Number(e,current,band?1:0,max);
        Require(!(band||gold) || value==decimal.Truncate(value),"Use a whole number.");
        next.Settings[e.Id]=value;
    }
}
