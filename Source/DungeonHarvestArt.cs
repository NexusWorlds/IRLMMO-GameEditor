using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal static class DungeonHarvestArt
{
    // Keep the draft automatic. Only the exported copy needs a concrete atlas reference.
    internal static bool Automatic(DungeonObject o) =>
        o.Kind == DungeonObjectKind.Harvest && string.IsNullOrEmpty(o.AssetId);
    private static int Frame(DungeonObject o) =>
        string.Equals(o.Prize?.Profession, "mining", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
    internal static BitmapSource? Icon(DungeonObject o) => Automatic(o) ? Tiles.Value[Frame(o)] : null;

    private const int Size = 192;
    private static readonly Lazy<BitmapSource> Atlas = new(Render);
    private static readonly Lazy<BitmapSource[]> Tiles = new(() => Enumerable.Range(0, 2).Select(i =>
    {
        var tile = new CroppedBitmap(Atlas.Value, new Int32Rect(i * Size, 0, Size, Size));
        tile.Freeze();
        return (BitmapSource)tile;
    }).ToArray());

    // Use the same lossless source pixels as the two clients. Preserve the existing
    // generated atlas dimensions, mining first and herbalism second.
    private static BitmapSource Render()
    {
        var atlas = new WriteableBitmap(Size*2, Size, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[Size*Size*4];
        var names = new[] { "resource_node_ore.png", "resource_node_herb.png" };
        for (int index=0; index<names.Length; index++)
        {
            using var stream = typeof(DungeonHarvestArt).Assembly.GetManifestResourceStream(names[index])
                ?? throw new InvalidDataException("Missing resource node art " + names[index]);
            var source = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (source.PixelWidth!=Size || source.PixelHeight!=Size)
                throw new InvalidDataException("Resource node art must be 192 pixels square.");
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels,Size*4,0);
            atlas.WritePixels(new Int32Rect(index*Size,0,Size,Size),pixels,Size*4,0);
        }
        atlas.Freeze();
        return atlas;
    }

    internal static (DungeonAsset Asset, byte[] Data)? PrepareExport(DungeonDefinition map, JsonObject layout,
        IReadOnlyList<DungeonAsset> existing)
    {
        if (!map.Objects.Any(Automatic)) return null;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Atlas.Value));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        var bytes = stream.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var id = "harvest_" + hash[..16];
        while (existing.Any(a => a.Id == id || a.File.Equals(id+".png", StringComparison.OrdinalIgnoreCase)))
            id += "_";
        var rows = layout["objects"]!.AsArray();
        for (int i=0; i<map.Objects.Count; i++)
        {
            var obj = map.Objects[i];
            if (!Automatic(obj)) continue;
            var row = rows[i]!.AsObject();
            row["assetId"] = id;
            row["spriteIndex"] = Frame(obj);
        }
        return (new DungeonAsset(id, "Overworld harvest markers", id+".png", Size, Size, 2, 1, hash), bytes);
    }
}
