using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Publishing;
using IRLMMO.Authoring;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class WorldMutation
{
    private static JsonElement J(object? value) => JsonSerializer.SerializeToElement(value,JsonSerializerOptions.Web);
    private static WorldEdit Input(JsonElement data,string field,object? previous) =>
        new("input","",field,J(previous),data.GetProperty(field));
    private static string Label(JsonElement data,string field,int length=100,bool optional=false) =>
        optional && !data.TryGetProperty(field,out _) ? "" : Text(Input(data,field,""),"",length,optional);
    private static string IdOf(JsonElement data,string field,int length=64) => Key(Input(data,field,""),"",length);
    private static int CountOf(JsonElement data,string field,int min=1,int max=9999) => Number(Input(data,field,0),0,min,max);
    private static JsonElement[] Lines(JsonElement data,string field,int limit=100)
    {
        if(!data.TryGetProperty(field,out var list) || list.ValueKind==JsonValueKind.Null)return [];
        Require(list.ValueKind==JsonValueKind.Array && list.GetArrayLength()<=limit,$"Check {field}. Maximum lines allowed is {limit}.");
        return list.EnumerateArray().ToArray();
    }
    private static void NoLines(JsonElement data,params string[] collections)
    {
        foreach(var key in collections) Require(Lines(data,key).Length==0,$"Use Individual exports for {key}.");
    }

    // Register principals before resolving references. Order in the editor has no significance.
    private WorldEdit[] Structures(WorldEdit[] edits)
    {
        Require(edits.All(e=>e!=null && !string.IsNullOrEmpty(e.Kind) && !string.IsNullOrEmpty(e.Id) &&
            !string.IsNullOrEmpty(e.Field)),"Missing record or field.");
        var ordinary=new List<WorldEdit>();
        var seen=new HashSet<(string,string,string)>();
        var created=edits.Where(e=>e.Field=="create").ToArray();
        foreach(var edit in edits.OrderBy(e=>e.Field=="create" && e.Kind!="quest" ? 0 : 1))
        {
            var (kind,id,path,before,body)=edit;
            Require(seen.Add((kind,id,path)),"Repeated change "+edit.Target);
            try
            {
                if(path=="create" || path=="definition" && kind=="quest")
                {
                    Require(IdOf(body,"id")==id && edits.Count(e=>e.Id==id && e.Kind==kind)==1,"Send one complete record per ID.");
                    if(path=="create")
                    {
                        Require(before.ValueKind==JsonValueKind.Null,"New records must have no previous value.");
                        bool exists=kind switch
                        {
                            "npc"=>All<NpcDefinitionEntity>().Any(r=>r.Id.Equals(id,StringComparison.OrdinalIgnoreCase)),
                            "item"=>All<ItemDefinitionEntity>().Any(r=>r.Id.Equals(id,StringComparison.OrdinalIgnoreCase)),
                            "enemy"=>All<CreatureDefinitionEntity>().Any(r=>r.Id.Equals(id,StringComparison.OrdinalIgnoreCase)),
                            "quest"=>WorldObjectiveCatalog.TryGet(id,out _) || next.CreatedQuests.Keys.Contains(id,StringComparer.OrdinalIgnoreCase),
                            _=>throw Unsupported()
                        };
                        Require(!exists,"This ID is already taken. Refresh the snapshot.");
                    }
                    switch(kind)
                    {
                        case "npc": CreateNpc(id,body); break;
                        case "item": CreateItem(id,body); break;
                        case "enemy": CreateEnemy(id,body); break;
                        case "quest": SetQuest(edit); break;
                        default: throw Unsupported();
                    }
                }
                else if(kind=="quest" && path=="available")
                {
                    Require(next.CreatedQuests.ContainsKey(id),"Only editor-created quests can be withdrawn.");
                    if(Read(edit,!next.Withdrawn.Contains(id)))next.Withdrawn.Remove(id);
                    else next.Withdrawn.Add(id);
                }
                else if(kind=="npc" && path.StartsWith("addOffer/"))
                {
                    Require(before.ValueKind==JsonValueKind.Null && path=="addOffer/"+IdOf(body,"id",120),"Invalid new offer.");
                    AddOffer(id,body);
                }
                else if(kind=="item" && path=="statSet")
                {
                    var item=Get<ItemDefinitionEntity>(r=>r.Id==id);
                    var stats=JsonNode.Parse(item.BaseStats)!.AsObject();
                    var original=StatMap(before);
                    var updated=StatMap(body);
                    foreach(var pair in original)
                    {
                        Require(stats[pair.Key]?.GetValue<decimal>()==pair.Value,"Refresh item stats.");
                        stats.Remove(pair.Key);
                    }
                    foreach(var pair in updated)
                    {
                        Require(!stats.ContainsKey(pair.Key),"Duplicate item stat.");
                        stats.Add(pair.Key,pair.Value);
                    }
                    item.BaseStats=stats.ToJsonString();
                    item.UpdatedAt=DateTimeOffset.UtcNow;
                }
                else ordinary.Add(edit);
            }
            catch(Exception error) when(error is InvalidDataException or InvalidOperationException or KeyNotFoundException or FormatException)
            { throw new InvalidDataException(edit.Target+" — "+error.Message); }
        }
        foreach(var edit in created)
        {
            if(edit.Kind=="npc")foreach(var offer in Lines(edit.After,"shop"))AddOffer(edit.Id,offer);
            if(edit.Kind=="enemy" && Lines(edit.After,"loot").Length>0)
                Enemy(new("enemy",edit.Id,"loot",J(Array.Empty<int>()),edit.After.GetProperty("loot")));
        }
        return ordinary.ToArray();
    }

    private void CreateNpc(string id,JsonElement data)
    {
        NoLines(data,"placements","dialogue");
        var now=DateTimeOffset.UtcNow;
        var config=data.GetProperty("server");
        var avatar=data.GetProperty("appearance");
        var styles=new JsonObject { ["schemaVersion"]=2 };
        if (avatar.TryGetProperty("actorEffect",out var effect) && effect.ValueKind != JsonValueKind.Null)
        {
            Require(EquipmentProfiles.ValidEffect(effect,false),"Invalid NPC effect.");
            styles["actorEffect"]=JsonNode.Parse(effect.GetRawText());
        }
        foreach(var (key,range) in WorldFields.Styles)styles[key]=CountOf(avatar,key,range.Min,range.Max);
        foreach(var key in new[]{"skinColor","hairColor","beardColor","browColor"})
        {
            var value=Label(avatar,key,7);
            Require(value.Length==7 && value[0]=='#' && value.Skip(1).All(Uri.IsHexDigit),"Choose RGB colours.");
            styles[key]=value;
        }
        Require(data.GetProperty("enabled").GetBoolean(),"Enable new world NPCs before publishing.");
        var marker=IdOf(config,"markerAssetKey",160);
        Require(All<NpcDefinitionEntity>().Any(n=>n.MarkerAssetKey==marker),"Choose an existing NPC marker.");
        Inserts.Add(new NpcDefinitionEntity{Id=id,DisplayName=Label(data,"name",80),Role=Label(data,"role",80),
            Description=Label(data,"description",2000,true),GreetingText=Label(data,"greeting",2000,true),
            AppearanceJson=styles.ToJsonString(),CanTalk=config.GetProperty("canTalk").GetBoolean(),
            CanInspect=config.GetProperty("canInspect").GetBoolean(),MarkerAssetKey=marker,
            InteractionRadiusMeters=Number(Input(config,"interactionRadiusMeters",0d),0d,1,500),
            CreatedAt=now,UpdatedAt=now});
    }

    private void AddOffer(string npc,JsonElement data)
    {
        var key=IdOf(data,"id",120);
        Require(!All<NpcMerchantOfferEntity>().Any(o=>string.Equals(o.OfferKey,key,StringComparison.OrdinalIgnoreCase)),
            "Offer key already exists. Refresh the shop.");
        var owner=Get<NpcDefinitionEntity>(n=>n.Id==npc);
        Require(owner.CanTalk && owner.IsEnabled && data.GetProperty("enabled").GetBoolean(),"Enable this NPC, conversation and shop listing.");
        var item=IdOf(data,"itemId",180);
        CheckItem(item);
        Require(!All<NpcMerchantOfferEntity>().Any(o=>o.NpcDefinitionId==npc && o.ItemDefinitionId==item),
            "This shop already has a listing for "+item+". Re-enable or update that offer instead.");
        var now=DateTimeOffset.UtcNow;
        var tender=data.TryGetProperty("currencyType",out var value)?value.GetString():ShopRules.Gold;
        Require(tender!=null && ShopRules.Supported(npc,tender) && !ShopRules.Seasonal(npc),"Choose a supported merchant and currency.");
        Require(!ShopRules.ReservedPet(item),"Holiday pets are exclusive to Pipkin.");
        Inserts.Add(new NpcMerchantOfferEntity{NpcDefinitionId=npc,CurrencyType=tender!,OfferKey=key,OfferType="inventory_item",
            ItemDefinitionId=item,UnitPrice=CountOf(data,"price",1,100000000),GrantedQuantity=CountOf(data,"quantity"),
            MaximumPurchaseQuantity=CountOf(data,"maximumPurchase"),SortOrder=All<NpcMerchantOfferEntity>()
                .Where(o=>o.NpcDefinitionId==npc).Select(o=>o.SortOrder).DefaultIfEmpty().Max()+1,
            CreatedAt=now,UpdatedAt=now});
    }

    private static Dictionary<string,int> StatMap(JsonElement lines)
    {
        Require(lines.GetArrayLength()<=32,"Too many stats.");
        var map=new Dictionary<string,int>();
        foreach(var stat in lines.EnumerateArray())
        {
            var key=IdOf(stat,"kind");
            Require(key is "agility" or "strength" or "intelligence" or "spirit" or "stamina" or "defense" or
                "everbound_min_level" or "everbound_max_level" or "resistance" or "armor" or "attack_power" or "healing_power" or "magic_power","Unsupported base stat "+key);
            Require(string.IsNullOrEmpty(Label(stat,"target",100,true)) && map.TryAdd(key,CountOf(stat,"amount",-10000,10000)),
                "Each base stat must occur once without a target.");
        }
        if(map.ContainsKey("everbound_min_level") || map.ContainsKey("everbound_max_level"))
            Require(map.TryGetValue("everbound_max_level",out var max) && max is >=1 and <=50 &&
                map.GetValueOrDefault("everbound_min_level",1) is >=1 and var min && min<=max,"Set Everbound levels from 1 to 50.");
        return map;
    }

    private void CreateItem(string id,JsonElement data)
    {
        NoLines(data,"actions","effects");
        var cfg=data.GetProperty("server");
        var now=DateTimeOffset.UtcNow;
        var slot=Label(data,"equipmentSlot",32,true);
        var type=IdOf(cfg,"itemType");
        Require(type is "consumable" or "material" or "crafting_material" or "quest_item" or "armor" or "accessory" or "weapon",
            "Choose a material, quest item, weapon, accessory or armour.");
        if (type=="consumable")
            Require(cfg.TryGetProperty("weaponCoating",out var formula) && EquipmentProfiles.ValidCoating(formula),
                "A coating consumable needs a valid definition.");
        bool equip=type is "weapon" or "armor" or "accessory";
        Require(equip==(slot.Length>0),"Equipment needs a compatible slot. Materials have no slot.");
        Require(cfg.GetProperty("isEnabled").GetBoolean(),"Enable the new item before publishing.");
        var row=new ItemDefinitionEntity{Id=id,Name=Label(data,"name",120),Description=Label(data,"description",2000,true),
            Category=IdOf(data,"category"),IconKey=IdOf(data,"iconKey",180),ItemType=type,
            MinimumClassLevel=CountOf(data,"requiredLevel",1,50),StackLimit=CountOf(data,"maximumStack",1,equip?1:9999),
            IsTradeable=cfg.GetProperty("isTradeable").GetBoolean(),VendorPurchaseValue=CountOf(cfg,"vendorPurchaseValue",0,100000000),
            VendorResaleBasisPoints=CountOf(cfg,"vendorResaleBasisPoints",0,10000),
            BaseStats=JsonSerializer.Serialize(StatMap(data.GetProperty("stats"))),CreatedAt=now,UpdatedAt=now};
        if(cfg.TryGetProperty("weaponCoating",out var coating) && coating.ValueKind != JsonValueKind.Null)
            SetCoating(row,J(null),coating);
        if(equip)ItemSetting(Input(data,"equipmentSlot",""),row);
        if(cfg.TryGetProperty("avatarOverrides",out var appearance))
        {
            ValidateWornArt(row,appearance);
            row.AvatarOverrides=appearance.GetRawText();
        }
        ItemSetting(new("item",id,"server/rarity",J(row.Rarity),cfg.GetProperty("rarity")),row);
        if(type=="weapon")
        {
            row.WeaponDamageMin=CountOf(cfg,"weaponDamageMin",1,100000);
            row.WeaponDamageMax=CountOf(cfg,"weaponDamageMax",(int)row.WeaponDamageMin,100000);
            row.WeaponDamageType=Option(Input(cfg,"weaponDamageType",""),"","physical","magical");
            row.WeaponHandedness=Option(Input(cfg,"weaponHandedness",""),"","one_hand","two_hand");
        }
        Inserts.Add(row);
    }

    private void CreateEnemy(string id,JsonElement data)
    {
        NoLines(data,"abilities","mechanics","placements","phases");
        var stats=data.GetProperty("stats");
        NoLines(stats,"modifiers");
        Require(string.IsNullOrEmpty(Label(data,"encounterKey",100,true)) && data.GetProperty("isEnabled").GetBoolean(),
            "Create an enabled ordinary enemy without a scripted encounter.");
        var row=new CreatureDefinitionEntity{Id=id,CreatedAt=DateTimeOffset.UtcNow,UpdatedAt=DateTimeOffset.UtcNow,
            DisplayName=Label(data,"name"),Description=Label(data,"description",2000,true),
            Level=CountOf(stats,"level",1,1000),MaxHealth=CountOf(stats,"maxHealth",1,100000000),
            MinimumEncounterLevel=CountOf(stats,"minimumEncounterLevel",1,1000),
            MaximumEncounterLevel=CountOf(stats,"maximumEncounterLevel",1,1000),
            IsWorldSpawnEligible=data.GetProperty("isWorldSpawnEligible").GetBoolean()};
        Require(row.MinimumEncounterLevel<=row.MaximumEncounterLevel,"Invalid level range.");
        Inserts.Add(row);
        var original=J(row);
        foreach(var field in new[]{"speciesKey","variantKey","factionKey","rank","defaultDisposition","visualAssetKey",
            "encounterArchetypeId","difficultyProfileId","rewardProfileId","affixPoolId"})
            CreatureSetting(new("enemy",id,field,original.GetProperty(field),data.GetProperty(field)),row);
        var movement=data.GetProperty("movement");
        foreach(var field in new[]{"detectionRadiusMeters","interactionRadiusMeters","aggroRadiusMeters","encounterTriggerRadiusMeters",
            "leashRadiusMeters","pursuitSpeedMetersPerSecond","returnSpeedMetersPerSecond","alertSeconds","respawnSeconds","spawnWeight"})
            Enemy(new("enemy",id,"movement/"+field,original.GetProperty(field),movement.GetProperty(field)));
        Require(!row.IsWorldSpawnEligible || row.SpawnWeight>0 && row.InteractionRadiusMeters>0,"Set a spawn weight and interaction radius.");
    }
}
