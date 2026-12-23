using System.Text.Json;
using IRLMMO.Core.Constants;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Housing;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Crafting;

public sealed partial class HomeCraftingTransactionService
{
    private async Task<HomeOperationResult<HomeCraftOutcome>> ExecuteRecipeAsync(
        AuthenticatedCharacterContext context,
        HomeCraftCommand normalized,
        EconomyOperationEntity operation,
        HomeRecipeCatalogueView catalogue,
        HomeRecipeView recipeView,
        HomeCraftingInteractionScore? craftingInteractionScore,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var recipe = await db.RecipeDefinitions.FirstOrDefaultAsync(item =>
            item.Id == normalized.RecipeDefinitionId && item.IsEnabled,
            ct)
            ?? throw new InvalidOperationException("The locked crafting recipe disappeared.");
        var ingredients = await db.RecipeIngredientLines
            .Where(item => item.RecipeDefinitionId == recipe.Id)
            .OrderBy(item => item.LineNumber)
            .ToListAsync(ct);
        var outputs = await db.RecipeOutputLines
            .Where(item => item.RecipeDefinitionId == recipe.Id)
            .OrderBy(item => item.LineNumber)
            .ToListAsync(ct);
        var definitionIds = ingredients.Select(item => item.ItemDefinitionId)
            .Concat(outputs.Select(item => item.ItemDefinitionId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var definitions = (await db.ItemDefinitions
                .Where(item => definitionIds.Contains(item.Id) && item.IsEnabled)
                .ToListAsync(ct))
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (ingredients.Count == 0 || outputs.Count == 0 || definitions.Count != definitionIds.Length)
        {
            throw new InvalidOperationException("The crafting recipe content is incomplete.");
        }

        var outputDefinitionIds = outputs.Select(item => item.ItemDefinitionId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var classEligibilityRows = outputDefinitionIds.Length == 0
            ? new List<ItemDefinitionClassEligibilityEntity>()
            : await db.ItemDefinitionClassEligibility.AsNoTracking()
                .Where(item => outputDefinitionIds.Contains(item.ItemDefinitionId))
                .ToListAsync(ct);
        var allowedClassesByDefinition = classEligibilityRows
            .GroupBy(item => item.ItemDefinitionId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<string>)group.Select(item => item.ClassId).ToArray(),
                StringComparer.Ordinal);

        var inputSnapshots = new List<CraftingMaterialMutationSnapshot>();
        var outputSnapshots = new List<CraftingMaterialMutationSnapshot>();
        var professionExperiencePerk = await guildProgression.ResolveProfessionExperienceAsync(
            context.Character.Id,
            ct);
        var craftingQualityPerk = await guildProgression.ResolveCraftingQualityAsync(
            context.Character.Id,
            ct);
        // Quality-neutral recipes (notably Tailoring Face cosmetics) still retain
        // their interaction score/band as craftsmanship feedback, but no interaction
        // basis points are applied to HQ authority or persisted as an applied HQ bonus.
        var appliedInteractionQualityBonusBasisPoints = recipeView.QualityEligible
            ? craftingInteractionScore?.InteractionQualityBonusBasisPoints ?? 0
            : 0;
        var qualityChance = recipeView.QualityEligible
            ? CraftingQualityPolicy.ResolveChance(
                recipeView.CharacterProfessionLevel,
                recipe.RequiredProfessionLevel,
                craftingQualityPerk.ValueBasisPoints,
                appliedInteractionQualityBonusBasisPoints)
            : new CraftingQualityChance(
                recipeView.CharacterProfessionLevel,
                recipe.RequiredProfessionLevel,
                recipeView.CharacterProfessionLevel - recipe.RequiredProfessionLevel,
                0,
                0,
                0);
        var qualityOutcomes = new List<CraftingQualityOutcome>();
        var outputPlans = new List<CraftingOutputQualityPlan>();
        foreach (var output in outputs)
        {
            var definition = definitions[output.ItemDefinitionId];
            var outputBinding = EconomyPolicy.ResolveInitialBindingStatus(output.BindingRuleOverride ?? definition.BindingRule);
            for (var craftIndex = 1; craftIndex <= normalized.Quantity; craftIndex++)
            {
                var quality = CraftingQualityPolicy.Resolve(
                    output.InstanceStats,
                    definition.BaseStats,
                    operation.Id,
                    recipe.Id,
                    output.LineNumber,
                    craftIndex,
                    recipeView.CharacterProfessionLevel,
                    recipe.RequiredProfessionLevel,
                    craftingQualityPerk.ValueBasisPoints,
                    definition.ItemType,
                    definition.EquipmentSlotType,
                    allowedClassesByDefinition.GetValueOrDefault(definition.Id),
                    definition.WeaponDamageMin,
                    definition.WeaponDamageMax,
                    appliedInteractionQualityBonusBasisPoints);
                qualityOutcomes.Add(quality);
                outputPlans.Add(new CraftingOutputQualityPlan(
                    output,
                    definition,
                    outputBinding,
                    quality));
            }
        }

        // The catalogue cannot know the future operation ID, so it cannot
        // know the exact Standard/HQ split. Now that this operation has a
        // stable ID, preflight the exact quality stacks before consuming
        // any ingredient. A rejection therefore remains fully atomic.
        var exactIncoming = outputPlans
            .GroupBy(plan => new
            {
                plan.Definition.Id,
                plan.BindingStatus,
                plan.Quality.InstanceStats,
                plan.Definition.StackLimit
            })
            .Select(group => new IncomingInventoryStack(
                group.Key.Id,
                group.Key.BindingStatus,
                group.Key.InstanceStats,
                group.Sum(plan => plan.Output.QuantityPerCraft),
                group.Key.StackLimit))
            .ToArray();
        var exactCapacity = await inventoryCapacity.SimulateIncomingAsync(
            context.Character.Id,
            exactIncoming,
            now,
            ct);
        if (!exactCapacity.Success)
        {
            return Reject(
                operation,
                normalized.ClientActionId,
                exactCapacity.ResultCode,
                exactCapacity.Message,
                StatusCodes.Status409Conflict,
                now);
        }

        var storageState = await ConsumeMaterialsAsync(
            context, normalized, operation, catalogue, recipeView, ingredients, definitions, inputSnapshots, now, ct);
        await CreateOutputsAsync(context, operation, catalogue, outputPlans, outputSnapshots, now, ct);

        await guildProgression.StageExperienceContributionAsync(context.Character.Id,
            checked(recipe.BaseProfessionExperience * normalized.Quantity),"craft",recipe.Id,operation.Id,now,ct);
        var professionAward = await professionProgression.AwardExperienceAsync(
            context.Character.Id,
            recipe.ProfessionId,
            checked(recipe.BaseProfessionExperience * normalized.Quantity),
            recipe.RequiredProfessionLevel,
            now,
            ct,
            professionExperiencePerk.ValueBasisPoints,
            allowDifficultyAboveCurrentLevel: true,
            worldSource: WorldExperienceSource.Crafting);
        await objectiveProgress.ApplyCraftingRecipeAsync(
            context.Character.Id,
            recipe.Id,
            normalized.Quantity,
            now,
            ct);
        var inventoryState = await inventoryCapacity.EnsureStateAsync(
            context.Character.Id,
            now,
            ct);

        var receiptId = Guid.NewGuid();
        var preliminary = new CraftingReceiptSnapshot(
            receiptId,
            operation.Id,
            context.Character.Id,
            context.Character.Name,
            catalogue.HomeId,
            catalogue.InstanceId,
            catalogue.AnchorId,
            catalogue.ServiceDefinitionKey,
            recipe.Id,
            recipe.Name,
            normalized.Quantity,
            catalogue.MaterialSource,
            inventoryState.ContentRevision,
            inventoryState.LayoutRevision,
            storageState?.ContentRevision,
            inputSnapshots,
            outputSnapshots,
            professionAward,
            new CraftingQualitySnapshot(
                craftingQualityPerk.PerkKey,
                craftingQualityPerk.GuildLevel,
                craftingQualityPerk.ValueBasisPoints,
                qualityOutcomes.Count(item => item.Upgraded),
                qualityOutcomes.Count,
                qualityOutcomes.Select(item => item.Quality).ToList(),
                recipeView.CharacterProfessionLevel,
                recipe.RequiredProfessionLevel,
                qualityChance.BaseChanceBasisPoints,
                qualityChance.FinalChanceBasisPoints,
                appliedInteractionQualityBonusBasisPoints,
                craftingInteractionScore?.Score ?? 0,
                craftingInteractionScore?.Band),
            now,
            string.Empty,
            PhaseInfo.Phase);
        var resultHash = EconomyRequestHasher.Hash(preliminary with { ResultHash = string.Empty });
        var receipt = preliminary with { ResultHash = resultHash };

        db.EconomyReceipts.Add(new EconomyReceiptEntity
        {
            Id = receiptId,
            OperationId = operation.Id,
            ReceiptType = CraftingTransactionPolicy.ReceiptType,
            CharacterLowId = context.Character.Id,
            CharacterLowNameSnapshot = context.Character.Name,
            CharacterHighId = context.Character.Id,
            CharacterHighNameSnapshot = context.Character.Name,
            FinalRevision = inventoryState.ContentRevision,
            ResultHash = resultHash,
            ServerPhase = PhaseInfo.Phase,
            SnapshotJson = JsonSerializer.Serialize(receipt, JsonOptions),
            CompletedAt = now
        });
        StageReceiptLines(
            receiptId,
            context.Character.Id,
            inputSnapshots,
            outputSnapshots,
            definitions);
        foreach (var provenance in db.ChangeTracker.Entries<ItemProvenanceEventEntity>()
                     .Where(entry => entry.Entity.OperationId == operation.Id)
                     .Select(entry => entry.Entity))
        {
            provenance.ReceiptId = receiptId;
        }

        var success = new HomeCraftOutcome(
            true,
            false,
            "crafting_completed",
            $"Crafted {normalized.Quantity} × {recipe.Name} atomically.",
            normalized.ClientActionId,
            receipt);
        EconomyOperationAuthority.Complete(
            operation,
            success.ResultCode,
            JsonSerializer.Serialize(success, JsonOptions),
            now,
            receiptId);
        return HomeOperationResult<HomeCraftOutcome>.Accepted(success);
    }

    private void StageReceiptLines(
        Guid receiptId,
        Guid characterId,
        IReadOnlyList<CraftingMaterialMutationSnapshot> inputs,
        IReadOnlyList<CraftingMaterialMutationSnapshot> outputs,
        IReadOnlyDictionary<string, ItemDefinitionEntity> definitions)
    {
        var lineNumber = 1;
        foreach (var item in inputs.Concat(outputs))
        {
            var definition = definitions[item.ItemDefinitionId];
            db.EconomyReceiptItemLines.Add(new EconomyReceiptItemLineEntity
            {
                Id = Guid.NewGuid(),
                ReceiptId = receiptId,
                LineNumber = lineNumber++,
                ItemDefinitionId = item.ItemDefinitionId,
                ItemNameSnapshot = item.ItemName,
                RaritySnapshot = definition.Rarity,
                Quantity = item.Quantity,
                SourceCharacterId = characterId,
                DestinationCharacterId = characterId,
                SourceInventoryItemId = item.Direction == "input" ? item.ItemId : Guid.Empty,
                DestinationInventoryItemId = item.Direction == "output" ? item.ItemId : Guid.Empty,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    direction = item.Direction,
                    containerType = item.ContainerType,
                    slot = item.Slot,
                    quality = item.Quality
                }, JsonOptions)
            });
        }
    }

    private sealed record CraftingOutputQualityPlan(
        RecipeOutputLineEntity Output,
        ItemDefinitionEntity Definition,
        string BindingStatus,
        CraftingQualityOutcome Quality);
}
