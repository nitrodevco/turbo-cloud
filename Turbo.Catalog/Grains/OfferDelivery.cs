using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Catalog.Exceptions;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Catalog.Grains;

/// <summary>
/// Handing over what an offer holds, for every way to get one: bought, a targeted offer, a club
/// gift. An offer is parts, each saved by the grain that owns it (the inventory, the effects, the
/// badges, the memberships), and each save counts its part on the charge. The first part decides
/// whether the purchase stands; what fails after it is owed and handed over later
/// (docs/purchases.md).
/// </summary>
internal static class OfferDelivery
{
    /// <summary>
    /// The parts of <paramref name="units"/> of an offer, in the order they are handed over. The
    /// goods come first: they are made from the offer and what the buyer typed, which the charge
    /// does not keep, so they are never what is left owing. Throws for an effect product that
    /// names no effect.
    /// </summary>
    public static ImmutableArray<OwedPart> PartsOf(CatalogOfferSnapshot offer, int units)
    {
        var parts = ImmutableArray.CreateBuilder<OwedPart>();
        var effects = EffectProducts.CountCopies(offer.Products, units)
            ?? throw new InvalidOperationException(
                $"An effect product of offer {offer.Id} names no effect."
            );

        foreach (var (effectId, copies) in effects)
            parts.Add(
                new OwedPart
                {
                    Type = OwedPartType.Effect,
                    Id = effectId,
                    Amount = (int)Math.Min(copies, int.MaxValue),
                }
            );

        parts.AddRange(BadgePartsOf(offer));

        var furni = FurniLimitIncreaseOf(offer, units);

        if (furni > 0)
            parts.Add(
                new OwedPart
                {
                    Type = OwedPartType.FurniLimit,
                    Amount = (int)Math.Min(furni, int.MaxValue),
                }
            );

        // One part per type, not per product, so a buyer is told once about each membership. Last,
        // as extending one tells the buyer it happened.
        parts.AddRange(
            offer
                .Products.Where(x => x is { SubscriptionType: not null, SubscriptionDays: > 0 })
                .GroupBy(x => x.SubscriptionType!.Value)
                .Select(x => new OwedPart
                {
                    Type = OwedPartType.Membership,
                    Id = (int)x.Key,
                    Amount = x.Sum(product => product.SubscriptionDays) * units,
                })
        );

        // An offer that holds nothing is the inventory's to say so.
        if (parts.Count == 0 || offer.Products.Any(IsInventoryProduct))
            parts.Insert(0, new OwedPart { Type = OwedPartType.Goods });

        return parts.ToImmutable();
    }

    /// <summary>The badges an offer gives, each once.</summary>
    public static IEnumerable<OwedPart> BadgePartsOf(CatalogOfferSnapshot offer) =>
        offer
            .Products.Where(x =>
                x.ProductType == ProductType.Badge && !string.IsNullOrWhiteSpace(x.ExtraParam)
            )
            .Select(x => x.ExtraParam!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(code => new OwedPart { Type = OwedPartType.Badge, Code = code });

    /// <summary>What the offer adds to the buyer's Builders Club furni limit; zero for most.</summary>
    public static long FurniLimitIncreaseOf(CatalogOfferSnapshot offer, int units) =>
        offer
            .Products.Where(x => x.SubscriptionType == SubscriptionType.BuildersClub)
            .Sum(x => (long)x.FurniLimitIncrease) * units;

    /// <summary>
    /// Gives the player <paramref name="units"/> of an offer, whose parts are
    /// <paramref name="parts"/>. Answers the furni made, none for an offer without furni.
    /// </summary>
    public static Task<IReadOnlyList<FurnitureItemSnapshot>?> HandOverOfferAsync(
        this IGrainFactory factory,
        PlayerId player,
        CatalogOfferSnapshot offer,
        ImmutableArray<OwedPart> parts,
        string extraParam,
        int units,
        MovementCause cause,
        ILogger logger,
        CancellationToken ct
    ) =>
        factory.HandOverAsync<IReadOnlyList<FurnitureItemSnapshot>>(
            player,
            parts,
            async goodsCause =>
                await factory
                    .GetInventoryGrain(player)
                    .GrantCatalogOfferAsync(offer, extraParam, units, goodsCause, ct)
                    .ConfigureAwait(true),
            [],
            cause,
            logger,
            ct
        );

    /// <summary>
    /// Hands over the parts in order. <paramref name="goods"/> makes the goods, null when they
    /// could not be made, and what it answers is the answer; without goods it is
    /// <paramref name="withoutGoods"/>. A failure of the first part is the caller's: nothing was
    /// handed over. A later one of a paid purchase is logged, and what is left stays owed.
    /// </summary>
    public static async Task<T?> HandOverAsync<T>(
        this IGrainFactory factory,
        PlayerId player,
        ImmutableArray<OwedPart> parts,
        Func<MovementCause, Task<T?>> goods,
        T? withoutGoods,
        MovementCause cause,
        ILogger logger,
        CancellationToken ct
    )
        where T : class
    {
        var made = withoutGoods;

        for (var i = 0; i < parts.Length; i++)
        {
            var partCause = cause.Charge is null
                ? cause
                : cause.HandingOver(new ChargePart(i, parts.Length));

            try
            {
                if (parts[i].Type != OwedPartType.Goods)
                {
                    await factory
                        .HandOverPartAsync(player, parts[i], partCause, ct)
                        .ConfigureAwait(true);

                    continue;
                }

                made = await goods(partCause).ConfigureAwait(true);

                if (made is null)
                    return null;
            }
            catch (Exception ex) when (i > 0 && cause.Charge is not null)
            {
                logger.LogError(
                    ex,
                    "{Part} {PartId}{PartCode} that player {PlayerId} bought (operation {OperationId}) could not be handed over; it is owed and handed over later",
                    parts[i].Type,
                    parts[i].Id,
                    parts[i].Code,
                    player,
                    cause.OperationId
                );

                break;
            }
        }

        return made;
    }

    /// <summary>
    /// Hands over what is left of a purchase that was partly handed over. Throws when a part still
    /// cannot be given: it stays owed.
    /// </summary>
    public static async Task HandOverRestAsync(
        this IGrainFactory factory,
        OpenChargeSnapshot charge,
        CancellationToken ct
    )
    {
        for (var i = charge.HandedOver; i < charge.Owed.Length; i++)
            await factory
                .HandOverPartAsync(
                    charge.PlayerId,
                    charge.Owed[i],
                    charge.Cause.HandingOver(new ChargePart(i, charge.Owed.Length)),
                    ct
                )
                .ConfigureAwait(true);
    }

    private static async Task HandOverPartAsync(
        this IGrainFactory factory,
        PlayerId player,
        OwedPart part,
        MovementCause cause,
        CancellationToken ct
    )
    {
        switch (part.Type)
        {
            case OwedPartType.Effect:
            {
                var result = await factory
                    .GetPlayerEffectGrain(player)
                    .GivePurchasedEffectAsync(part.Id, part.Amount, cause, ct)
                    .ConfigureAwait(true);

                if (result != EffectGrantResult.Granted)
                    throw new CatalogPurchaseException(EffectProducts.ErrorFor(result));

                break;
            }
            case OwedPartType.Badge:
                if (
                    await factory
                        .GetPlayerBadgeGrain(player)
                        .GivePurchasedBadgeAsync(part.Code, cause, ct)
                        .ConfigureAwait(true) || cause.Charge is not { } paid
                )
                    break;

                // They have it already. Nothing else was handed over yet: the price goes back.
                if (paid.Index == 0)
                    throw new CatalogPurchaseException(CatalogPurchaseErrorType.BadgeOwned);

                await factory
                    .GetPlayerWalletGrain(player)
                    .SettleChargeAsync(cause, ct)
                    .ConfigureAwait(true);
                break;
            case OwedPartType.FurniLimit:
                if (
                    !await factory
                        .GetPlayerSubscriptionGrain(player)
                        .RaisePurchasedFurniLimitAsync(part.Amount, cause, ct)
                        .ConfigureAwait(true)
                )
                    throw new CatalogPurchaseException(CatalogPurchaseErrorType.PurchaseFailed);

                break;
            case OwedPartType.Membership:
                await factory
                    .GetPlayerSubscriptionGrain(player)
                    .ExtendPurchasedAsync((SubscriptionType)part.Id, part.Amount, cause, ct)
                    .ConfigureAwait(true);
                break;
            default:
                throw new InvalidOperationException(
                    $"{part.Type} of operation {cause.OperationId} cannot be handed over from what the charge keeps."
                );
        }
    }

    private static bool IsInventoryProduct(CatalogProductSnapshot product) =>
        product.ProductType
            is ProductType.Floor
                or ProductType.Wall
                or ProductType.Pet
                or ProductType.Robot;
}
