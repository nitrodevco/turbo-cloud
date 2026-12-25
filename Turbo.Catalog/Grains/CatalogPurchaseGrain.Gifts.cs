using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Catalog.Exceptions;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Policies;

namespace Turbo.Catalog.Grains;

internal sealed partial class CatalogPurchaseGrain
{
    /// <summary>
    /// Buys an offer for someone else. Everything that can refuse it (the offer, the wrapping,
    /// the note, the receiver) is checked before any money moves; the receiver's inventory then
    /// wraps it, and a failure there refunds the buyer. A gift holds one piece of furni, because
    /// a present opens into one item, or one membership, which whoever opens it is given.
    /// </summary>
    public async Task<CatalogOfferSnapshot> PurchaseOfferAsGiftAsync(
        CatalogGiftRequest request,
        CancellationToken ct
    )
    {
        var buyerId = this.GetPlayerId();
        var wrapping = _giftWrappingProvider.GetWrapping();

        await ValidateNotSafetyLockedAsync(ct);

        if (!wrapping.Enabled)
        {
            _logger.LogWarning(
                "Player {PlayerId} tried to buy offer {OfferId} as a gift while gifting is off",
                buyerId,
                request.OfferId
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        var snapshot = await _catalogService.GetCatalogSnapshotForPlayerAsync(
            CatalogType.Normal,
            this.GetPlayerId(),
            ct
        );

        if (
            !snapshot.OffersById.TryGetValue(request.OfferId, out var offer)
            || !offer.Visible
            || offer.ClubGiftDaysRequired is not null
        )
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.OfferNotFound);

        var (product, productCode) = GetGiftableProduct(offer, buyerId);
        var paidWrapping = IsPaidWrapping(request, wrapping, buyerId);
        var presentDefinitionId = GetPresentDefinitionId(request.SpriteId, buyerId);
        var message = PrepareGiftMessage(request.Message);

        await ValidateClubLevelAsync(offer, ct);

        var extraParam = PrepareTrophyInscription(offer, request.ExtraParam);

        ValidateProductStuffData(offer);

        var receiverId = await GetGiftReceiverAsync(request.ReceiverName, buyerId, ct);

        var buyer = await _grainFactory.GetPlayerGrain(buyerId).GetSummaryAsync(ct);
        var showPurchaser = await ShowsPurchaserAsync(request, buyerId, ct);

        // A gift holds one item whatever a policy says of the amount; its price it may change.
        var purchase = new PurchaseRequest(
            buyerId,
            PurchaseKind.Gift,
            CatalogType.Normal,
            offer,
            1,
            receiverId,
            ExtraParam: request.ExtraParam
        );
        var decision = await DecideAsync(purchase, Priced(offer, 1, 1), ct);

        var debitRequests = ToDebitRequests(decision, offer);

        if (paidWrapping)
            AddWrappingPrice(debitRequests, wrapping.Price);

        var cause = MovementCause.New(MovementCauses.CATALOG_GIFT, buyerId.Value, offer.Id);

        await DebitAsync(debitRequests, cause, ct);

        try
        {
            await _grainFactory
                .GetInventoryGrain(receiverId)
                .ReceivePresentAsync(
                    new PresentGrantRequest
                    {
                        Product = product,
                        ExtraParam = extraParam,
                        PresentDefinitionId = presentDefinitionId,
                        BoxType = paidWrapping ? request.BoxType : 0,
                        RibbonType = paidWrapping ? request.RibbonType : 0,
                        Message = message,
                        PurchaserName = showPurchaser ? buyer.Name : null,
                        PurchaserFigure = showPurchaser ? buyer.Figure : null,
                        BuyerName = buyer.Name,
                        ProductCode = productCode,
                    },
                    cause.StartingAt(debitRequests.Count),
                    ct
                );
        }
        catch
        {
            await _grainFactory.RefundAsync(
                buyerId,
                debitRequests,
                cause,
                _logger,
                $"gift of catalog offer {offer.Id}"
            );

            throw;
        }

        _logger.LogInformation(
            "Player {PlayerId} gave offer {OfferId} ({ProductCode}) to player {ReceiverId}",
            buyerId,
            offer.Id,
            productCode,
            receiverId
        );

        _events.PublishCommitted(Completed(purchase, decision, 1, []));

        return offer;
    }

    /// <summary>
    /// Whether the gift tag names its buyer. Hiding it is staff's: the official client offers the
    /// choice to a moderator only and sends it ticked for everyone else
    /// (<c>PurchaseConfirmationDialog.isShowPurchaserName</c>), so a hidden name from a buyer
    /// without <c>catalog.gift.hide_sender</c> is shown all the same.
    /// </summary>
    private async Task<bool> ShowsPurchaserAsync(
        CatalogGiftRequest request,
        PlayerId buyerId,
        CancellationToken ct
    ) =>
        request.ShowPurchaserName
        || !await _grainFactory.HasPermissionAsync(
            buyerId,
            PermissionNodes.Catalog.GIFT_HIDE_SENDER,
            ct
        );

    /// <summary>
    /// The one piece of furni, or the one membership or furni limit upgrade, a giftable offer
    /// holds, and what the client is told the present holds. An offer whose <c>can_gift</c> is off
    /// is refused outright; otherwise anything that cannot sit in a present on
    /// its own is refused: several items, a teleporter (a pair), a limited edition (raffled),
    /// and furni that belongs to its buyer (guild furni for their group, a badge display of
    /// their badge).
    /// </summary>
    private (CatalogProductSnapshot Product, string ProductCode) GetGiftableProduct(
        CatalogOfferSnapshot offer,
        PlayerId buyerId
    )
    {
        // The offer's own can_gift comes first: the client hides the gift button on such an
        // offer, so a gift of one is a client that sent the purchase anyway.
        if (!offer.CanGift)
        {
            _logger.LogWarning(
                "Player {PlayerId} tried to gift offer {OfferId}, which is not giftable (can_gift off)",
                buyerId,
                offer.Id
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        var product = offer.Products.Length == 1 ? offer.Products[0] : null;

        if (product is { SubscriptionType: not null, Quantity: 1 } && GivesMembership(product))
            return (product, offer.LocalizationId);

        var definition = product is not null
            ? _definitionProvider.TryGetDefinition(product.FurniDefinitionId)
            : null;

        if (
            product is null
            || product.ProductType is not (ProductType.Floor or ProductType.Wall)
            || product.Quantity != 1
            || product.UniqueSize > 0
            || definition is null
            || TeleportFurniture.IsLinkedPair(definition.LogicName, definition.Name)
            || GuildFurnitureLogicNames.IsGuildFurniture(definition.LogicName)
            || BadgeDisplayData.IsBadgeDisplay(definition.LogicName)
        )
        {
            _logger.LogWarning(
                "Player {PlayerId} tried to gift offer {OfferId}, which does not hold one piece of furni or one membership a present can carry",
                buyerId,
                offer.Id
            );

            throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
        }

        return (product, definition.Name);
    }

    /// <summary>
    /// Whether the buyer chose a paid wrapping. The free box is one of the default presents with
    /// no style; a paid one is a configured colour, box style and ribbon. Anything else is a
    /// wrapping the dialog never offered.
    /// </summary>
    private bool IsPaidWrapping(
        CatalogGiftRequest request,
        GiftWrappingSnapshot wrapping,
        PlayerId buyerId
    )
    {
        if (
            wrapping.DefaultStuffTypes.Contains(request.SpriteId)
            && request.BoxType == 0
            && request.RibbonType == 0
        )
            return false;

        if (
            wrapping.StuffTypes.Contains(request.SpriteId)
            && wrapping.BoxTypes.Contains(request.BoxType)
            && wrapping.RibbonTypes.Contains(request.RibbonType)
        )
            return true;

        _logger.LogWarning(
            "Player {PlayerId} chose gift wrapping {SpriteId} box {BoxType} ribbon {RibbonType}, which is not offered",
            buyerId,
            request.SpriteId,
            request.BoxType,
            request.RibbonType
        );

        throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
    }

    /// <summary>The furniture definition of the present the client named by sprite.</summary>
    private int GetPresentDefinitionId(int spriteId, PlayerId buyerId)
    {
        var definition = _definitionProvider.TryGetDefinitionBySprite(ProductType.Floor, spriteId);

        if (definition is not null && PresentData.IsPresent(definition.LogicName))
            return definition.Id;

        _logger.LogError(
            "Gift wrapping sprite {SpriteId} chosen by player {PlayerId} is not a present definition",
            spriteId,
            buyerId
        );

        throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);
    }

    /// <summary>The note on the tag: refused when too long to fit, otherwise filtered.</summary>
    private string PrepareGiftMessage(string message)
    {
        var trimmed = message.Trim();

        if (trimmed.Length > _catalogConfig.GiftWrapping.MessageMaxLength)
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.InvalidGiftMessage);

        return _wordFilter.Filter(trimmed);
    }

    /// <summary>
    /// The player a gift is for. A name nobody has is the dialog's "user not found"; a receiver
    /// who has blocked the buyer refuses it.
    /// </summary>
    private async Task<PlayerId> GetGiftReceiverAsync(
        string receiverName,
        PlayerId buyerId,
        CancellationToken ct
    )
    {
        var name = receiverName.Trim();
        var receiverId =
            name.Length > 0
                ? await _grainFactory.GetPlayerDirectoryGrain().GetPlayerIdAsync(name, ct)
                : null;

        if (receiverId is not { } found)
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.ReceiverNotFound);

        if (
            found != buyerId
            && await _grainFactory.GetPlayerMessengerGrain(found).IsBlockingAsync(buyerId, ct)
        )
            throw new CatalogPurchaseException(CatalogPurchaseErrorType.BlockedByReceiver);

        return found;
    }

    /// <summary>A paid wrapping costs credits on top of whatever the offer costs.</summary>
    private static void AddWrappingPrice(List<WalletDebitRequest> debitRequests, int price)
    {
        if (price <= 0)
            return;

        var index = debitRequests.FindIndex(x => x.CurrencyKind == CurrencyKind.Credits);

        if (index < 0)
        {
            debitRequests.Add(
                new WalletDebitRequest { CurrencyKind = CurrencyKind.Credits, Amount = price }
            );

            return;
        }

        debitRequests[index] = debitRequests[index] with
        {
            Amount = debitRequests[index].Amount + price,
        };
    }
}
