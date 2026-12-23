namespace IRLMMO.Infrastructure.Data.Migrations;

public static class FrostlightMigration
{
    public static readonly DatabaseMigrationDefinition Definition = new(
        "20261221_732_frostlight", "Frostlight currency, Kragthorn, class rings and Pip",
        """
ALTER TABLE character_currency_balances DROP CONSTRAINT ck_character_currency_balances_currency_type,
    ADD CONSTRAINT ck_character_currency_balances_currency_type CHECK(currency_type IN ('gold','frostlight'));
ALTER TABLE currency_ledger DROP CONSTRAINT ck_currency_ledger_currency_type,
    ADD CONSTRAINT ck_currency_ledger_currency_type CHECK(currency_type IN ('gold','frostlight'));
CREATE INDEX ix_frostlight_wins ON currency_ledger(character_id,created_at)
    WHERE currency_type='frostlight' AND source_type='frostlight_victory';
        INSERT INTO creature_definitions (
            id, display_name, species_key, variant_key, description, visual_asset_key,
            default_disposition, faction_key, level, max_health,
            encounter_archetype_id, difficulty_profile_id, rank,
            minimum_encounter_level, maximum_encounter_level, reward_profile_id, affix_pool_id,
            is_skinnable, skinning_required_level, skinning_required_tool_tier,
            skinning_experience_reward, skinning_yield_profile, skinning_starter_objective_definition_key,
            detection_radius_meters, interaction_radius_meters, aggro_radius_meters,
            encounter_trigger_radius_meters, leash_radius_meters,
            pursuit_speed_meters_per_second, return_speed_meters_per_second, alert_seconds,
            respawn_seconds, spawn_weight, is_world_spawn_eligible, is_enabled, created_at, updated_at)
        VALUES (
            'raid_kragthorn', 'Kragthorn, the Bellbreaker', 'demon_goat', 'frostlight',
            'Keeper of the stolen Frostlight bell.', 'enemy.boss.demon_goat', 'hostile', 'beast', 50, 175000,
            'boss', 'standard_open_world', 'boss', 1, 1000, 'standard_creature', 'none',
            false, 0, 0, 0, '[]'::jsonb, NULL, 450, 15, 40, 8, 90, 2.8, 2.4, 0.8,
            86400, 1, false, true, now(), now());

INSERT INTO ability_definitions (id,display_name,description,class_id,category,action_family,target_rule,formation_reach,
    commitment_milliseconds,recovery_milliseconds,cooldown_milliseconds,effects,can_be_interrupted,can_be_dodged,can_critical)
VALUES ('enemy_frostlight_smash', 'Frosthorn Smash', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_single','any',2000,0,0,'[]',false,false,false),
('enemy_frostlight_breath', 'Winter''s Breath', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_all','any',3000,0,0,'[]',false,false,false),
('enemy_frostlight_hooves', 'Frozen Hooves', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_all','any',2000,0,0,'[]',false,false,false),
('enemy_frostlight_despair', 'Bell of Despair', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_all','any',5000,0,0,'[]',true,false,false),
('enemy_frostlight_blizzard', 'Midnight Blizzard', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_all','any',3000,0,0,'[]',false,false,false),
('enemy_frostlight_shatter', 'Shatterfrost', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_all','any',3000,0,0,'[]',false,false,false),
('enemy_frostlight_chime', 'The Last Chime', 'Kragthorn, the Bellbreaker', 'enemy','special','mechanic','enemy_all','any',10000,0,0,'[]',false,false,false);

INSERT INTO companion_definitions (id,display_name,description,visual_asset_key,companion_role,is_combat_capable,
    is_starter,is_enabled,created_at,updated_at)
VALUES ('pip','Pip, the Mischievous Frostkid','A tiny goat with an ear for bells.','pet.pip','cosmetic',false,false,true,now(),now());
INSERT INTO item_definitions (id,name,description,item_type,category,icon_key,equipment_slot_type,minimum_class_level,
    avatar_overrides,rarity,stack_limit,is_unique,binding_rule,base_stats,is_tradeable,vendor_purchase_value,
    vendor_resale_basis_points,is_enabled,created_at,updated_at)
VALUES ('companion_pet_pip','Pip','A mischievous Frostkid.','companion','companions','companion.pet.pip','pet',1,
    '{}','epic',1,false,'bind_on_pickup','{}',false,NULL,0,true,now(),now()),
    ('world_boss_pet_cage_pip','Caged Pip','Open to collect Pip, the Mischievous Frostkid.','consumable','pet_cage',
    'companion.pet.pip',null,1,'{}','epic',1,false,'unbound','{}',true,null,0,true,now(),now());

DO $winter$
DECLARE authored integer;
BEGIN
WITH loot(class_id,name,style) AS (VALUES ('warrior', 'Band of the Winterguard', 'defensive'),
('paladin', 'Ring of the Sacred Hearth', 'defensive'),
('dark_knight', 'Blackfrost Signet', 'defensive'),
('hunter', 'Frosttrail Signet', 'offensive'),
('bard', 'Band of the Midnight Chime', 'offensive'),
('chloromancer', 'Evergreen Heartband', 'offensive'),
('mage', 'Ring of the Northern Lights', 'offensive'),
('priest', 'Halo of the First Snow', 'offensive'),
('necromancer', 'Band of the Silent Winter', 'offensive'),
('warlock', 'Ring of the Frozen Pact', 'offensive')), awarded AS (
INSERT INTO item_definitions (id,name,description,item_type,category,icon_key,equipment_slot_type,minimum_class_level,
    avatar_overrides,rarity,stack_limit,is_unique,binding_rule,base_stats,is_tradeable,vendor_resale_basis_points,
    is_enabled,created_at,updated_at)
SELECT 'frostlight_' || loot.class_id || '_ring',loot.name,
    'Frostlight Festival. Requires level 50 ' || replace(loot.class_id,'_',' ') || '.',
    base.item_type,base.category,base.icon_key,base.equipment_slot_type,50,base.avatar_overrides,'epic',1,false,'unbound',
    (SELECT jsonb_object_agg(stat.key,ceil(stat.value::numeric*1.12)) FROM jsonb_each_text(base.base_stats) AS stat),
    true,0,true,now(),now()
FROM loot JOIN item_definitions base ON base.id='crafted_blacksmithing_graveiron_' || loot.style || '_ring'
RETURNING id)
INSERT INTO item_definition_class_eligibility(item_definition_id,class_id,created_at,updated_at)
SELECT awarded.id,loot.class_id,now(),now() FROM awarded JOIN loot ON awarded.id='frostlight_' || loot.class_id || '_ring';
GET DIAGNOSTICS authored=ROW_COUNT;
IF authored<>10 THEN RAISE EXCEPTION 'Expected ten Frostlight rings'; END IF;
END;
$winter$;
""");
}
