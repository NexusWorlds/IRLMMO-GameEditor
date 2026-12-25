using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IRLMMO.GameEditor;

internal enum DungeonRepeatAxis { Both, Horizontal, Vertical }

// Built-in presets live outside the working draft. Only a placed copy belongs
// to a project and uses the standard dungeon export format.
internal sealed record DungeonMapPack(DungeonArtSheet Sheet, DungeonTileFamily[] Families, DungeonDefinition[] Prefabs);

internal sealed record DungeonTileFamily(string Category, string Name, int[] Frames, int[][]? Pattern = null,
    bool SmartWall = false, DungeonWallProfile? WallProfile = null, bool SmartPerimeter = false,
    DungeonCell[]? Passage = null, bool Placeable = false, bool BlocksMovement = false, DungeonLayer? PreferredLayer = null,
    DungeonRepeatAxis RepeatAxis = DungeonRepeatAxis.Both, bool ImpassableTerrain = false, bool WalkableSurface = false,
    DungeonFrontWallProfile? FrontWall = null, TerrainSettings? Terrain = null)
{
    internal bool HasWallProfile => WallProfile is not null || FrontWall is not null;
    internal DungeonAsset? PaletteArtwork { get; init; }
    internal DungeonTileFamily? FillPattern { get; init; }
    internal DungeonArtSheet? AnimatedSheet { get; init; }
}

internal sealed record DungeonArtSheet(string Pack, string Series, string Name, string Path, int Width, int Height,
    int Columns, int Rows, string Sha256, int[] Frames)
{
    private static readonly Regex Color = new(@"Color([23])$", RegexOptions.CultureInvariant);
    internal string BaseSeries => Color.Replace(Series, "");
    internal int ColorNumber => Color.Match(Series) is { Success: true } match ? match.Groups[1].Value[0] - '0' : 1;
    internal bool IsBaseArtwork => BaseSeries is "Dungeon" or "TownInterior" or "Town" or "Grassland";
    internal string Label => $"{BaseSeries}{(Color.Match(Series) is { Success: true } match ? $" palette {match.Groups[1].Value}" : "")} · {Width}px";
    internal DungeonAsset Asset => new($"{Sha256}_{Width}x{Height}", Name, Sha256 + ".png", Width, Height, Columns, Rows, Sha256);
    public Dictionary<int,DungeonAnimation>? Sequences {get;init;}

    internal DungeonAnimation? AnimationFor(int frame)
    {
        if(Sequences?.TryGetValue(frame,out var sequence)==true) return sequence;
        var (first, offsets, duration) = BaseSeries switch
        {
            "Flame" => (0, new[] { 0, 1, 2, 3, 4, 5 }, 105),
            "Water" => (frame % 64, new[] { 0, 64, 128, 192 }, 180),
            "WaterAnimation" => (frame % 24, new[] { 0, 24, 48, 72 }, 170),
            "Waterfall" => (frame % 48 / 16 * 16 + frame % 4, new[] { 0, 4, 8, 12, 48, 52, 56, 60 }, 100),
            _ => (-1, Array.Empty<int>(), 0)
        };
        return duration == 0 ? null : new(duration, offsets.Select(offset => first + offset).ToArray());
    }
}

internal sealed class DungeonArtLibrary
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, DungeonArtSheet> byAsset;
    private readonly Dictionary<string, DungeonTileFamily[]> families;
    internal IReadOnlyList<DungeonArtSheet> Sheets { get; }
    internal Dictionary<DungeonDefinition,DungeonAsset> Presets {get;}=new();

    internal DungeonArtLibrary(string root)
    {
        Sheets = File.Exists(Path.Combine(root, "dungeon-art-sheets.json"))
            ? JsonSerializer.Deserialize<DungeonArtSheet[]>(File.ReadAllText(Path.Combine(root, "dungeon-art-sheets.json")), Json) ?? []
            : [];
        families = File.Exists(Path.Combine(root, "dungeon-tile-families.json"))
            ? JsonSerializer.Deserialize<Dictionary<string, DungeonTileFamily[]>>(
                File.ReadAllText(Path.Combine(root, "dungeon-tile-families.json")), Json) ?? []
            : [];
        var packs=Path.Combine(root,"MapPacks");
        if(Directory.Exists(packs))
        foreach(var file in Directory.EnumerateFiles(packs,"*.map-pack.json").Order(StringComparer.Ordinal)){
            var pack=JsonSerializer.Deserialize<DungeonMapPack>(File.ReadAllText(file),Json)
                ?? throw new InvalidDataException($"Empty map pack {file}");
            var sheet=pack.Sheet;
            var asset=sheet.Asset;
            if(sheet.Frames.Any(i=>i<0||i>=asset.Count) ||
               sheet.Sequences?.Any(p=>p.Key<0||p.Key>=asset.Count||!p.Value.IsValid(asset.Count))==true)
                throw new InvalidDataException($"Invalid artwork index in {file}");
            families.Add($"{sheet.Pack}/{sheet.BaseSeries}",pack.Families);
            Sheets=[..Sheets,sheet];
            foreach(var p in pack.Prefabs)Presets.Add(p,asset);
        }
        byAsset = Sheets.DistinctBy(sheet => sheet.Asset.Id).ToDictionary(sheet => sheet.Asset.Id, StringComparer.Ordinal);
    }

    internal DungeonArtSheet? Sheet(string id) => byAsset.GetValueOrDefault(id);

    internal static string? Locate(DungeonArtSheet sheet, IEnumerable<string> roots) =>
        roots.Select(root => Path.Combine(root, sheet.Path)).FirstOrDefault(File.Exists);

    internal IEnumerable<DungeonTileFamily> Families(DungeonAsset asset)
    {
        if (Sheet(asset.Id) is not { } sheet)
        {
            yield return new("Custom", asset.Count == 1 ? "Single image" : "Imported sheet", Enumerable.Range(0, asset.Count).ToArray(),
                Terrain: new(Fills:[0], Chance:0));
            yield break;
        }

        if (sheet.BaseSeries == "Shadows")
        {
            // These cast down and right. Grassland has a rounded tree shadow instead.
            int[][] shade = sheet.Pack switch
            {
                "Grassland" => [[0,1,2],[8,9,10],[16,17,18]],
                "Town" => [[0,2,1],[0,2,1],[12,9,10]],
                _ => [[0,0,1],[0,0,1],[9,9,10]]
            };
            yield return new("Shadows", "Shadow edges and corners", sheet.Frames, shade,
                SmartPerimeter:true, PreferredLayer:DungeonLayer.Shadows, Terrain:new(WideBank:true));
            yield break;
        }

        var configured = families.GetValueOrDefault($"{sheet.Pack}/{sheet.BaseSeries}") ?? [];
        var remaining = sheet.Frames.ToHashSet();
        foreach (var family in configured)
        {
            var available = family.Frames.Where(sheet.Frames.Contains).ToArray();
            if (available.Length == 0)
                continue;
            var pattern = family.Pattern?.Select(row => row.Select(index => sheet.Frames.Contains(index) ? index : -1).ToArray()).ToArray();
            remaining.ExceptWith(available);
            var detail = family.Terrain?.PatternVariation is string name
                ? configured.FirstOrDefault(other => other.Name == name && other.Pattern is { Length: > 0 } rows &&
                    rows[0].Length > 0 && rows.All(row => row.Length == rows[0].Length && row.All(sheet.Frames.Contains)))
                : null;
            yield return family with { Frames = available, Pattern = pattern, FillPattern = detail,
                AnimatedSheet = sheet.AnimationFor(available[0]) != null ? sheet : null };
        }

        var animation = sheet.AnimationFor(sheet.Frames[0]);
        if (animation is not null)
        {
            var variants = remaining.Where(index => sheet.AnimationFor(index)?.Frames[0] != index).Order().ToArray();
            if (variants.Length > 0)
                yield return new("Effects", "Animation frames", variants);
            remaining.ExceptWith(variants);
        }
        if (remaining.Count > 0)
            yield return new(animation is null ? "Decor" : "Effects", "Additional pieces", remaining.Order().ToArray());
    }
}
