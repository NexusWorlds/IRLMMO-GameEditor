using System.Text.Json;
using System.Text.Json.Serialization;
using IRLMMO.Authoring;
using IRLMMO.Core.Combat;

namespace IRLMMO.Core.Gameplay;

// The server stores only authored overrides. New bundled defaults continue to apply to untouched records.
public sealed class PublishedWorld
{
    public Dictionary<string,WorldObjectiveDefinition> CreatedQuests { get; init; } = new();
    public HashSet<string> Withdrawn { get; init; } = new();

    public sealed record QuestEdit(string? Name=null, string? Description=null, long? Experience=null, int? Count=null,
        string? Category=null, int? Level=null, bool? Mail=null, string? Cadence=null, string? Rotation=null,
        string? Giver=null, string? Receiver=null, string? ReceiverName=null, int? ClassLevel=null,
        int? AnyLevel=null, int? ProfessionLevel=null, Dictionary<string,int>? Ingredients=null,
        Dictionary<string,int>? Rewards=null)
    {
        public WorldObjectiveDefinition Apply(WorldObjectiveDefinition source)
        {
            var ingredients = Ingredients == null ? source.RequiredItems : source.RequiredItems?.Select(i =>
                Ingredients.TryGetValue(i.ItemDefinitionId,out var qty) ? i with { Quantity=qty } : i).ToArray();
            var rotation = Rotation ?? source.Schedule?.RotationGroup;
            var schedule = (Cadence ?? source.Schedule?.Cadence.ToString() ?? "Once") switch
            {
                "Once" => null,
                "Daily" => new WorldObjectiveSchedule(WorldObjectiveCadence.Daily, string.IsNullOrEmpty(rotation) ? null : rotation),
                "Weekly" => new WorldObjectiveSchedule(WorldObjectiveCadence.Weekly, string.IsNullOrEmpty(rotation) ? null : rotation),
                _ => throw new InvalidDataException("Unknown quest schedule.")
            };
            return source with
            {
                Title = Name ?? source.Title, Description = Description ?? source.Description,
                RewardClassExperience = Experience ?? source.RewardClassExperience,
                RequiredCount = Ingredients != null && source.RequiredItemsDriveProgress && ingredients is {Count:>0}
                    ? ingredients.Sum(i=>i.Quantity) : Count ?? source.RequiredCount,
                Category = Category ?? source.Category,
                MinimumActiveClassLevel = Level ?? source.MinimumActiveClassLevel,
                MailOverflowRewards = Mail ?? source.MailOverflowRewards,
                Schedule = schedule,
                GrantNpcDefinitionId = Giver ?? source.GrantNpcDefinitionId,
                TurnInNpcDefinitionId = Receiver ?? source.TurnInNpcDefinitionId,
                TurnInDisplayName = Receiver == null || Receiver == source.TurnInNpcDefinitionId ? source.TurnInDisplayName : ReceiverName,
                GrantClassPrerequisite = ClassLevel is {} cl && source.GrantClassPrerequisite is {} cp ?
                    cp with {MinimumLevel=cl} : source.GrantClassPrerequisite,
                GrantAnyOwnedClassPrerequisite = AnyLevel is {} al && source.GrantAnyOwnedClassPrerequisite is {} ap ?
                    ap with {MinimumLevel=al} : source.GrantAnyOwnedClassPrerequisite,
                GrantProfessionPrerequisite = ProfessionLevel is {} pl && source.GrantProfessionPrerequisite is {} pp ?
                    pp with {MinimumLevel=pl} : source.GrantProfessionPrerequisite,
                RequiredItems = ingredients,
                ItemRewards = Rewards == null ? source.ItemRewards : source.ItemRewards?.Select(i =>
                    Rewards.TryGetValue(i.ItemDefinitionId,out var qty) ? i with { Quantity=qty } : i).ToArray()
            };
        }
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
