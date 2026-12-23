using System.Data;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

public static class EditorSnapshotEndpoints
{
    public static IEndpointRouteBuilder MapEditorSnapshotEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/editor/content-snapshot", DownloadAsync)
            .RequireAuthorization("AdministratorMfa");
        WorldPublishing.Map(endpoints);
        return endpoints;
    }

    private static async Task<IResult> DownloadAsync(HttpContext context, IrlmmoDbContext db, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);

        var snapshot = await ReadAsync(db, null, ct);
        await transaction.CommitAsync(ct);
        context.Response.Headers.CacheControl = "no-store";
        return Results.File(snapshot, "application/json", "IRLMMO-content-snapshot.json");
    }

    internal static async Task<byte[]> ReadAsync(IrlmmoDbContext db, List<object>? tracked, CancellationToken ct)
    {
        IQueryable<T> Query<T>(DbSet<T> set) where T:class =>
            tracked == null ? set.AsNoTracking() : set.AsTracking();
        var npcs = await Query(db.NpcDefinitions).OrderBy(npc => npc.Id).ToArrayAsync(ct);
        var items = await Query(db.ItemDefinitions).OrderBy(item => item.Id).ToArrayAsync(ct);
        var eligibility = await Query(db.ItemDefinitionClassEligibility)
            .OrderBy(entry => entry.ClassId).ToArrayAsync(ct);
        var offers = await Query(db.NpcMerchantOffers).OrderBy(offer => offer.SortOrder)
            .ThenBy(offer => offer.OfferKey).ToArrayAsync(ct);
        var versions = await Query(db.NpcDialogueVersions).Where(version => tracked != null || version.Status == "published")
            .OrderBy(version => version.DialogueKey).ThenByDescending(version => version.Version)
            .ThenBy(version => version.Id).ToArrayAsync(ct);
        var published = versions.Where(v=>v.Status=="published").DistinctBy(version => version.DialogueKey, StringComparer.Ordinal).ToArray();
        var versionIds = published.Select(version => version.Id).ToArray();
        var nodes = await Query(db.NpcDialogueNodes).Where(node => versionIds.Contains(node.DialogueVersionId))
            .OrderBy(node => node.SortOrder).ThenBy(node => node.NodeKey).ToArrayAsync(ct);
        var choices = await Query(db.NpcDialogueChoices).Where(choice => versionIds.Contains(choice.DialogueVersionId))
            .OrderBy(choice => choice.SortOrder).ThenBy(choice => choice.ChoiceKey).ToArrayAsync(ct);
        var enemies = await Query(db.CreatureDefinitions).OrderBy(enemy => enemy.Id).ToArrayAsync(ct);
        var archetypes = await Query(db.EnemyArchetypeDefinitions).OrderBy(archetype => archetype.Id).ToArrayAsync(ct);
        var classes = await Query(db.ClassDefinitions).OrderBy(definition => definition.Id).ToArrayAsync(ct);
        var abilities = await Query(db.AbilityDefinitions)
            .OrderBy(ability => ability.Id).ToArrayAsync(ct);
        var effects = await Query(db.CombatEffectDefinitions).OrderBy(effect => effect.Id).ToArrayAsync(ct);
        var professions=await Query(db.ProfessionDefinitions).ToArrayAsync(ct);
        var resources=await Query(db.ResourceDefinitions).ToArrayAsync(ct);
        var progression = new EditorProgressionSnapshot(
            await Query(db.TalentTreeDefinitions).ToArrayAsync(ct),
            await Query(db.TalentNodeDefinitions).ToArrayAsync(ct),
            await Query(db.RecipeDefinitions).ToArrayAsync(ct),
            await Query(db.RecipeIngredientLines).ToArrayAsync(ct),
            await Query(db.RecipeOutputLines).ToArrayAsync(ct),
            professions,resources);
        if (tracked != null)
        {
            tracked.AddRange(npcs);
            tracked.AddRange(items);
            tracked.AddRange(offers);
            tracked.AddRange(versions);
            tracked.AddRange(nodes);
            tracked.AddRange(choices);
            tracked.AddRange(enemies);
            tracked.AddRange(archetypes);
            tracked.AddRange(classes);
            tracked.AddRange(abilities);
            tracked.AddRange(professions);
            tracked.AddRange(resources);
            tracked.AddRange(progression.Trees);
            tracked.AddRange(progression.Nodes);
            tracked.AddRange(progression.Recipes);
            tracked.AddRange(progression.Ingredients);
            tracked.AddRange(progression.Outputs);
        }

        var snapshot = EditorSnapshotProjection.Build(
            npcs, items, eligibility, offers, published, nodes, choices, WorldObjectiveCatalog.StarterDefinitions,
            enemies, archetypes, abilities.Where(ability => ability.ClassId == "enemy").ToArray(),
            effects, classes, abilities, progression);
        var root=System.Text.Json.Nodes.JsonNode.Parse(snapshot)!.AsObject();
        root["revision"]=root["revision"]!.GetValue<string>()+"-c5";
        root["worldEquipmentVisuals"]=true;
        root["worldCreation"]=true;
        root["authoredQuestIds"]=System.Text.Json.JsonSerializer.SerializeToNode(PublishedWorld.Current.CreatedQuests.Keys);
        root["withdrawnQuestIds"]=System.Text.Json.JsonSerializer.SerializeToNode(PublishedWorld.Current.Withdrawn);
        root["worldFieldVersion"]=IRLMMO.Publishing.WorldFields.CatalogueVersion;
        return WorldPublishing.Decorate(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(root));
    }
}
