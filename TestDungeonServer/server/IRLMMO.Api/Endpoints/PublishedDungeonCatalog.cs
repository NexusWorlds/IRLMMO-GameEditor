using System.IO.Compression;
using System.Text;
using System.Text.Json;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Api.Endpoints;

internal sealed record DungeonPackage(string DungeonJson, string LinkedContentJson, IReadOnlyDictionary<string, byte[]> Assets);
internal sealed record PublishedDungeon(TestDungeonLayout Layout, string UnlockQuestId, string Description, DungeonPackage? Package)
{
    public string Id => Layout.Map.Id;
}

internal static class PublishedDungeonCatalog
{
    private const long MaxPackageBytes = 40 * 1024 * 1024;
    private static readonly Lazy<IReadOnlyList<PublishedDungeon>> Catalog = new(Load);

    public static IReadOnlyList<PublishedDungeon> All => Catalog.Value;

    internal static PublishedDungeon TestDungeon => All.Single(d => d.Id == TestDungeonLayout.Instance.Map.Id);

    private static PublishedDungeon[] Load()
    {
        var builtin = new PublishedDungeon(TestDungeonLayout.Instance, TavernQuestPolicy.ObjectiveKey,
            "Explore the gatehouse, find Phil Hartman, and defeat Bob to open the exit.", null);
        var assembly = typeof(PublishedDungeonCatalog).Assembly;
        var packages = new Dictionary<string, PublishedDungeon>(StringComparer.Ordinal) { [builtin.Id] = builtin };
        foreach (var resource in assembly.GetManifestResourceNames().Where(name =>
                     name.StartsWith("IRLMMO.Api.PublishedDungeons.", StringComparison.Ordinal) &&
                     name.EndsWith(".zip", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Sum(entry => entry.Length) > MaxPackageBytes)
                throw new InvalidDataException($"Published dungeon exceeds the package size limit: {resource}.");
            var map = Read(archive, "dungeon.json");
            var linked = Read(archive, "linked-content.json");
            var layout = TestDungeonLayout.ReadPackage(map, linked);
            if (string.IsNullOrWhiteSpace(layout.Map.Id) || string.IsNullOrWhiteSpace(layout.Map.Name)
                || layout.Map.MinimumRecommendedLevel < 1 || layout.Map.MaximumRecommendedLevel < layout.Map.MinimumRecommendedLevel)
                throw new InvalidDataException($"Invalid catalogue details for dungeon {resource}.");
            // Only the designated revision of the built-in map inherits the original Tavern gate.
            // Other private exports still require a real unlock quest.
            bool revision = resource == "IRLMMO.Api.PublishedDungeons.IRLMMOTestDungeon.zip";
            if (revision && layout.Map.Id != builtin.Id)
                throw new InvalidDataException("Test Dungeon revision has a different dungeon ID.");
            if (layout.Map.Id == builtin.Id && packages[builtin.Id].Package != null)
                throw new InvalidDataException("Multiple published versions of the Test Dungeon.");
            var key = revision && string.IsNullOrWhiteSpace(layout.Map.UnlockQuestId)
                ? builtin.UnlockQuestId : layout.Map.UnlockQuestId;
            if (string.IsNullOrWhiteSpace(key) || !WorldObjectiveCatalog.TryGet(key, out _))
                throw new InvalidDataException($"Publish a valid Unlock Quest before listing {layout.Map.Name}.");

            using var document = JsonDocument.Parse(map);
            var art = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var asset in document.RootElement.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("file").GetString()!;
                if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || name is "." or ".." || name.Contains('\\'))
                    throw new InvalidDataException("Invalid dungeon artwork filename.");
                if (!art.ContainsKey(name)) art.Add(name, Read(archive, "assets/" + name));
            }
            var package = new DungeonPackage(Encoding.UTF8.GetString(map), Encoding.UTF8.GetString(linked), art);
            packages[layout.Map.Id] = new(layout, key, revision && string.IsNullOrWhiteSpace(layout.Map.Description) ? builtin.Description : layout.Map.Description, package);
        }
        return packages.Values.OrderBy(dungeon => dungeon.Layout.Map.Name).ToArray();
    }

    private static byte[] Read(ZipArchive archive, string path)
    {
        using var entry = (archive.GetEntry(path) ?? throw new InvalidDataException($"Missing dungeon file {path}.")).Open();
        using var bytes = new MemoryStream();
        entry.CopyTo(bytes);
        return bytes.ToArray();
    }
}
