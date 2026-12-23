using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal static class PetCatalogue
{
    private static Stream Resource(string name) =>
        typeof(PetCatalogue).Assembly.GetManifestResourceStream("IRLMMO.GameEditor." + name)
        ?? throw new InvalidDataException($"Missing {name}.");

    private static Item[] LoadItems()
    {
        using var stream = Resource("PetItems.json");
        return JsonSerializer.Deserialize<Item[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static readonly Item[] Defaults = LoadItems();
    private static readonly Item[] Pets = Defaults.Where(x => x.Category == "companions").ToArray();
    internal static IEnumerable<string> Names => Pets.Select(x => x.Name);

    // Older snapshots predate the companion migration. Add matching copies to
    // both sides so opening one never generates 90 unrelated export changes.
    internal static void IncludeDefaults(ContentSnapshot baseline, ContentSnapshot working)
    {
        var known = baseline.Items.Concat(working.Items).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in Defaults)
        {
            if (!known.Add(item.Id)) continue;
            baseline.Items.Add((Item)ContentFiles.CopyRecord(item));
            working.Items.Add((Item)ContentFiles.CopyRecord(item));
        }
    }

    private static readonly Lazy<Dictionary<string, ImageSource>> Portraits = new(() =>
    {
        using var stream = Resource("PetPortraits.png");
        var sheet = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var result = new Dictionary<string, ImageSource>();
        for (int i = 0; i < Pets.Length; i++)
        {
            var crop = new CroppedBitmap(sheet, new Int32Rect(i % 9 * 128, i / 9 * 128, 128, 128));
            crop.Freeze();
            result["cosmetic_" + Pets[i].IconKey["companion.pet.".Length..]] = crop;
        }
        return result;
    });

    internal static void AddPreviewArt(Dictionary<string, ImageSource> art)
    {
        foreach (var pair in Portraits.Value)
            art.TryAdd(pair.Key, pair.Value);
    }
}
