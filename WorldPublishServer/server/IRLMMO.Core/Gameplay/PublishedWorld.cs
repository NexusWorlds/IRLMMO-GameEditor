using System.Text.Json;
using System.Text.Json.Serialization;
using IRLMMO.Authoring;
using IRLMMO.Core.Combat;

namespace IRLMMO.Core.Gameplay;

// The server stores only authored overrides. New bundled defaults continue to apply to untouched records.
public sealed class PublishedWorld
{
    public sealed record QuestEdit(string? Name=null, string? Description=null, long? Experience=null, int? Count=null)
    {
        public WorldObjectiveDefinition Apply(WorldObjectiveDefinition source) => source with
        {
            Title = Name ?? source.Title,
            Description = Description ?? source.Description,
            RewardClassExperience = Experience ?? source.RewardClassExperience,
            RequiredCount = Count ?? source.RequiredCount
        };
    }

    public Dictionary<string, QuestEdit> Quests { get; init; } = new();
    public Dictionary<string, decimal> Settings { get; init; } = new();
    public Dictionary<string, EnemyLootEntry[]> Loot { get; init; } = new();
    public List<Award>? Awards { get; set; }
    [JsonIgnore] public IReadOnlyDictionary<string,EnemyLootEntry[]>? EffectiveLoot { get; private set; }
    private static PublishedWorld current = new();
    public static PublishedWorld Current => Volatile.Read(ref current);
    public static decimal Value(string key, decimal fallback) => Current.Settings.GetValueOrDefault(key, fallback);

    private static readonly Lazy<List<Award>> Bundled = new(() =>
    {
        using var stream=typeof(Award).Assembly.GetManifestResourceStream("IRLMMO.Core.Progression.Achievements.json");
        if(stream==null)return [];
        return Award.Validate(JsonSerializer.Deserialize<List<Award>>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Empty achievements catalogue."));
    });
    [JsonIgnore] public List<Award> ActiveAwards => Awards ?? Bundled.Value;

    public void Prepare()
    {
        if (Awards != null) Awards = Award.Validate(Awards);
        var profiles = new Dictionary<string,EnemyLootEntry[]>(EnemyLootProfileCatalog.Bundled);
        foreach (var (id, entries) in Loot)
        {
            if (entries.Length == 0) profiles.Remove(id);
            else profiles[id] = entries;
        }
        EffectiveLoot = profiles;
    }

    public void Activate()
    {
        if (EffectiveLoot == null) throw new InvalidOperationException("Prepare the catalogue before activation.");
        WorldObjectiveCatalog.ActivateWorld(this, () => Volatile.Write(ref current, this));
    }
}
