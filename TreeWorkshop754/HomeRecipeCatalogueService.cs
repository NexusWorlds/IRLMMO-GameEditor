using IRLMMO.Core.Crafting;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Housing;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Crafting;

public interface ISeasonalRecipeSource
{
    Task<string[]> AvailableAsync(IrlmmoDbContext db, Guid userId, DateTimeOffset now, CancellationToken ct);
}

public sealed class HomeRecipeCatalogueService(
    IrlmmoDbContext db,
    HomeServiceAnchorService homeServices,
    InventoryCapacityAuthority inventoryCapacity,
    GuildProgressionService guildProgression,
    TimeProvider timeProvider,
    ISeasonalRecipeSource? seasonal = null)
{
    internal Task<string[]> SeasonalAsync(Guid user, DateTimeOffset now, CancellationToken ct) =>
        seasonal?.AvailableAsync(db, user, now, ct) ?? Task.FromResult(Array.Empty<string>());

    public async Task<HomeOperationResult<HomeRecipeCatalogueView>> GetCatalogueAsync(
        AuthenticatedCharacterContext context,
        HomeRecipeCatalogueCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.InstanceId == Guid.Empty || command.AnchorId == Guid.Empty)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                "home_service_identity_required",
                "The Home instance and crafting-station anchor are required.",
                StatusCodes.Status400BadRequest);
        }

        var serviceSnapshotResult = await homeServices.GetSnapshotAsync(
            context,
            command.InstanceId,
            cancellationToken);
        if (!serviceSnapshotResult.Success)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                serviceSnapshotResult.ErrorCode!,
                serviceSnapshotResult.Message!,
                serviceSnapshotResult.StatusCode);
        }

        var serviceSnapshot = serviceSnapshotResult.Value!;
        var anchor = serviceSnapshot.Services.FirstOrDefault(item => item.AnchorId == command.AnchorId);
        if (anchor is null)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                "home_service_not_found",
                "The requested Home service is unavailable.",
                StatusCodes.Status404NotFound);
        }
        if (!string.Equals(anchor.ServiceType, HomeServiceType.CraftingStation, StringComparison.Ordinal))
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                "wrong_station",
                "The selected Home service is not a crafting station.",
                StatusCodes.Status409Conflict);
        }
        if (!anchor.IsMaterialized)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                "home_service_not_placed",
                "Place this crafting station in the active Home layout before using its recipe catalogue.",
                StatusCodes.Status409Conflict);
        }
        if (!anchor.IsNearby)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                "home_service_out_of_range",
                "Move closer to the physical crafting station.",
                StatusCodes.Status409Conflict);
        }
        if (!anchor.CanInteract)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                "home_service_access_denied",
                anchor.InteractionReason,
                StatusCodes.Status403Forbidden);
        }

        var isOwner = string.Equals(serviceSnapshot.OccupantRole, HomeOccupantRole.Owner, StringComparison.Ordinal);
        var materialSource = ResolveMaterialSource(command.MaterialSource, isOwner);
        if (materialSource.ErrorCode is not null)
        {
            return HomeOperationResult<HomeRecipeCatalogueView>.Rejected(
                materialSource.ErrorCode,
                materialSource.Message!,
                materialSource.StatusCode);
        }

        var now = timeProvider.GetUtcNow();
        var requestedRecipeId = string.IsNullOrWhiteSpace(command.RecipeDefinitionId)
            ? null
            : CraftingTransactionPolicy.NormalizeRecipeId(command.RecipeDefinitionId);

        // Regular station recipes always require this character's durable unlock.
        var recipes = await (
            from recipe in db.RecipeDefinitions.AsNoTracking()
            join unlock in db.CharacterRecipeUnlocks.AsNoTracking()
                on recipe.Id equals unlock.RecipeDefinitionId
            where unlock.CharacterId == context.Character.Id
                && !recipe.Id.StartsWith("recipe.season.")
                && recipe.ServiceDefinitionKey == anchor.ServiceDefinitionKey
                && recipe.IsEnabled
                && (requestedRecipeId == null || recipe.Id == requestedRecipeId)
            orderby recipe.RecipeTier, recipe.RequiredProfessionLevel, recipe.Name
            select recipe)
            .ToListAsync(cancellationToken);

        // Seasonal recipes are temporary. Recheck the calendar and staff access on
        // the locked craft as well as on browsing. A saved unlock cannot extend them.
        if (requestedRecipeId == null || requestedRecipeId.StartsWith("recipe.season.", StringComparison.Ordinal))
        {
            var active = await SeasonalAsync(context.UserId, now, cancellationToken);
            if (active.Length > 0)
            {
                var seasonalRecipes = await db.RecipeDefinitions.AsNoTracking()
                    .Where(recipe => recipe.Id.StartsWith("recipe.season.")
                        && active.Contains(recipe.Id)
                        && recipe.ServiceDefinitionKey == anchor.ServiceDefinitionKey
                        && recipe.IsEnabled
                        && (requestedRecipeId == null || recipe.Id == requestedRecipeId))
                    .OrderBy(recipe => recipe.RecipeTier)
                    .ThenBy(recipe => recipe.RequiredProfessionLevel)
                    .ThenBy(recipe => recipe.Name)
                    .ToListAsync(cancellationToken);
                recipes.InsertRange(0, seasonalRecipes);
            }
        }
        var recipeIds = recipes.Select(item => item.Id).ToArray();

        IReadOnlyList<RecipeIngredientLineEntity> ingredientLines = recipeIds.Length == 0
            ? Array.Empty<RecipeIngredientLineEntity>()
            : await db.RecipeIngredientLines.AsNoTracking()
                .Where(item => recipeIds.Contains(item.RecipeDefinitionId))
                .OrderBy(item => item.RecipeDefinitionId)
                .ThenBy(item => item.LineNumber)
                .ToListAsync(cancellationToken);
        IReadOnlyList<RecipeOutputLineEntity> outputLines = recipeIds.Length == 0
            ? Array.Empty<RecipeOutputLineEntity>()
            : await db.RecipeOutputLines.AsNoTracking()
                .Where(item => recipeIds.Contains(item.RecipeDefinitionId))
                .OrderBy(item => item.RecipeDefinitionId)
                .ThenBy(item => item.LineNumber)
                .ToListAsync(cancellationToken);

        var itemDefinitionIds = ingredientLines.Select(item => item.ItemDefinitionId)
            .Concat(outputLines.Select(item => item.ItemDefinitionId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var itemDefinitions = itemDefinitionIds.Length == 0
            ? new Dictionary<string, ItemDefinitionEntity>(StringComparer.Ordinal)
            : (await db.ItemDefinitions.AsNoTracking()
                .Where(item => itemDefinitionIds.Contains(item.Id) && item.IsEnabled)
                .ToListAsync(cancellationToken))
                .ToDictionary(item => item.Id, StringComparer.Ordinal);

        var professionIds = recipes.Select(item => item.ProfessionId).Distinct(StringComparer.Ordinal).ToArray();
        var characterProfessions = professionIds.Length == 0
            ? new Dictionary<string, CharacterProfessionEntity>(StringComparer.Ordinal)
            : (await db.CharacterProfessions.AsNoTracking()
                .Where(item => item.CharacterId == context.Character.Id && professionIds.Contains(item.ProfessionId))
                .ToListAsync(cancellationToken))
                .ToDictionary(item => item.ProfessionId, StringComparer.Ordinal);
        // Includes temporary access for this catalogue only.
        var learnedRecipeIds = recipeIds.ToHashSet(StringComparer.Ordinal);

        var toolRows = await (
            from item in db.InventoryItems.AsNoTracking()
            join definition in db.ItemDefinitions.AsNoTracking()
                on item.ItemDefinitionId equals definition.Id
            where item.CharacterId == context.Character.Id
                && item.ContainerType == "inventory"
                && item.Quantity > 0
                && definition.IsEnabled
                && definition.ProfessionToolCategory != null
            select new ToolRow(
                definition.Id,
                definition.ProfessionToolCategory!,
                definition.ProfessionToolTier))
            .ToListAsync(cancellationToken);

        var ingredientItemIds = ingredientLines.Select(item => item.ItemDefinitionId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        IReadOnlyList<InventoryItemEntity> bagItems = ingredientItemIds.Length == 0
            ? Array.Empty<InventoryItemEntity>()
            : await db.InventoryItems.AsNoTracking()
                .Where(item => item.CharacterId == context.Character.Id
                    && item.ContainerType == "inventory"
                    && item.Quantity > 0
                    && ingredientItemIds.Contains(item.ItemDefinitionId))
                .ToListAsync(cancellationToken);
        var bagItemIds = bagItems.Select(item => item.Id).ToArray();
        var reservedByItem = bagItemIds.Length == 0
            ? new Dictionary<Guid, int>()
            : await db.InventoryAssetReservations.AsNoTracking()
                .Where(item => item.OwnerCharacterId == context.Character.Id
                    && item.Status == EconomyPolicy.ReservationActive
                    && item.ExpiresAt > now
                    && bagItemIds.Contains(item.InventoryItemId))
                .GroupBy(item => item.InventoryItemId)
                .ToDictionaryAsync(group => group.Key, group => group.Sum(item => item.ReservedQuantity), cancellationToken);
        var bagAvailability = bagItems
            .GroupBy(item => item.ItemDefinitionId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => Math.Max(0, item.Quantity - reservedByItem.GetValueOrDefault(item.Id))),
                StringComparer.Ordinal);

        Dictionary<string, int> storageAvailability = new(StringComparer.Ordinal);
        HomeStorageStateEntity? storageState = null;
        if (isOwner)
        {
            storageState = await db.HomeStorageStates.AsNoTracking()
                .FirstOrDefaultAsync(item => item.HomeId == serviceSnapshot.HomeId, cancellationToken);
            if (ingredientItemIds.Length > 0)
            {
                storageAvailability = await db.HomeStorageItems.AsNoTracking()
                    .Where(item => item.HomeId == serviceSnapshot.HomeId
                        && item.Quantity > 0
                        && ingredientItemIds.Contains(item.ItemDefinitionId))
                    .GroupBy(item => item.ItemDefinitionId)
                    .ToDictionaryAsync(group => group.Key, group => group.Sum(item => item.Quantity), cancellationToken);
            }
        }

        // Build one reusable inventory-capacity planning snapshot for the whole
        // catalogue request. The historical implementation re-read inventory,
        // reservations, and empty slots for every recipe/quantity candidate,
        // which scaled catastrophically once profession catalogues grew.
        var capacityPlanning = await inventoryCapacity.BuildPlanningSnapshotAsync(
            context.Character.Id,
            now,
            cancellationToken);
        var ingredientByRecipe = ingredientLines
            .GroupBy(item => item.RecipeDefinitionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RecipeIngredientLineEntity>)group.ToArray(), StringComparer.Ordinal);
        var outputByRecipe = outputLines
            .GroupBy(item => item.RecipeDefinitionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RecipeOutputLineEntity>)group.ToArray(), StringComparer.Ordinal);
        var craftingQualityPerk = await guildProgression.ResolveCraftingQualityAsync(
            context.Character.Id,
            cancellationToken);

        var recipeViews = new List<HomeRecipeView>(recipes.Count);
        foreach (var recipe in recipes)
        {
            var recipeIngredients = ingredientByRecipe.GetValueOrDefault(recipe.Id) ?? Array.Empty<RecipeIngredientLineEntity>();
            var recipeOutputs = outputByRecipe.GetValueOrDefault(recipe.Id) ?? Array.Empty<RecipeOutputLineEntity>();
            var ingredientViews = recipeIngredients.Select(line =>
            {
                var definition = itemDefinitions.GetValueOrDefault(line.ItemDefinitionId);
                var bagQuantity = bagAvailability.GetValueOrDefault(line.ItemDefinitionId);
                var storageQuantity = storageAvailability.GetValueOrDefault(line.ItemDefinitionId);
                var selectedQuantity = SelectedQuantity(materialSource.Value!, bagQuantity, storageQuantity);
                return new RecipeIngredientAvailabilityView(
                    line.LineNumber,
                    line.ItemDefinitionId,
                    definition?.Name ?? line.ItemDefinitionId,
                    definition?.IconKey ?? string.Empty,
                    line.QuantityPerCraft,
                    bagQuantity,
                    storageQuantity,
                    selectedQuantity,
                    selectedQuantity >= line.QuantityPerCraft);
            }).ToArray();

            var outputViews = recipeOutputs.Select(line =>
            {
                var definition = itemDefinitions.GetValueOrDefault(line.ItemDefinitionId);
                return new RecipeOutputView(
                    line.LineNumber,
                    line.ItemDefinitionId,
                    definition?.Name ?? line.ItemDefinitionId,
                    definition?.IconKey ?? string.Empty,
                    line.QuantityPerCraft,
                    line.BindingRuleOverride ?? definition?.BindingRule ?? "unbound",
                    definition?.StackLimit ?? 1,
                    line.InstanceStats);
            }).ToArray();

            var contentAvailable = recipeIngredients.Count > 0
                && recipeOutputs.Count > 0
                && recipeIngredients.All(item => itemDefinitions.ContainsKey(item.ItemDefinitionId))
                && recipeOutputs.All(item => itemDefinitions.ContainsKey(item.ItemDefinitionId));
            characterProfessions.TryGetValue(recipe.ProfessionId, out var profession);
            var learned = learnedRecipeIds.Contains(recipe.Id);
            var qualityEligible = recipeOutputs.All(line =>
            {
                var definition = itemDefinitions.GetValueOrDefault(line.ItemDefinitionId);
                return definition is null
                    || CraftingQualityPolicy.IsQualityEligible(definition.ItemType, definition.EquipmentSlotType);
            });
            var qualityChance = qualityEligible
                ? CraftingQualityPolicy.ResolveChance(
                    profession?.Level ?? 1,
                    recipe.RequiredProfessionLevel,
                    craftingQualityPerk.ValueBasisPoints)
                : new CraftingQualityChance(
                    profession?.Level ?? 1,
                    recipe.RequiredProfessionLevel,
                    (profession?.Level ?? 1) - recipe.RequiredProfessionLevel,
                    0,
                    0,
                    0);
            var tool = toolRows
                .Where(item => string.Equals(item.ToolCategory, recipe.RequiredToolCategory, StringComparison.Ordinal)
                    && item.ToolTier >= recipe.RequiredToolTier)
                .OrderBy(item => item.ToolTier)
                .ThenBy(item => item.ItemDefinitionId)
                .FirstOrDefault();
            var maximumByMaterials = contentAvailable
                ? RecipeEligibilityPolicy.ClampMaximumCraftable(
                    ingredientViews.Length == 0
                        ? RecipeEligibilityPolicy.MaximumCraftsPerRequest
                        : ingredientViews.Min(item => item.SelectedQuantityAvailable / item.QuantityPerCraft))
                : 0;

            var stationMatches = string.Equals(recipe.ServiceDefinitionKey, anchor.ServiceDefinitionKey, StringComparison.Ordinal);
            var prerequisiteDecision = contentAvailable
                ? RecipeEligibilityPolicy.Evaluate(
                    stationMatches,
                    learned,
                    profession is not null,
                    profession?.Level ?? 0,
                    recipe.RequiredProfessionLevel,
                    tool is not null,
                    anchor.Tier,
                    recipe.MinimumStationTier,
                    maximumByMaterials,
                    outputCapacityAvailable: true)
                : RecipeEligibilityDecision.Rejected(
                    "recipe_content_unavailable",
                    "The recipe has incomplete ingredient or output content.");

            var maximumCraftable = 0;
            var outputCapacityAvailable = false;
            if (prerequisiteDecision.Allowed)
            {
                maximumCraftable = FindMaximumOutputCapacity(
                    capacityPlanning,
                    recipeOutputs,
                    itemDefinitions,
                    maximumByMaterials);
                outputCapacityAvailable = maximumCraftable > 0;
            }

            var decision = contentAvailable
                ? RecipeEligibilityPolicy.Evaluate(
                    stationMatches,
                    learned,
                    profession is not null,
                    profession?.Level ?? 0,
                    recipe.RequiredProfessionLevel,
                    tool is not null,
                    anchor.Tier,
                    recipe.MinimumStationTier,
                    maximumByMaterials,
                    outputCapacityAvailable)
                : prerequisiteDecision;

            recipeViews.Add(new HomeRecipeView(
                recipe.Id,
                recipe.Name,
                recipe.Description,
                recipe.ProfessionId,
                recipe.RequiredProfessionLevel,
                profession?.Level ?? 0,
                recipe.RequiredToolCategory,
                recipe.RequiredToolTier,
                tool?.ItemDefinitionId,
                tool is not null,
                recipe.ServiceDefinitionKey,
                recipe.MinimumStationTier,
                anchor.Tier,
                recipe.RecipeTier,
                recipe.BaseProfessionExperience,
                recipe.LearningSourceType,
                recipe.LearningSourceKey,
                recipe.IsStarter,
                learned,
                profession is not null,
                ingredientViews,
                outputViews,
                maximumByMaterials,
                decision.Allowed ? maximumCraftable : 0,
                outputCapacityAvailable,
                decision.Allowed,
                decision.ResultCode,
                decision.Message,
                recipe.ContentVersion,
                recipe.RowVersion,
                qualityEligible,
                qualityChance.BaseChanceBasisPoints,
                qualityChance.GuildBonusBasisPoints,
                qualityChance.FinalChanceBasisPoints));
        }

        return HomeOperationResult<HomeRecipeCatalogueView>.Accepted(new HomeRecipeCatalogueView(
            serviceSnapshot.HomeId,
            serviceSnapshot.InstanceId,
            anchor.AnchorId,
            anchor.ServiceDefinitionKey,
            anchor.DisplayName,
            anchor.Tier,
            anchor.AnchorRowVersion,
            serviceSnapshot.OccupantRole,
            materialSource.Value!,
            isOwner ? CraftingMaterialSource.OwnerChoices : CraftingMaterialSource.GuestChoices,
            capacityPlanning.ContentRevision,
            capacityPlanning.LayoutRevision,
            isOwner ? storageState?.ContentRevision : null,
            recipeViews,
            CraftCommitAvailable: true,
            now));
    }

    private static int FindMaximumOutputCapacity(
        InventoryCapacityPlanningSnapshot capacityPlanning,
        IReadOnlyList<RecipeOutputLineEntity> outputs,
        IReadOnlyDictionary<string, ItemDefinitionEntity> definitions,
        int maximumByMaterials)
    {
        for (var quantity = RecipeEligibilityPolicy.ClampMaximumCraftable(maximumByMaterials); quantity >= 1; quantity--)
        {
            var incoming = outputs.Select(output =>
            {
                var definition = definitions[output.ItemDefinitionId];
                return new IncomingInventoryStack(
                    definition.Id,
                    EconomyPolicy.ResolveInitialBindingStatus(output.BindingRuleOverride ?? definition.BindingRule),
                    output.InstanceStats,
                    checked(output.QuantityPerCraft * quantity),
                    definition.StackLimit);
            }).ToArray();
            var simulation = InventoryCapacityAuthority.SimulateIncoming(
                capacityPlanning,
                incoming);
            if (simulation.Success)
            {
                return quantity;
            }
        }
        return 0;
    }

    private static MaterialSourceResolution ResolveMaterialSource(string? requested, bool isOwner)
    {
        var value = string.IsNullOrWhiteSpace(requested)
            ? isOwner ? CraftingMaterialSource.BagAndSharedStorage : CraftingMaterialSource.BagOnly
            : requested.Trim().ToLowerInvariant();
        if (!CraftingMaterialSource.IsValid(value))
        {
            return new MaterialSourceResolution(
                null,
                "invalid_material_source",
                "The material source must be bag_only, shared_storage_only, or bag_and_shared_storage.",
                StatusCodes.Status400BadRequest);
        }
        if (!isOwner && value != CraftingMaterialSource.BagOnly)
        {
            return new MaterialSourceResolution(
                null,
                "shared_storage_owner_only",
                "Guests may use Home stations only with materials from their own character bag.",
                StatusCodes.Status403Forbidden);
        }
        return new MaterialSourceResolution(value, null, null, StatusCodes.Status200OK);
    }

    private static int SelectedQuantity(string materialSource, int bagQuantity, int storageQuantity) =>
        materialSource switch
        {
            CraftingMaterialSource.BagOnly => bagQuantity,
            CraftingMaterialSource.SharedStorageOnly => storageQuantity,
            CraftingMaterialSource.BagAndSharedStorage => checked(bagQuantity + storageQuantity),
            _ => 0
        };

    private sealed record ToolRow(string ItemDefinitionId, string ToolCategory, int ToolTier);

    private sealed record MaterialSourceResolution(
        string? Value,
        string? ErrorCode,
        string? Message,
        int StatusCode);
}
