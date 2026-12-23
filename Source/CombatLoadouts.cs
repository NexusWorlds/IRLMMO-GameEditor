namespace IRLMMO.GameEditor;

// Example builds only. Android resolves real slots through the active loadout.
// Art keys follow TalentAbilityIconCatalog and the packaged drawable aliases.
internal sealed partial class CombatCanvas
{
    internal record SampleAbility(string Id,string Label,string Art);
    private static readonly Dictionary<string,SampleAbility[]> Samples=new(){
        ["hunter"]=[
            new("hunter_read_the_sign","Read","ability_hunter_read_the_sign"),
            new("hunter_take_the_gap","Gap","ability_hunter_take_the_gap"),
            new("hunter_snareline","Snare","ability_hunter_snareline"),
            new("hunter_pet_commands","Pet","ability_art_paw"),
            new("hunter_trick_shot","Trick","ability_art_hunter_trick_shot"),
            new("hunter_loose_arrow","Arrow","ability_hunter_loose_arrow")],
        ["bard"]=[
            new("bard_root_note","Root","ability_bard_root_note"),
            new("bard_third_note","Third","ability_bard_third_note"),
            new("bard_fifth_note","Fifth","ability_bard_fifth_note"),
            new("bard_shift_the_harmony","Shift","ability_bard_shift_the_harmony"),
            new("","Empty",""),
            new("bard_loose_strum","Strum","ability_bard_loose_strum")],
        ["chloromancer"]=[
            new("chloromancer_briar_burst","Briar","ability_hunter_snareline"),
            new("chloromancer_overgrowth","Grow","ability_art_growing_vines"),
            new("chloromancer_thorn_lance","Thorn","ability_art_thorn_blade"),
            new("chloromancer_green_mend","Mend","ability_priest_mend_green"),
            new("chloromancer_canopy_pulse","Canopy","ability_art_canopy"),
            new("chloromancer_seed_dart","Dart","ability_art_leaf_dart")],
        ["dark_knight"]=[
            new("dark_knight_blackened_edge","Edge","ability_art_dark_axe"),
            new("dark_knight_gloom_strike","Gloom","ability_necromancer_death_knell_violet"),
            new("dark_knight_sever","Sever","ability_art_bloody_axe"),
            new("dark_knight_contain","Contain","ability_art_dark_shackles"),
            new("dark_knight_corrupting_strength","Power","ability_art_weapon_grip"),
            new("dark_knight_dark_slash","Slash","ability_art_dark_sword")],
        ["mage"]=[
            new("mage_draw_cinder","Cinder","ability_mage_draw_cinder"),
            new("mage_draw_rime","Rime","ability_mage_draw_rime"),
            new("mage_knot_the_weave","Knot","ability_mage_knot_the_weave"),
            new("mage_stillglass_ward","Ward","ability_mage_stillglass_ward"),
            new("mage_echo_the_thread","Echo","ability_mage_echo_the_thread"),
            new("mage_wandlight","Light","ability_mage_wandlight")],
        ["necromancer"]=[
            new("necromancer_soul_spear","Spear","ability_necromancer_soul_spear_violet"),
            new("necromancer_death_knell","Knell","ability_necromancer_death_knell_violet"),
            new("necromancer_grave_chill","Chill","ability_mage_draw_rime"),
            new("necromancer_bone_ward","Ward","ability_necromancer_bone_ward_violet"),
            new("necromancer_command_undead","Orders","ability_necromancer_command_undead_violet"),
            new("necromancer_grave_bolt","Bolt","ability_mage_wandlight")],
        ["paladin"]=[
            new("paladin_valiant_strike","Valiant","ability_warrior_measured_cut"),
            new("paladin_guardians_verdict","Verdict","ability_art_war_hammer"),
            new("paladin_judgment_of_dawn","Dawn","ability_priest_searing_light_yellow"),
            new("paladin_aegis_ward","Aegis","ability_warrior_iron_turn"),
            new("paladin_renewing_light","Renew","ability_paladin_renewing_light_owner"),
            new("paladin_steady_strike","Steady","ability_paladin_steady_strike_owner")],
        ["priest"]=[
            new("priest_smite","Smite","ability_priest_smite_yellow"),
            new("priest_mend","Mend","ability_priest_mend_green"),
            new("priest_searing_light","Light","ability_priest_searing_light_yellow"),
            new("priest_blessing_of_resolve","Bless","ability_priest_blessing_green"),
            new("priest_revive","Revive","ability_priest_revive_green"),
            new("priest_guiding_spark","Spark","ability_priest_guiding_spark_yellow")],
        ["warlock"]=[
            new("warlock_demons_tithe","Tithe","ability_necromancer_soul_siphon_violet"),
            new("warlock_dreadflow","Flow","ability_necromancer_death_knell_violet"),
            new("warlock_veinburn","Burn","ability_art_blood_drops"),
            new("warlock_command_demon","Demon","ability_necromancer_command_undead_violet"),
            new("warlock_lifepledge","Pledge","ability_art_warlock_lifepledge"),
            new("warlock_dread_spark","Spark","ability_necromancer_soul_spear_violet")],
        ["warrior"]=[
            new("warrior_measured_cut","Cut","ability_warrior_measured_cut"),
            new("warrior_iron_turn","Turn","ability_warrior_iron_turn"),
            new("warrior_call_the_line","Call","ability_warrior_call_the_line"),
            new("warrior_break_step","Break","ability_warrior_break_step"),
            new("warrior_hold_the_line","Hold","ability_art_protective_dome"),
            new("warrior_plain_measure","Plain","ability_warrior_plain_measure")]
    };
    internal static int CombatOrder(string classId,string abilityId){
        int index=Array.FindIndex(Samples.GetValueOrDefault(classId)??[],a=>a.Id==abilityId);
        return index<0?int.MaxValue:index;
    }
    internal static string? CombatLabel(string classId,string abilityId)=>
        Samples.GetValueOrDefault(classId)?.FirstOrDefault(a=>a.Id==abilityId)?.Label;
    internal TutorialCourse? TutorialCourse;
    internal LessonState? TutorialState;
    internal int TutorialSlot=-1;
    internal string TutorialEvent="";
    internal SampleAbility Equipped(int slot)=>slot<6 && TutorialCourse?.Moves[slot].Id=="bard_phrasebook"?new("","Empty",""):
        slot<6 && TutorialCourse is {} course
        ?new(course.Moves[slot].Id,CombatLabel(course.Id,course.Moves[slot].Id)??course.Moves[slot].Name.Split(' ')[0],SkillBuild.Profiles.First(x=>x.Id==course.Id).Abilities.FirstOrDefault(a=>a.Id==course.Moves[slot].Id)?.Icon??Samples[course.Id][slot].Art)
        :slot>=6
        ?new(slot==6?"consumable":"retreat",CombatBindings.Labels[slot],CombatBindings.Icons[slot])
        :Samples[Class.Id][SampleSlot(slot)];
}

