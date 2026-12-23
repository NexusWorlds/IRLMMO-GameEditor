using System.Text.Json;
using IRLMMO.Core.Combat;

namespace IRLMMO.Core.Gameplay;

public static class EnemyLootProfileCatalog
{
    private static readonly Lazy<IReadOnlyDictionary<string, EnemyLootEntry[]>> Entries = new(Load);

    public static IReadOnlyDictionary<string, EnemyLootEntry[]> Profiles => PublishedWorld.Current.EffectiveLoot ?? Entries.Value;
    internal static IReadOnlyDictionary<string, EnemyLootEntry[]> Bundled => Entries.Value;

    private static IReadOnlyDictionary<string, EnemyLootEntry[]> Load()
    {
        using var stream = typeof(EnemyLootProfileCatalog).Assembly
            .GetManifestResourceStream("IRLMMO.Core.Gameplay.EnemyLootOverrides.json");
        return stream is null ? new Dictionary<string, EnemyLootEntry[]>() : Read(stream);
    }

    public static IReadOnlyDictionary<string, EnemyLootEntry[]> Read(Stream stream)
    {
        var profiles = JsonSerializer.Deserialize<Dictionary<string, EnemyLootEntry[]>>(
            stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Missing authored enemy loot profiles.");
        foreach (var (id, loot) in profiles)
            if (string.IsNullOrWhiteSpace(id) || loot is null || loot.Any(entry => entry is null || !entry.IsValid()))
                throw new InvalidDataException($"Invalid enemy loot profile for {id}.");
        return profiles;
    }
}
