using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonRun
{
    internal DateTimeOffset RefreshRadarAt { get; private set; }
    private HashSet<string> learned = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> targets = new(StringComparer.OrdinalIgnoreCase);

    // Match the profession snapshot's isUnlocked rule. Level and equipment are checked at harvest.
    internal async Task RefreshHarvestRadar(IrlmmoDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var viewer = Viewer;
        var skills = await (from skill in db.CharacterProfessions.AsNoTracking()
                            join definition in db.ProfessionDefinitions.AsNoTracking() on skill.ProfessionId equals definition.Id
                            where skill.CharacterId == viewer && definition.IsEnabled
                            select skill.ProfessionId).ToListAsync(ct);
        var tracked = await db.CharacterObjectives.AsNoTracking()
            .Where(row => row.CharacterId == viewer && row.IsTracked && row.Status != "claimed")
            .Select(row => row.ObjectiveDefinitionKey).ToListAsync(ct);
        var resources = new List<string>();
        foreach (var key in tracked)
            if (WorldObjectiveCatalog.TryGet(key, out var quest) && !string.IsNullOrEmpty(quest.TargetResourceDefinitionId))
                resources.Add(quest.TargetResourceDefinitionId);
        SetRadarAccess(skills, resources);
        RefreshRadarAt = now.AddSeconds(15);
    }

    internal void SetRadarAccess(IEnumerable<string> professions, IEnumerable<string> trackedResources)
    {
        learned = new(professions, StringComparer.OrdinalIgnoreCase);
        targets = new(trackedResources, StringComparer.OrdinalIgnoreCase);
    }

    internal sealed record HarvestContact(string ResourceDefinitionId, bool ObjectiveTarget, bool OutsideRadar);
    internal Dictionary<string, HarvestContact>? HarvestContacts()
    {
        if (layout.HarvestNodes.Length == 0 || learned.Count == 0 || Completed) return null;
        var candidates = new List<(string Id, string Resource, double DistanceSquared)>();
        foreach (var node in layout.HarvestNodes)
        {
            var profession = node.Prize!.Profession;
            if (!learned.Contains(profession) || !Visible(node) || !Ready(node) || !Available(node)) continue;
            var resource = profession.ToLowerInvariant() switch
            {
                "mining" => GenericGatheringCatalog.OreDepositResourceDefinitionId,
                "herbalism" => GenericGatheringCatalog.WildPlantsResourceDefinitionId,
                _ => null
            };
            if (resource == null) continue;
            var dx = (layout.CenterX(node.Cell) - XCm) / 100;
            var dy = (layout.CenterY(node.Cell) - YCm) / 100;
            var squared = dx * dx + dy * dy;
            if (squared <= 500 * 500) candidates.Add((node.Id, resource, squared));
        }
        // Same nearest ten and nearest tracked resource exception as ContextRadarModel.
        var contacts = new Dictionary<string, HarvestContact>();
        var focused = new HashSet<string>();
        foreach (var node in candidates.OrderBy(c => c.DistanceSquared))
        {
            bool focus = targets.Contains(node.Resource) && focused.Add(node.Resource);
            if (contacts.Count < 10 || focus)
                contacts[node.Id] = new(node.Resource, focus, node.DistanceSquared > 250 * 250);
        }
        return contacts;
    }
}
