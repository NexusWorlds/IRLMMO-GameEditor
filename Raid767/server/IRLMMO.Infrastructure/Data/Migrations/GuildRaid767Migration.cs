namespace IRLMMO.Infrastructure.Data.Migrations;

public static class GuildRaid767Migration
{
    public static readonly DatabaseMigrationDefinition Definition = new(
        "20261222_767_guild_guardian_bloom", "Register Packing Snow for the guild guardian rotation",
        """
-- Kragthorn recorded Bloom as a healing event. The guardian also commits it
-- as an action, which must resolve to an ability_definitions row.
INSERT INTO ability_definitions
    (id, display_name, description, class_id, category, action_family, target_rule, formation_reach,
     commitment_milliseconds, recovery_milliseconds, cooldown_milliseconds, effects,
     can_be_interrupted, can_be_dodged, can_critical)
VALUES ('enemy_frostlight_bloom', 'Packing Snow', 'The guild guardian packs snow to restore its health.',
        'enemy', 'special', 'mechanic', 'self', 'any', 4000, 0, 0, '[]', false, false, false)
ON CONFLICT (id) DO NOTHING;

DO $guardian$
DECLARE missing text;
BEGIN
    SELECT string_agg(required.id, ', ' ORDER BY required.id) INTO missing
    FROM (VALUES ('enemy_frostlight_smash'), ('enemy_frostlight_chime'),
                 ('enemy_frostlight_hooves'), ('enemy_frostlight_blizzard'),
                 ('enemy_frostlight_bloom')) AS required(id)
    WHERE NOT EXISTS (SELECT 1 FROM ability_definitions a WHERE a.id = required.id);
    IF missing IS NOT NULL THEN
        RAISE EXCEPTION 'Missing guild guardian abilities after Frostlight migration: %', missing;
    END IF;
END;
$guardian$;
""");
}
