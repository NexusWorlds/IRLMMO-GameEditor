using IRLMMO.Core.Combat;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static class FestivalStock
{
    const string Village="adventure.frostlight_market_preview.";
    public const string Decorations=Village+"merchant",Costumes=Village+"tailor",Pets=Village+"keeper";
    public static bool Vendor(string? id)=>id is Decorations or Costumes or Pets;
    public sealed record Good(string Id,int Cost,string? Pet=null);
    public const int CostumePrice=110, PetPrice=220;
    public sealed record Piece(string Code,string Name,string Slot,string Layer,int Style,string Icon);
    public static readonly Piece[] Outfit=[
        new("cap","Santa Hat","head","helmetStyle",1000,"equipment.armor.head.warrior_initiate"),
        new("coat","Santa Coat","chest","topStyle",1000,"equipment.armor.chest.warrior_initiate"),
        new("pants","Santa Pants","legs","bottomStyle",1002,"equipment.armor.legs.warrior_initiate"),
        new("mitts","Santa Gloves","hands","glovesStyle",1000,"equipment.armor.hands.warrior_initiate"),
        new("boots","Santa Boots","feet","bootsStyle",1000,"equipment.armor.feet.warrior_initiate"),
        new("cane","Giant Candy Cane","main_hand","gearRightStyle",1000,"equipment.weapon.axe.warrior_initiate"),
        new("wreath","Christmas Wreath","off_hand","gearLeftStyle",1000,"inventory.frostlight.bell_wreath")
    ];
    public static string Item(Piece piece)=>"festival_santa_"+piece.Code;
    public static readonly string[] Companions=["lollipop","crystal"];
    public static bool Exclusive(string pet){
        if(!Companions.Contains(pet)||PlayerVillagePetMerchantPolicy.TestingOffers.Any(o=>o.CompanionDefinitionId==pet))return false;
        var ids=new[]{"companion_pet_"+pet,LayerLabPetPacks.CageId(pet),"festival_gift_"+pet};
        foreach(var boss in new[]{"cinderback",HollowMarshalCombatPolicy.BossKey,AngelCombatPolicy.Key,Frostlight.Key}){
            var p=WorldBossLootTable.ProfileFor(boss);
            if(p.Pets.Concat(p.StandardWeapons).Concat(p.AscendantWeapons).Any(ids.Contains)||
                p.BonusRewards?.Any(r=>ids.Contains(r.ItemDefinitionId))==true)return false;
        }
        return PublishedWorld.Current.EffectiveLoot?.Values.SelectMany(rows=>rows).Any(r=>ids.Contains(r.ItemId))!=true;
    }
    public static async Task<bool> Available(IrlmmoDbContext db,string pet,CancellationToken ct){
        var item="companion_pet_"+pet;
        var gift="festival_gift_"+pet;
        var cage=LayerLabPetPacks.CageId(pet);
        return Exclusive(pet)&&!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM npc_merchant_offers
            WHERE is_enabled AND item_definition_id IN ({item},{gift},{cage})
            """).AnyAsync(ct);
    }
    public static async Task<bool> Owned(IrlmmoDbContext db,Guid id,string pet,CancellationToken ct){
        var gift="festival_gift_"+pet;
        var cage=LayerLabPetPacks.CageId(pet);
        return await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM character_companions WHERE character_id={id} AND companion_definition_id={pet}
            """).AnyAsync(ct)||await db.InventoryItems.AnyAsync(i=>i.CharacterId==id&&i.Quantity>0&&
                (i.ItemDefinitionId==gift||i.ItemDefinitionId==cage||i.ItemDefinitionId=="companion_pet_"+pet),ct);
    }
    public static void Register(IrlmmoDbContext db){
        foreach(var piece in Outfit){
            var id=Item(piece);
            var weapon=piece.Slot=="main_hand";
            var styles=System.Text.Json.JsonSerializer.Serialize(new Dictionary<string,int>{{piece.Layer,piece.Style}});
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO item_definitions(id,name,description,item_type,category,icon_key,equipment_slot_type,
                  minimum_class_level,avatar_overrides,rarity,stack_limit,is_unique,binding_rule,base_stats,
                  weapon_damage_min,weapon_damage_max,weapon_damage_type,weapon_handedness,
                  is_tradeable,vendor_purchase_value,vendor_resale_basis_points,is_enabled,created_at,updated_at)
                VALUES({id},{piece.Name},'Frostlight costume equipment. Replaces gear in this slot.',
                  {(weapon?"weapon":"armor")},{(weapon?"weapons":"equipment")},{piece.Icon},{piece.Slot},1,
                  CAST({styles} AS jsonb),'rare',1,false,'bind_on_pickup',jsonb_build_object(),
                  CASE WHEN {weapon} THEN 1 END,CASE WHEN {weapon} THEN 2 END,
                  CASE WHEN {weapon} THEN 'physical' END,CASE WHEN {weapon} THEN 'one_hand' END,
                  false,NULL,0,true,now(),now()) ON CONFLICT(id) DO NOTHING
                """);
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO item_definition_class_eligibility(item_definition_id,class_id)
                SELECT {id},id FROM class_definitions ON CONFLICT DO NOTHING
                """);
        }
        foreach(var pet in Companions){
            var id="festival_gift_"+pet;
            var name=pet=="lollipop"?"Lollipop’s Parcel":"Crystal’s Parcel";
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO item_definitions(id,name,description,item_type,category,icon_key,equipment_slot_type,
                  minimum_class_level,avatar_overrides,rarity,stack_limit,is_unique,binding_rule,base_stats,
                  is_tradeable,vendor_purchase_value,vendor_resale_basis_points,is_enabled,created_at,updated_at)
                SELECT {id},{name},'Open to welcome a permanent Frostlight companion.',item_type,category,
                  icon_key,equipment_slot_type,1,avatar_overrides,rarity,1,false,'bind_on_pickup',base_stats,
                  false,NULL,0,true,now(),now() FROM item_definitions WHERE id={LayerLabPetPacks.CageId(pet)}
                ON CONFLICT(id) DO NOTHING
                """);
        }
    }
}
