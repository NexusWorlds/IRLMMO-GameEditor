using System.Text.Json;
using IRLMMO.Authoring;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Core.Constants;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Housing;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Economy;

public sealed record NpcInventoryMerchantOfferView(
    string OfferKey,
    string OfferVersionToken,
    long OfferRowVersion,
    string ItemDefinitionId,
    string DisplayName,
    string Description,
    string IconKey,
    string Rarity,
    string CurrencyType,
    long UnitPrice,
    int GrantedQuantity,
    int MaximumPurchaseQuantity,
    DateTimeOffset? AvailableUntilUtc);

public sealed record NpcInventoryMerchantCatalogueView(
    Guid NpcActorId,
    string NpcDefinitionId,
    long CharacterGold,
    long GoldRowVersion,
    InventoryGridSnapshot Inventory,
    IReadOnlyList<NpcInventoryMerchantOfferView> Offers,
    IReadOnlyList<NpcVendorSellItemView> SellItems,
    bool CanSell,
    DateTimeOffset ServerTimeUtc)
{
    public long? FrostlightBalance {get;init;}
}

public sealed record NpcInventoryMerchantPurchaseCommand(
    Guid ClientActionId,
    string OfferKey,
    int Quantity,
    string ExpectedOfferVersionToken,
    long ExpectedGoldRowVersion,
    long ExpectedInventoryRowVersion);

public sealed record NpcInventoryMerchantPurchaseReceiptView(
    Guid ReceiptId,
    Guid OperationId,
    Guid NpcActorId,
    string NpcDefinitionId,
    Guid CharacterId,
    string OfferKey,
    string OfferVersionToken,
    long OfferRowVersion,
    string ItemDefinitionId,
    string ItemName,
    int PurchasedOfferUnits,
    int GrantedItemQuantity,
    long UnitPrice,
    long TotalPrice,
    long GoldBalanceBefore,
    long GoldBalanceAfter,
    long InventoryContentRevision,
    long InventoryLayoutRevision,
    DateTimeOffset PurchasedAtUtc,
    string ResultHash,
    string ServerPhase)
{
    public string CurrencyType {get;init;}="gold";
    public long? FrostlightBalanceAfter {get;init;}
}

public sealed record NpcInventoryMerchantPurchaseView(
    bool Success,
    bool IsReplay,
    string ResultCode,
    string Message,
    Guid ClientActionId,
    NpcInventoryMerchantPurchaseReceiptView? Receipt,
    InventoryGridSnapshot? Inventory,
    long CharacterGold,
    long GoldRowVersion,
    DateTimeOffset ServerTimeUtc);

/// <summary>
/// Generic inventory-item merchant adapter over the existing NPC merchant offer,
/// Gold, inventory, idempotency, row-lock, receipt, provenance and Home furnishing
/// acquisition authorities. NPC access/proximity is resolved by NpcEndpoints.
/// </summary>
public sealed class NpcInventoryMerchantService(
    IrlmmoDbContext db,
    SerializableEconomyExecutor executor,
    EconomyRowLockService economyLocks,
    EconomyOperationAuthority operationAuthority,
    GoldTransactionAuthority goldAuthority,
    InventoryCapacityAuthority inventoryCapacity,
    InventoryItemMutationAuthority inventoryMutation,
    HomeFurnitureService homeFurnitureService,
    NpcVendorResaleService resaleService,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<NpcInventoryMerchantCatalogueView> GetCatalogueAsync(
        Guid characterId,
        Guid npcActorId,
        string npcDefinitionId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var inventory = await inventoryCapacity.BuildSnapshotAsync(characterId, now, cancellationToken);
        var balance = await EnsureGoldBalanceAsync(characterId, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        var offers = await db.NpcMerchantOffers.AsNoTracking()
            .Where(item => item.NpcDefinitionId == npcDefinitionId
                && item.OfferType == NpcMerchantOfferPolicy.InventoryItemOfferType
                && item.IsEnabled
                && (!item.AvailableFrom.HasValue || item.AvailableFrom.Value <= now)
                && (!item.AvailableUntil.HasValue || item.AvailableUntil.Value > now))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.OfferKey)
            .ToListAsync(cancellationToken);
        var itemIds = offers.Where(NpcMerchantOfferPolicy.HasSupportedTarget).Select(item => item.ItemDefinitionId!).Distinct().ToList();
        var items = await db.ItemDefinitions.AsNoTracking()
            .Where(item => itemIds.Contains(item.Id) && item.IsEnabled)
            .ToDictionaryAsync(item => item.Id, StringComparer.Ordinal, cancellationToken);

        bool festivalOpen=FestivalJournal.Open(now) is {Calendar.StaffOnly:false};
        var views = offers
            .Where(item => NpcMerchantOfferPolicy.HasSupportedTarget(item)
                && (item.CurrencyType==EconomyPolicy.GoldCurrencyType ||
                    festivalOpen && item.CurrencyType==ShopRules.Tokens && ShopRules.Supported(npcDefinitionId,item.CurrencyType))
                && item.UnitPrice > 0
                && item.GrantedQuantity > 0
                && item.MaximumPurchaseQuantity > 0
                && item.ItemDefinitionId is not null
                && items.ContainsKey(item.ItemDefinitionId))
            .Select(item =>
            {
                var definition = items[item.ItemDefinitionId!];
                return new NpcInventoryMerchantOfferView(
                    item.OfferKey,
                    NpcMerchantOfferPolicy.BuildVersionToken(item),
                    item.RowVersion,
                    definition.Id,
                    definition.Name,
                    definition.Description,
                    definition.IconKey,
                    definition.Rarity,
                    item.CurrencyType==ShopRules.Tokens?"Tokens":item.CurrencyType,
                    item.UnitPrice,
                    item.GrantedQuantity,
                    item.MaximumPurchaseQuantity,
                    item.AvailableUntil);
            })
            .ToList();

        var activeMerchantOffers = await db.NpcMerchantOffers.AsNoTracking()
            .Where(item => item.NpcDefinitionId == npcDefinitionId
                && item.IsEnabled
                && (!item.AvailableFrom.HasValue || item.AvailableFrom.Value <= now)
                && (!item.AvailableUntil.HasValue || item.AvailableUntil.Value > now))
            .ToListAsync(cancellationToken);
        var canSell = activeMerchantOffers.Any(NpcMerchantOfferPolicy.HasSupportedTarget);
        var sellItems = canSell
            ? await resaleService.BuildSellItemsAsync(characterId, now, cancellationToken)
            : Array.Empty<NpcVendorSellItemView>();
        long? tokens=null;
        if(views.Any(o=>o.CurrencyType=="Tokens"))
            tokens=await db.CharacterCurrencyBalances.AsNoTracking().Where(r=>r.CharacterId==characterId && r.CurrencyType==ShopRules.Tokens)
                .Select(r=>r.Balance).SingleOrDefaultAsync(cancellationToken);
        return new NpcInventoryMerchantCatalogueView(
            npcActorId,
            npcDefinitionId,
            balance.Balance,
            balance.RowVersion,
            inventory,
            views,
            sellItems,
            canSell,
            now){FrostlightBalance=tokens};
    }

    public Task<NpcInventoryMerchantPurchaseView> PurchaseAsync(
        EconomyActor actor,
        string characterName,
        Guid npcActorId,
        string npcDefinitionId,
        NpcInventoryMerchantPurchaseCommand command,
        CancellationToken cancellationToken = default)
    {
        var offerKey = command.OfferKey?.Trim() ?? string.Empty;
        var version = command.ExpectedOfferVersionToken?.Trim().ToLowerInvariant() ?? string.Empty;
        if (actor.UserId == Guid.Empty || actor.SessionId == Guid.Empty || actor.CharacterId == Guid.Empty
            || command.ClientActionId == Guid.Empty
            || offerKey.Length == 0
            || version.Length != NpcMerchantOfferPolicy.VersionTokenLength
            || command.Quantity is < 1 or > NpcInventoryMerchantPolicy.MaximumRequestedQuantity)
        {
            return Task.FromResult(Rejected(command.ClientActionId, "invalid_npc_purchase_request", "The NPC purchase request is invalid.", timeProvider.GetUtcNow()));
        }

        var requestHash = EconomyRequestHasher.Hash(new
        {
            actor.CharacterId,
            npcActorId,
            npcDefinitionId,
            offerKey,
            command.Quantity,
            expectedOfferVersionToken = version,
            command.ExpectedGoldRowVersion,
            command.ExpectedInventoryRowVersion,
            channel = NpcInventoryMerchantPolicy.PurchaseChannel
        });

        return executor.ExecuteAsync(
            NpcInventoryMerchantPolicy.OperationType,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                await inventoryCapacity.EnsureStateAsync(actor.CharacterId, now, ct);
                await EnsureGoldBalanceAsync(actor.CharacterId, now, ct);
                // Ensure newly initialized inventory/Gold rows exist before the canonical row-lock queries.
                await db.SaveChangesAsync(ct);
                await economyLocks.LockNpcMerchantOfferAsync(offerKey, ct);
                await economyLocks.LockInventoryStatesAsync([actor.CharacterId], ct);
                await economyLocks.LockDestinationStacksAsync([actor.CharacterId], ct);
                await economyLocks.LockGoldBalancesAsync([actor.CharacterId], ct);

                var acquire = await operationAuthority.AcquireAsync(
                    actor,
                    NpcInventoryMerchantPolicy.OperationType,
                    command.ClientActionId,
                    requestHash,
                    now,
                    ct);
                if (!acquire.Acquired)
                {
                    if (acquire.HashMismatch)
                        return Rejected(command.ClientActionId, "client_action_reused_with_different_request", "This client action ID was already used for another NPC purchase.", now);
                    var replay = Deserialize<NpcInventoryMerchantPurchaseView>(acquire.Operation.ResultSnapshot);
                    return replay is null
                        ? Rejected(command.ClientActionId, "npc_purchase_replay_unavailable", "The original NPC purchase result could not be restored.", now)
                        : replay with { IsReplay = true };
                }

                var operation = acquire.Operation;
                var inventoryState = await db.CharacterInventoryStates.FirstAsync(item => item.CharacterId == actor.CharacterId, ct);
                var balance = await db.CharacterCurrencyBalances.FirstAsync(item => item.CharacterId == actor.CharacterId && item.CurrencyType == EconomyPolicy.GoldCurrencyType, ct);
                if (inventoryState.RowVersion != command.ExpectedInventoryRowVersion)
                    return RejectOperation(operation, command.ClientActionId, "inventory_state_changed", "The character inventory changed. Refresh the merchant catalogue.", now);


                var offer = await db.NpcMerchantOffers.FirstOrDefaultAsync(item => item.OfferKey == offerKey && item.NpcDefinitionId == npcDefinitionId, ct);
                if (offer is null)
                    return RejectOperation(operation, command.ClientActionId, "npc_offer_not_found", "That offer is not in this NPC's catalogue.", now);
                bool useTokens=offer.CurrencyType==ShopRules.Tokens;
                if(!useTokens && balance.RowVersion!=command.ExpectedGoldRowVersion)
                    return RejectOperation(operation,command.ClientActionId,"gold_balance_changed","The selected character's Gold balance changed. Refresh the merchant catalogue.",now);
                if (!NpcMerchantOfferPolicy.IsAvailable(offer, now)
                    || !NpcMerchantOfferPolicy.HasSupportedTarget(offer)
                    || !string.Equals(offer.OfferType, NpcMerchantOfferPolicy.InventoryItemOfferType, StringComparison.Ordinal)
                    || !ShopRules.Supported(npcDefinitionId,offer.CurrencyType)
                    || (useTokens && FestivalJournal.Open(now) is not {Calendar.StaffOnly:false})
                    || offer.UnitPrice <= 0 || offer.GrantedQuantity <= 0 || offer.MaximumPurchaseQuantity <= 0)
                    return RejectOperation(operation, command.ClientActionId, "npc_offer_invalid", "That server-authored merchant offer is invalid or unavailable.", now);
                if (command.Quantity > offer.MaximumPurchaseQuantity)
                    return RejectOperation(operation, command.ClientActionId, "npc_purchase_quantity_exceeded", "That purchase quantity exceeds the offer limit.", now);

                var currentVersion = NpcMerchantOfferPolicy.BuildVersionToken(offer);
                if (!string.Equals(currentVersion, version, StringComparison.Ordinal))
                    return RejectOperation(operation, command.ClientActionId, "npc_offer_changed", "The offer or price changed. Refresh the merchant catalogue.", now);

                var itemDefinition = await db.ItemDefinitions.FirstOrDefaultAsync(item => item.Id == offer.ItemDefinitionId && item.IsEnabled, ct);
                if (itemDefinition is null)
                    return RejectOperation(operation, command.ClientActionId, "npc_offer_item_unavailable", "The offered item is not enabled.", now);

                Guid? furnishingHomeId = null;
                var homeFurnitureDefinition = HomeFurnitureCatalog.Find(itemDefinition.Id);
                if (homeFurnitureDefinition is not null)
                {
                    if (HomeFurnitureCatalog.PermanentFixtures.Any(value =>
                        string.Equals(value.ItemDefinitionId, itemDefinition.Id, StringComparison.Ordinal)))
                    {
                        return RejectOperation(operation, command.ClientActionId, "npc_offer_permanent_home_fixture", "Permanent Home fixtures cannot be purchased as inventory items.", now);
                    }
                    if (itemDefinition.StackLimit != 1)
                    {
                        return RejectOperation(operation, command.ClientActionId, "npc_offer_furnishing_invalid", "That Home furnishing is not configured as a singleton inventory item.", now);
                    }
                    furnishingHomeId = await db.AccountHomes.AsNoTracking()
                        .Where(value => value.UserId == actor.UserId)
                        .Select(value => (Guid?)value.Id)
                        .FirstOrDefaultAsync(ct);
                    if (!furnishingHomeId.HasValue)
                    {
                        return RejectOperation(operation, command.ClientActionId, "npc_offer_home_unavailable", "An account Home is required before purchasing this furnishing.", now);
                    }
                }

                var grantedQuantity = checked(command.Quantity * offer.GrantedQuantity);
                var totalPrice = checked(command.Quantity * offer.UnitPrice);
                var capacity = await inventoryCapacity.SimulateIncomingAsync(
                    actor.CharacterId,
                    [new IncomingInventoryStack(itemDefinition.Id, EconomyPolicy.ResolveInitialBindingStatus(itemDefinition.BindingRule), "{}", grantedQuantity, itemDefinition.StackLimit)],
                    now,
                    ct);
                if (!capacity.Success)
                    return RejectOperation(operation, command.ClientActionId, capacity.ResultCode, capacity.Message, now);

                long goldBefore=balance.Balance, goldAfter=balance.Balance, goldVersion=balance.RowVersion;
                long? tokensAfter=null;
                if(useTokens)
                {
                    var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(r=>r.CharacterId==actor.CharacterId &&
                        r.CurrencyType==ShopRules.Tokens,ct);
                    if(wallet==null || wallet.Balance<totalPrice)
                        return RejectOperation(operation,command.ClientActionId,"insufficient_tokens","Not enough Frostlight Tokens.",now);
                    FrostlightWallet.Stage(db,wallet,-totalPrice,command.ClientActionId,NpcInventoryMerchantPolicy.OperationType,operation.Id.ToString("D"),now);
                    tokensAfter=wallet.Balance;
                }
                else
                {
                    var debit=await goldAuthority.DebitAsync(actor.CharacterId,totalPrice,NpcInventoryMerchantPolicy.OperationType,
                        operation.Id.ToString("D"),command.ClientActionId,
                        new {npcActorId,npcDefinitionId,offerKey,currentVersion,command.Quantity,grantedQuantity,totalPrice},now,ct);
                    if(!debit.Success)return RejectOperation(operation,command.ClientActionId,debit.ResultCode,debit.Message,now);
                    goldBefore=debit.BalanceBefore;
                    goldAfter=debit.BalanceAfter;
                    goldVersion=debit.RowVersion;
                }

                var addition = await inventoryMutation.AddAsync(actor.CharacterId, itemDefinition, grantedQuantity, now, operation.Id, ct);
                if (!addition.Success)
                    throw new InvalidOperationException($"The locked NPC purchase inventory addition failed after payment staging: {addition.ResultCode}.");

                IReadOnlyDictionary<Guid, Guid> furnishingLinks = new Dictionary<Guid, Guid>();
                if (furnishingHomeId.HasValue)
                {
                    furnishingLinks = await homeFurnitureService.StageInventoryBackedFurnishingAcquisitionsAsync(
                        furnishingHomeId.Value,
                        actor.CharacterId,
                        itemDefinition,
                        "purchase",
                        addition.Lines,
                        now,
                        ct);
                    if (furnishingLinks.Count != grantedQuantity)
                    {
                        throw new InvalidOperationException(
                            "The authoritative Home furnishing ownership rows did not match the purchased singleton inventory items.");
                    }
                }

                var receiptId = Guid.NewGuid();
                var preliminary = new NpcInventoryMerchantPurchaseReceiptView(
                    receiptId,
                    operation.Id,
                    npcActorId,
                    npcDefinitionId,
                    actor.CharacterId,
                    offer.OfferKey,
                    currentVersion,
                    offer.RowVersion,
                    itemDefinition.Id,
                    itemDefinition.Name,
                    command.Quantity,
                    grantedQuantity,
                    offer.UnitPrice,
                    totalPrice,
                    goldBefore,
                    goldAfter,
                    addition.ContentRevision,
                    addition.LayoutRevision,
                    now,
                    string.Empty,
                    PhaseInfo.Phase){CurrencyType=offer.CurrencyType,FrostlightBalanceAfter=tokensAfter};
                var resultHash = EconomyRequestHasher.Hash(preliminary with { ResultHash = string.Empty });
                var receipt = preliminary with { ResultHash = resultHash };
                db.EconomyReceipts.Add(new EconomyReceiptEntity
                {
                    Id = receiptId,
                    OperationId = operation.Id,
                    ReceiptType = NpcInventoryMerchantPolicy.ReceiptType,
                    CharacterLowId = actor.CharacterId,
                    CharacterLowNameSnapshot = characterName,
                    CharacterHighId = actor.CharacterId,
                    CharacterHighNameSnapshot = characterName,
                    FinalRevision = addition.ContentRevision,
                    ResultHash = resultHash,
                    ServerPhase = PhaseInfo.Phase,
                    SnapshotJson = JsonSerializer.Serialize(receipt, JsonOptions),
                    CompletedAt = now
                });
                var lineNumber = 1;
                foreach (var line in addition.Lines)
                {
                    db.EconomyReceiptItemLines.Add(new EconomyReceiptItemLineEntity
                    {
                        Id = Guid.NewGuid(),
                        ReceiptId = receiptId,
                        LineNumber = lineNumber++,
                        ItemDefinitionId = itemDefinition.Id,
                        ItemNameSnapshot = itemDefinition.Name,
                        RaritySnapshot = itemDefinition.Rarity,
                        Quantity = line.Quantity,
                        SourceCharacterId = actor.CharacterId,
                        DestinationCharacterId = actor.CharacterId,
                        SourceInventoryItemId = Guid.Empty,
                        DestinationInventoryItemId = line.InventoryItemId,
                        MetadataJson = JsonSerializer.Serialize(new
                        {
                            npcActorId,
                            npcDefinitionId,
                            offerKey = offer.OfferKey,
                            offerVersionToken = currentVersion,
                            offerRowVersion = offer.RowVersion,
                            offer.CurrencyType, unitPrice = offer.UnitPrice,
                            totalPrice,
                            homeFurnishingId = furnishingLinks.GetValueOrDefault(line.InventoryItemId),
                            sourceContainer = NpcInventoryMerchantPolicy.PurchaseChannel,
                            destinationContainer = "inventory",
                            line.EventType
                        }, JsonOptions)
                    });
                }
                foreach (var provenance in db.ItemProvenanceEvents.Local
                    .Where(item => item.OperationId == operation.Id))
                {
                    provenance.ReceiptId = receiptId;
                    provenance.EventType = NpcInventoryMerchantPolicy.OperationType;
                    provenance.MetadataJson = JsonSerializer.Serialize(new
                    {
                        npcActorId,
                        npcDefinitionId,
                        offerKey = offer.OfferKey,
                        offerVersionToken = currentVersion,
                        offerRowVersion = offer.RowVersion,
                        offer.CurrencyType, unitPrice = offer.UnitPrice,
                        totalPrice,
                        homeFurnishingId = furnishingLinks.GetValueOrDefault(provenance.InventoryItemId),
                        source = NpcInventoryMerchantPolicy.PurchaseChannel
                    }, JsonOptions);
                }

                // The canonical snapshot query is database-backed; flush inside this
                // serializable transaction so the returned inventory includes the new stacks.
                await db.SaveChangesAsync(ct);
                var inventory = await inventoryCapacity.BuildSnapshotAsync(actor.CharacterId, now, ct);
                var view = new NpcInventoryMerchantPurchaseView(
                    true,
                    false,
                    "npc_inventory_purchase_completed",
                    $"Purchased {grantedQuantity} × {itemDefinition.Name}.",
                    command.ClientActionId,
                    receipt,
                    inventory,
                    goldAfter,
                    goldVersion,
                    now);
                EconomyOperationAuthority.Complete(operation, view.ResultCode, JsonSerializer.Serialize(view, JsonOptions), now, receiptId);
                return view;
            },
            cancellationToken);
    }

    private async Task<CharacterCurrencyBalanceEntity> EnsureGoldBalanceAsync(Guid characterId, DateTimeOffset now, CancellationToken ct)
    {
        var balance = db.CharacterCurrencyBalances.Local.FirstOrDefault(item => item.CharacterId == characterId && item.CurrencyType == EconomyPolicy.GoldCurrencyType)
            ?? await db.CharacterCurrencyBalances.FirstOrDefaultAsync(item => item.CharacterId == characterId && item.CurrencyType == EconomyPolicy.GoldCurrencyType, ct);
        if (balance is null)
        {
            balance = new CharacterCurrencyBalanceEntity
            {
                CharacterId = characterId,
                CurrencyType = EconomyPolicy.GoldCurrencyType,
                Balance = 0,
                RowVersion = 1,
                UpdatedAt = now
            };
            db.CharacterCurrencyBalances.Add(balance);
        }
        return balance;
    }

    private static NpcInventoryMerchantPurchaseView RejectOperation(
        EconomyOperationEntity operation,
        Guid clientActionId,
        string resultCode,
        string message,
        DateTimeOffset now)
    {
        var view = Rejected(clientActionId, resultCode, message, now);
        EconomyOperationAuthority.Reject(operation, resultCode, JsonSerializer.Serialize(view, JsonOptions), now);
        return view;
    }

    private static NpcInventoryMerchantPurchaseView Rejected(Guid clientActionId, string code, string message, DateTimeOffset now) =>
        new(false, false, code, message, clientActionId, null, null, 0, 0, now);

    private static T? Deserialize<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return default;
        try { return JsonSerializer.Deserialize<T>(json, JsonOptions); }
        catch (JsonException) { return default; }
    }
}
