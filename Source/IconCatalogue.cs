using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace IRLMMO.GameEditor;

internal sealed class IconAsset(string key, string path)
{
    private ImageSource? thumbnail;
    private bool loaded;

    public string Key { get; } = key;
    public string Name { get; } = IconCatalogue.DisplayName(key);
    public string Category { get; } = IconCatalogue.Category(key);
    public string[] Keywords { get; } = IconCatalogue.Terms(key + " " + IconCatalogue.Category(key));
    public ImageSource? Thumbnail
    {
        get
        {
            if (!loaded)
            {
                thumbnail = LoadThumbnail(path);
                loaded = true;
            }
            return thumbnail;
        }
    }

    internal ImageSource? Artwork => LoadArtwork(path, 600);

    private static ImageSource? LoadThumbnail(string path) => LoadArtwork(path, 82);

    private static ImageSource? LoadArtwork(string path, int width)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                return AndroidVectorPreview.Load(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is IOException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException or System.Xml.XmlException)
        {
            return null;
        }
    }
}

internal sealed class IconCatalogue
{
    public const string All = "All icons";
    public static readonly string[] Categories =
        [All, "Weapons", "Armour & shields", "Jewellery", "Potions & food", "Crafting materials", "Tools",
         "Furniture", "Bags & chests", "Backgrounds", "Pets", "Abilities", "Interface", "Other"];

    private readonly IconAsset[] icons;
    private readonly Dictionary<string, IconAsset> keyed;
    private readonly Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<IconAsset> AllIcons => icons;
    internal IEnumerable<KeyValuePair<string,string>> Aliases => aliases;
    internal static IEnumerable<string> DrawableFiles(string androidDirectory)
    {
        var main = Path.Combine(androidDirectory, "app","src","main");
        return new[]{"res","res-catalogue"}.Select(dir=>Path.Combine(main,dir)).Where(Directory.Exists)
            .SelectMany(root=>Directory.EnumerateDirectories(root, "drawable*"))
            .OrderByDescending(directory => Path.GetFileName(directory) == "drawable-nodpi")
            .SelectMany(directory => Directory.EnumerateFiles(directory))
            .Where(file => Path.GetExtension(file).ToLowerInvariant() is ".png" or ".webp" or ".jpg" or ".jpeg" or ".xml");
    }

    public IconCatalogue(string androidDirectory)
    {
        var files=DrawableFiles(androidDirectory);
        icons = files.DistinctBy(file => Path.GetFileNameWithoutExtension(file), StringComparer.Ordinal)
            .Select(file => new IconAsset(Path.GetFileNameWithoutExtension(file), file))
            .OrderBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        keyed = icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
        var source = Path.Combine(androidDirectory, "app", "src", "main", "java", "com", "nexusworlds", "irlmmo");
        foreach (var resolverName in new[] { "InventoryIconResolver.kt", "TalentAbilityIconCatalog.kt", "CharacterSheetIconResolver.kt", "ResourceMarkerIconResolver.kt" })
        {
            var resolver = Path.Combine(source, resolverName);
            if (!File.Exists(resolver))
                continue;
            // The later blacksmithing map wins in the Android resolver.
            var code = File.ReadAllText(resolver);
            foreach (Match match in Regex.Matches(code, """^\s*"([^"]+)"\s+(?:to|->)\s+R\.drawable\.(\w+)""", RegexOptions.Multiline))
                aliases[match.Groups[1].Value] = match.Groups[2].Value;
        }
        var aliasFile=Path.Combine(androidDirectory,"app","src","main","res","values-nodpi","drawable_image_aliases.xml");
        if(File.Exists(aliasFile)){
            var shared=XDocument.Load(aliasFile).Descendants("item").Where(x=>(string?)x.Attribute("type")=="drawable" && x.Value.StartsWith("@drawable/"))
                .ToDictionary(x=>(string)x.Attribute("name")!,x=>x.Value["@drawable/".Length..],StringComparer.OrdinalIgnoreCase);
            foreach(var pair in shared)aliases[pair.Key]=pair.Value;
            foreach(var key in aliases.Keys.ToArray()){
                var target=aliases[key];
                for(int depth=0;depth<shared.Count && shared.TryGetValue(target,out var next);depth++)target=next;
                aliases[key]=target;
            }
        }
    }

    public IconAsset? Find(string key)
    {
        key = key.Trim();
        return keyed.GetValueOrDefault(key) ?? (aliases.TryGetValue(key, out var drawable) ? keyed.GetValueOrDefault(drawable) : null);
    }

    internal IconAsset? ForItem(Item item)
    {
        if (Find(item.IconKey) is { } exact)
            return exact;
        var kind = item.IconKey.Trim().ToLowerInvariant() switch
        {
            var key when key.StartsWith("inventory.material.") => "material",
            var key when key.StartsWith("inventory.consumable.") => "consumable",
            var key when key.StartsWith("inventory.quest.") => "quest",
            var key when key.StartsWith("inventory.recipe.") => "miscellaneous",
            var key when key.StartsWith("equipment.weapon.") => "weapon",
            var key when key.StartsWith("equipment.armor.") || key.StartsWith("equipment.crafted.") => "equipment",
            var key when key.StartsWith("companion.pet.") => "companion",
            var key when key.StartsWith("inventory.fallback.") => key["inventory.fallback.".Length..],
            "equipment.fallback.armor" => "equipment",
            _ => item.Category
        };
        kind = kind.Trim().ToLowerInvariant().Replace(' ', '_') switch
        {
            "materials" or "material" or "crafting_material" or "ore" => "material",
            "weapons" or "weapon" => "weapon",
            "equipment" or "armor" or "armour" => "equipment",
            "consumables" or "consumable" or "potion" or "food" => "consumable",
            "quest" or "quest_item" or "quest_items" => "quest",
            "companion" or "companions" or "pet" => "companion",
            _ => "miscellaneous"
        };
        return Find("icon_inventory_fallback_" + kind);
    }

    internal string KeyForDrawable(string drawable, string currentKey)
    {
        if (string.Equals(Find(currentKey)?.Key, drawable, StringComparison.OrdinalIgnoreCase))
            return currentKey;
        return aliases.FirstOrDefault(entry => string.Equals(entry.Value, drawable, StringComparison.OrdinalIgnoreCase)).Key ?? drawable;
    }

    public IReadOnlyList<IconAsset> Search(string category, string query)
    {
        var words = Terms(query);
        var group = icons.Where(icon => category == All || category == icon.Category);
        var aliasMatches = aliases.Where(entry => words.All(word => Terms(entry.Key).Any(term => term.Contains(word, StringComparison.Ordinal))))
            .Select(entry => entry.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return group.Where(icon => aliasMatches.Contains(icon.Key) ||
            words.All(word => icon.Keywords.Any(keyword => keyword.Contains(word, StringComparison.Ordinal))))
            .OrderByDescending(icon => words.Count(word => icon.Keywords.Contains(word, StringComparer.Ordinal)))
            .ThenByDescending(icon => words.Count(word => icon.Keywords.Any(keyword => keyword.StartsWith(word, StringComparison.Ordinal))))
            .ToArray();
    }

    public static string SuggestedCategory(string category, string slot, string name)
    {
        foreach (var hint in new[] { category, slot, name })
        {
            var match = Category(hint);
            if (match is not ("Other" or "Interface" or "Abilities"))
                return match;
        }
        return All;
    }

    public static string Category(string value)
    {
        var tokens = Terms(value);
        bool Has(params string[] words) => words.Any(tokens.Contains);
        if (Has("companion", "companions", "pet", "pets"))
            return "Pets";
        if (Has("ability", "talent"))
            return "Abilities";
        if (Has("furniture", "furnishing", "furnishings", "chair", "table", "rug", "bed", "wardrobe"))
            return "Furniture";
        if (Has("material", "materials", "crafting", "supply", "supplies", "ore", "ingot", "thread", "fabric", "fragment", "herb", "gemstone", "hide", "stave", "hilt", "fittings"))
            return "Crafting materials";
        if (Has("potion", "potions", "food", "drink", "elixir", "tonic", "draught", "consumable", "consumables"))
            return "Potions & food";
        if (Has("tool", "tools", "sickle", "pickaxe", "fishing", "hatchet", "hammer") && !Has("warhammer"))
            return "Tools";
        if (Has("armour", "armor", "shield", "shields", "chest", "feet", "hands", "head", "legs", "boot", "boots", "helmet", "gloves", "breastplate", "robe", "cape", "cloak"))
            return "Armour & shields";
        if (Has("jewellery", "jewelry", "ring", "rings", "earring", "necklace", "pendant", "amulet", "trinket", "accessory"))
            return "Jewellery";
        if ((Has("main", "off") && Has("hand")) || Has("weapon", "weapons", "sword", "swords", "axe", "blade", "dagger", "bow", "crossbow", "wand", "staff",
            "mace", "spear", "lute", "grimoire", "warhammer", "mainhand", "offhand", "greatsword", "longsword"))
            return "Weapons";
        if (Has("hud", "ui", "ic", "button", "map", "quest", "navigation", "avatar", "menu"))
            return "Interface";
        return "Other";
    }

    public static string DisplayName(string key)
    {
        var terms = Terms(key);
        var compact = terms.SkipWhile(term => term is "icon" or "irlmmo" or "inventory" or "equipment" or "fantasy" or "bs" or "lw" or "home");
        var text = string.Join(' ', compact);
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.Length == 0 ? key.Replace('_', ' ') : text);
    }

    internal static string[] Terms(string value) =>
        value.ToLowerInvariant().Split([' ', '_', '-', '.', '/', ',', ':', '&'], StringSplitOptions.RemoveEmptyEntries);
}
