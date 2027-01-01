using System;
using System.Linq;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Wired;

/// <summary>
/// What a wired contract may ask and give: what its editor lets a player save, and what a contract
/// copied off another hotel (<see cref="Copies.RoomCopyService"/>) has to keep to as well.
/// </summary>
internal static class WiredContractRules
{
    public const string GENERIC_LAYOUT = "generic";
    private const string GAMES_LAYOUT = "games";

    /// <summary>
    /// The contract as it may be kept, or null when it breaks the editor's rules: the right
    /// sides for its type, at most the configured options and elements, amounts within bounds,
    /// and only furni that exists and may be traded. Credit furni may be asked for as furni: Habbo
    /// saved a contract for one bronze coin and opened its trade (official client capture
    /// 2026-12-25, qlab-ctx64), though the client's window lets no credit furni in for it
    /// (habbo-js <c>WiredTradeRequirementsModel.canOfferFurni</c>).
    /// </summary>
    public static WiredContractSnapshot? Normalize(
        WiredContractSnapshot proposed,
        int contractId,
        WiredContractType type,
        WiredChestConfig config,
        IFurnitureDefinitionProvider definitions
    )
    {
        if (proposed.Type != type)
            return null;

        var give = proposed.Definition.YouGive is { IsDefault: false } rules ? rules : [];
        var get = proposed.Definition.YouGet;

        var needsGive =
            type == WiredContractType.Trade
            || (
                type == WiredContractType.Payment
                && proposed.PaymentMode == WiredContractPaymentMode.Specific
            );

        if (
            give.Length > config.MaxContractRules
            || (needsGive && give.Length == 0)
            || give.Any(rule => !IsValid(rule, config, definitions))
        )
            return null;

        if (
            type != WiredContractType.Payment
            && (get is null || !IsValid(get, config, definitions))
        )
            return null;

        return new()
        {
            ContractId = contractId,
            Type = type,
            Definition = new()
            {
                YouGive = type == WiredContractType.Reward ? [] : give,
                YouGet = type == WiredContractType.Payment ? null : get,
            },
            PaymentMode = Enum.IsDefined(proposed.PaymentMode)
                ? proposed.PaymentMode
                : WiredContractPaymentMode.Donation,
            ReceiveText = Cut(proposed.ReceiveText, config.ContractReceiveTextMaxLength),
            LayoutType = proposed.LayoutType == GAMES_LAYOUT ? GAMES_LAYOUT : GENERIC_LAYOUT,
            RewardCategory = Enum.IsDefined((WiredEarningsCategory)proposed.RewardCategory)
                ? proposed.RewardCategory
                : (int)WiredEarningsCategory.Games,
            ShowDialog = proposed.ShowDialog,
            RewardText = Cut(proposed.RewardText, config.ContractRewardTextMaxLength),
        };
    }

    private static bool IsValid(
        TradeRequirementRuleSnapshot rule,
        WiredChestConfig config,
        IFurnitureDefinitionProvider definitions
    )
    {
        if (rule.Nodes.IsDefaultOrEmpty || rule.Nodes.Length > config.MaxContractNodes)
            return false;

        return rule.Nodes.All(node =>
            node.Amount >= 1
            && (
                node.Type == TradeRequirementNodeType.Coin
                    ? node.Amount <= config.MaxContractCoins
                    : node.Amount <= config.MaxContractFurni
                        && IsTradeable(node.ItemType, definitions)
            )
        );
    }

    private static bool IsTradeable(
        ChestItemTypeSnapshot? type,
        IFurnitureDefinitionProvider definitions
    ) =>
        type is not null
        && definitions.TryGetDefinitionBySprite(
            type.IsWallItem ? ProductType.Wall : ProductType.Floor,
            type.TypeId
        )
            is { CanTrade: true };

    private static string Cut(string? text, int length) =>
        text is null ? string.Empty
        : text.Length <= length ? text
        : text[..length];
}
