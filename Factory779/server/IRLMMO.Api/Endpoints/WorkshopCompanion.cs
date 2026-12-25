using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// Keep the original LayerLab migration and the world boss drop pools unchanged.
internal static class WorkshopCompanion
{
    internal static void Register(IrlmmoDbContext db)=>db.Database.ExecuteSqlRaw("""
        INSERT INTO companion_definitions
            (id,display_name,description,visual_asset_key,companion_role,is_combat_capable,is_starter,is_enabled,created_at,updated_at)
        SELECT 'buttons','Buttons','The last inspector of the Frozen Toy Factory.',visual_asset_key || '.buttons',
               companion_role,false,false,true,now(),now()
        FROM companion_definitions WHERE id='gingerbrute'
        ON CONFLICT (id) DO NOTHING;

        INSERT INTO item_definitions
            (id,name,description,item_type,category,icon_key,equipment_slot_type,minimum_class_level,
             avatar_overrides,rarity,stack_limit,is_unique,binding_rule,base_stats,is_tradeable,
             vendor_purchase_value,vendor_resale_basis_points,is_enabled,created_at,updated_at)
        SELECT CASE WHEN category='pet_cage' THEN 'world_boss_pet_cage_buttons' ELSE 'companion_pet_buttons' END,
               CASE WHEN category='pet_cage' THEN 'Buttons'' Present' ELSE 'Buttons' END,
               CASE WHEN category='pet_cage' THEN 'Open this present to welcome Buttons to your companions.'
                    ELSE 'The last inspector of the Frozen Toy Factory.' END,
               item_type,category,icon_key,equipment_slot_type,1,avatar_overrides,rarity,1,false,
               'bind_on_pickup',base_stats,false,vendor_purchase_value,vendor_resale_basis_points,true,now(),now()
        FROM item_definitions WHERE id IN ('companion_pet_gingerbrute','world_boss_pet_cage_gingerbrute')
          AND EXISTS (SELECT 1 FROM companion_definitions WHERE id='buttons')
        ON CONFLICT (id) DO NOTHING;
        """);
}
