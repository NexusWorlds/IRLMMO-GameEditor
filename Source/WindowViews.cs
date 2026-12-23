namespace IRLMMO.GameEditor;

internal static partial class WindowViews
{
    internal static readonly Dictionary<string,(string Label,string Value)> Fields = new(){
        ["sheet.primary.strength"]=("Strength","62"),
        ["sheet.primary.agility"]=("Agility","147"),
        ["sheet.primary.stamina"]=("Stamina","124"),
        ["sheet.primary.intellect"]=("Intellect","48"),
        ["sheet.primary.spirit"]=("Spirit","54"),
        ["sheet.primary.defense"]=("Defense","96"),
        ["sheet.combat.maximum_health"]=("Maximum Health","1,840"),
        ["sheet.combat.maximum_mana"]=("Maximum Mana","860"),
        ["sheet.combat.attack_power"]=("Attack Power","264"),
        ["sheet.combat.spell_power"]=("Spell Power","98"),
        ["sheet.combat.armor"]=("Armor","471"),
        ["sheet.combat.critical_strike"]=("Critical Strike","19.4%"),
        ["sheet.combat.hit_chance"]=("Hit Chance","95%"),
        ["sheet.combat.dodge"]=("Dodge","12.8%"),
        ["sheet.combat.parry"]=("Parry","5.0%"),
        ["sheet.combat.block"]=("Block","0%"),
        ["sheet.combat.haste"]=("Haste","8.4%"),
        ["sheet.combat.healing_power"]=("Healing Power","86"),
        ["sheet.combat.mana_regeneration"]=("Mana Regeneration","12.5"),
        ["sheet.development.development_level"]=("Development Level","48"),
        ["sheet.development.current_effective_level"]=("Current Effective Level","48"),
        ["sheet.development.active_class"]=("Active Class","Hunter"),
        ["sheet.classes.current_class"]=("Current Class","Hunter"),
        ["sheet.classes.level"]=("Level","48"),
        ["sheet.classes.total_class_exp"]=("Total Class EXP","183,420"),
        ["sheet.classes.unspent_progression_points"]=("Unspent Progression Points","3")
    };
    internal static readonly string[] Inventory = ["Inventory","Item details","Discard","Important item warning","Permanent discard","Cannot discard","Compare equipment","Compare companion","Choose ring slot","Compare Ring 1","Compare Ring 2","Comparison unavailable","Summon World Boss","Cannot use item","Consumable used","Inventory · Loading","Inventory · Offline","Inventory · Error"];
    internal static readonly string[] Character = ["Avatar & Gear","Primary Stats","Combat Stats","Progression","Equipped item","Empty slot","Class progression","Switch class","Class not changed","Class result unconfirmed","Switch saved for retry","Switch result unconfirmed","Character · Loading","Character · Offline","Character · Error"];
}
