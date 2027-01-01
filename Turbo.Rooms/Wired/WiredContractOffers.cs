using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;

namespace Turbo.Rooms.Wired;

/// <summary>
/// How a player's offer stands against a contract: the elements of one option are all needed,
/// credits are paid in credit furni, a furni element counts the offered furni of its type, and
/// what the options are met by adds up (<see cref="Fit"/>).
/// </summary>
public static class WiredContractOffers
{
    /// <summary>The credits an offer's credit furni are worth.</summary>
    public static int Credits(IEnumerable<FurnitureItemSnapshot> offer) =>
        offer.Sum(item =>
            CreditFurniValue.TryParse(item.Definition.Name, out var value) ? value : 0
        );

    /// <summary>
    /// Whether the player may put this item in: something tradeable that sits in no room, and
    /// for a contract with requirements, credit furni or furni of a type some option asks for.
    /// Credit furni count as credits alone, and one too many of those is
    /// <see cref="Refuses"/>'s to say, also where no option asks for any, or one asks for that very
    /// furni (official client capture 2026-12-25, qlab-ctx69 and ctx70: a bronze coin offered for a
    /// duck, and for a bronze coin as furni, answered 5).
    /// </summary>
    public static bool CanOffer(WiredContractTradeRequest request, FurnitureItemSnapshot item)
    {
        if (!item.Definition.CanTrade || item.RoomId > 0)
            return false;

        if (request.IsDonation)
            return request.DonationType switch
            {
                TradeRequirementType.AnyCoins => IsCredits(item),
                TradeRequirementType.AnyFurni => !IsCredits(item),
                _ => true,
            };

        if (IsCredits(item))
            return true;

        var type = ChestItemTypes.Of(item.Definition, item.StuffData);

        return GiveRules(request.Contract)
            .SelectMany(x => x.Nodes)
            .Any(x => x.Type == TradeRequirementNodeType.Furni && x.ItemType == type);
    }

    /// <summary>
    /// Why the contract takes no more of what this item is, or null when it does. Habbo takes
    /// nothing at all once the requirements are met as often as they may be, and else no more of
    /// one type than the option that asks most of it, times the multiplier (official client
    /// capture 2026-12-25, qlab-ctx60 to ctx62: of "two ducks and a plinth" a second plinth
    /// answered 5, and of "two ducks or a plinth" a duck after the plinth 4).
    /// </summary>
    public static WiredTradeErrorType? Refuses(
        WiredContractTradeRequest request,
        IReadOnlyList<FurnitureItemSnapshot> offer,
        FurnitureItemSnapshot item
    )
    {
        if (request.IsDonation)
            return null;

        if (Fit(request, offer).Times >= request.Multiplier)
            return WiredTradeErrorType.RequirementsAlreadyMet;

        var isCredits = IsCredits(item);
        var type = ChestItemTypes.Of(item.Definition, item.StuffData);
        var offered = isCredits
            ? Credits(offer)
            : offer.Count(x =>
                !IsCredits(x) && ChestItemTypes.Of(x.Definition, x.StuffData) == type
            );
        var most = GiveRules(request.Contract)
            .Max(rule =>
                rule.Nodes.Where(x =>
                        isCredits
                            ? x.Type == TradeRequirementNodeType.Coin
                            : x.Type == TradeRequirementNodeType.Furni && x.ItemType == type
                    )
                    .Sum(x => (long)x.Amount)
            );

        return offered >= most * request.Multiplier
            ? WiredTradeErrorType.ExceedsOfferRequirements
            : null;
    }

    /// <summary>
    /// How often the offer meets the requirements, as the trade window and
    /// <c>@transaction.current_multiplier</c> count it: never for a donation, which has none.
    /// </summary>
    public static int TimesMet(
        WiredContractTradeRequest request,
        IReadOnlyList<FurnitureItemSnapshot> offer
    ) => request.IsDonation ? 0 : Fit(request, offer).Times;

    /// <summary>
    /// How often the window shows a trade's reward, which is what the chests set aside for it:
    /// all the times it must go through, or for an auto-multiplier as often as it is met now.
    /// </summary>
    public static int TimesShown(
        WiredContractTradeRequest request,
        IReadOnlyList<FurnitureItemSnapshot> offer
    ) => TimesToCarryOut(request, TimesMet(request, offer));

    /// <summary>
    /// How often the offer meets the options together, at most as often as it may, and whether
    /// that uses all of it. Habbo takes the options in their order, each as often as what the ones
    /// before it left allows, and looks for no better split (official client capture 2026-12-25,
    /// qlab-ctx60 to ctx62: "two ducks or a plinth" was met twice by two ducks and a plinth, and
    /// "two ducks or five" left one of five over). Credits count the same (qlab-ctx69).
    /// </summary>
    private static (int Times, bool UsesAll) Fit(
        WiredContractTradeRequest request,
        IReadOnlyList<FurnitureItemSnapshot> offer
    )
    {
        var credits = Credits(offer);
        var left = offer
            .Where(x => !IsCredits(x))
            .GroupBy(x => ChestItemTypes.Of(x.Definition, x.StuffData))
            .ToDictionary(x => x.Key, x => x.Count());
        var total = 0;

        foreach (var rule in GiveRules(request.Contract))
        {
            if (rule.Nodes.IsDefaultOrEmpty)
                continue;

            // Two elements of one type are needed together.
            var needs = rule
                .Nodes.GroupBy(x => (x.Type, x.ItemType))
                .Select(x => x.First() with { Amount = x.Sum(node => node.Amount) })
                .ToList();
            var times = Math.Min(needs.Min(TimesCovered), request.Multiplier - total);

            if (times <= 0)
                continue;

            foreach (var need in needs)
            {
                if (need.Type == TradeRequirementNodeType.Coin)
                    credits -= need.Amount * times;
                else
                    left[need.ItemType!] -= need.Amount * times;
            }

            total += times;
        }

        return (total, credits == 0 && left.Values.All(count => count == 0));

        int TimesCovered(TradeRequirementNodeSnapshot node) =>
            node.Amount <= 0 ? 0
            : node.Type == TradeRequirementNodeType.Coin ? credits / node.Amount
            : node.ItemType is { } type ? left.GetValueOrDefault(type) / node.Amount
            : 0;
    }

    /// <summary>How many times the trade goes through when it is confirmed with an offer met this often.</summary>
    public static int TimesToCarryOut(WiredContractTradeRequest request, int timesMet) =>
        request.RulesType switch
        {
            TradeRequirementRulesType.Multiplier => request.Multiplier,
            TradeRequirementRulesType.AutoMultiplier => Math.Min(timesMet, request.Multiplier),
            _ => 1,
        };

    /// <summary>
    /// Whether the trade would go through with this offer: anything at all for a donation, else
    /// the requirements met as often as they must be with nothing left over. All of it is then
    /// taken (official client capture 2026-12-25, qlab-ctx60 to ctx62: three ducks against "two
    /// ducks", up to three times, could be accepted only once one was taken back).
    /// </summary>
    public static bool CanAccept(
        WiredContractTradeRequest request,
        IReadOnlyList<FurnitureItemSnapshot> offer
    )
    {
        if (request.IsDonation)
            return offer.Count > 0;

        var (times, usesAll) = Fit(request, offer);

        return usesAll
            && times
                >= (
                    request.RulesType == TradeRequirementRulesType.Multiplier
                        ? request.Multiplier
                        : 1
                );
    }

    /// <summary>
    /// Whether the contract can make a transaction at all. A reward or a trade that gives nothing
    /// cannot: Habbo started none with a fresh reward or trade contract (official client capture
    /// 2026-10-24, wired matrix action.47.B3, 2 of 2), while a payment that asks for nothing
    /// takes a donation of anything (action.47.B1). That a trade needs only something to give is
    /// inferred: the fresh one asked for nothing either.
    /// </summary>
    public static bool CanMakeTransaction(WiredContractSnapshot contract) =>
        contract.Type == WiredContractType.Payment || Reward(contract, 1) is not null;

    /// <summary>
    /// The kinds of chest the contract moves something into or out of, in any of its options:
    /// Habbo starts it only with a usable chest of each (official client capture 2026-12-25,
    /// qlab-ctx67 and ctx68: "a credit or a duck" answered 15 with only the credit chest picked, and
    /// with only the furni chest).
    /// </summary>
    public static ImmutableHashSet<WiredChestKind> ChestKinds(WiredContractSnapshot contract) =>
        [
            .. GiveRules(contract)
                .Concat(contract.Definition.YouGet is { } reward ? [reward] : [])
                .Where(rule => !rule.Nodes.IsDefaultOrEmpty)
                .SelectMany(rule => rule.Nodes)
                .Select(node =>
                    node.Type == TradeRequirementNodeType.Coin
                        ? WiredChestKind.Coins
                        : WiredChestKind.Furni
                ),
        ];

    /// <summary>What the contract gives, the given number of times; null when it gives nothing.</summary>
    public static TradeRequirementRuleSnapshot? Reward(WiredContractSnapshot contract, int times) =>
        contract.Definition.YouGet is { Nodes.IsDefaultOrEmpty: false } rule
            ? new()
            {
                Nodes =
                [
                    .. rule.Nodes.Select(node =>
                        node with
                        {
                            Amount = (int)Math.Min((long)node.Amount * times, int.MaxValue),
                        }
                    ),
                ],
            }
            : null;

    private static bool IsCredits(FurnitureItemSnapshot item) =>
        CreditFurniValue.TryParse(item.Definition.Name, out _);

    private static IReadOnlyList<TradeRequirementRuleSnapshot> GiveRules(
        WiredContractSnapshot contract
    ) =>
        contract.Definition.YouGive is { IsDefault: false } rules
            ? rules
            : Array.Empty<TradeRequirementRuleSnapshot>();
}
