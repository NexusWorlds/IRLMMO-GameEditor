namespace IRLMMO.GameEditor;

internal static partial class ExportInstructions
{
    private static Route ClassTarget(RecordChange change, string? field, string selector) =>
        field is "primaryAffinity" or "primaryGrowthStatOne" or "primaryGrowthStatTwo"
            ? Code(Gameplay + "CharacterPrimaryStatPolicy.cs", "Profiles", "Apply the edited affinity to this class's profile.",
                "Verify the level 1 primary stats and the affinity total.", selector)
            : field == "combatCoefficients"
            ? Code(Combat + "CombatClassCoefficientCatalog.cs", "Profiles", "Apply the edited combat coefficients to this class's profile.",
                "Compare the server's derived stats for the class.", selector)
            : Data(change, "CharacterProgressionModelConfiguration.cs", "ClassDefinitionEntity", "class_definitions", selector,
            field switch
            {
                "name" => "name",
                "description" => "description",
                "role" => "role",
                "baseStats" => "base_stats",
                "isStartingClass" => "is_starting_class",
                "isEnabled" => "is_enabled",
                _ => null
            });

    private static Route ClassAbilityTarget(RecordChange change, string? field, string selector)
    {
        var source = Text(Property(change.Before ?? change.After, "catalogSource"));
        if (source is not null)
            return Code(Combat + source + ".cs", source, "Apply the listed edits to this ability's built-in definition.",
                "Pull current content and verify this ability, then test it with the affected class.", selector);

        return Data(change, "CombatModelConfiguration.cs", "AbilityDefinitionEntity", "ability_definitions", selector,
            field switch
            {
                "name" => "display_name",
                "description" => "description",
                "iconKey" => "icon_key",
                "audioKey" => "audio_key",
                "acquisitionSource" => "acquisition_source",
                "category" => "category",
                "actionFamily" => "action_family",
                "targetRule" => "target_rule",
                "formationReach" => "formation_reach",
                "commitmentMilliseconds" => "commitment_milliseconds",
                "recoveryMilliseconds" => "recovery_milliseconds",
                "cooldownMilliseconds" => "cooldown_milliseconds",
                "resourceCost" => "resource_cost",
                "isFallback" => "is_fallback",
                "isEnabled" => "is_enabled",
                "unlockLevel" => "unlock_level",
                "maxRank" => "max_rank",
                "canBeInterrupted" => "can_be_interrupted",
                "canBeDodged" => "can_be_dodged",
                "canCritical" => "can_critical",
                "effects" => "effects",
                "statusTags" => "status_tags",
                "prerequisites" => "prerequisites",
                "classEngineRules" => "class_engine_rules",
                "mentorRules" => "mentor_rules",
                "animationKeys" => "animation_keys",
                "aiProfile" => "ai_profile",
                _ => null
            },
            apply: "Compare the live value with before, then prepare a guarded migration for the listed ability fields. Store JSON fields as JSON values and advance the definition version when applying the change.");
    }
}
