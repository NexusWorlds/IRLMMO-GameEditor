namespace IRLMMO.Core.Gameplay;

// These companions are available to content authors independently of
// village offers and the default world boss reward pools.
public static class LayerLabPetPacks
{
    public static IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["acorn"] = "Acorn",
        ["baby_dragon"] = "Baby Dragon",
        ["balloon_dog"] = "Balloon Dog",
        ["bee"] = "Bee",
        ["black_cat"] = "Black Cat",
        ["bunny"] = "Bunny",
        ["cannon"] = "Cannon",
        ["chicken"] = "Chicken",
        ["crab"] = "Crab",
        ["crow"] = "Crow",
        ["crystal"] = "Crystal",
        ["dove"] = "Dove",
        ["dunk"] = "Dunk",
        ["egg_flower"] = "Egg Flower",
        ["feather"] = "Feather",
        ["fire"] = "Fire",
        ["frog"] = "Frog",
        ["gingerbrute"] = "Gingerbrute",
        ["griffin"] = "Griffin",
        ["hand"] = "Hand",
        ["hedgehog"] = "Hedgehog",
        ["ice_cream"] = "Ice Cream",
        ["imp"] = "Imp",
        ["lollipop"] = "Lollipop",
        ["mushroom"] = "Mushroom",
        ["pencil"] = "Pencil",
        ["phoenix"] = "Phoenix",
        ["pigeon"] = "Pigeon",
        ["pillow_ghost"] = "Pillow Ghost",
        ["pink_rabbit"] = "Pink Rabbit",
        ["pink_unicorn"] = "Pink Unicorn",
        ["poo"] = "Poo",
        ["quik_kiki"] = "Quik Kiki",
        ["rainbow_cloud"] = "Rainbow Cloud",
        ["reaper"] = "Reaper",
        ["rock_rock"] = "Rock Rock",
        ["sheep"] = "Sheep",
        ["slime"] = "Slime",
        ["slime_2"] = "Slime 2",
        ["smoke"] = "Smoke",
        ["snail"] = "Snail",
        ["spaceship"] = "Spaceship",
        ["spellbook"] = "Spellbook",
        ["storm_cloud"] = "Storm Cloud",
        ["sunflower"] = "Sunflower",
    };

    public static string ClientArt(string key) => key == "pet.gingerbrute.buttons" ? "pet.gingerbrute" : key;

    public static string CageId(string id) => "world_boss_pet_cage_" + id;

    private static readonly Dictionary<string, string> Cages =
        Names.Keys.ToDictionary(CageId, id => id, StringComparer.Ordinal);

    public static string? CompanionForCage(string itemId) =>
        itemId == "festival_gift_lollipop" ? "lollipop" :
        itemId == "festival_gift_crystal" ? "crystal" :
        itemId == CageId("buttons") ? "buttons" : Cages.GetValueOrDefault(itemId);
}
