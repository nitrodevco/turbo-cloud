using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Copies;

/// <summary>A copied contract as this hotel keeps it: its furni are this hotel's, and it passes the checks its editor's save does.</summary>
internal sealed class RoomCopyContracts(
    IFurnitureDefinitionProvider definitions,
    WiredChestConfig config
)
{
    /// <summary>Whether it asks and gives nothing, as a contract nobody set yet.</summary>
    public static bool IsEmpty(RoomCopyContract contract) =>
        (contract.Give is null || contract.Give.All(x => x.Count == 0))
        && contract.Get is null or { Count: 0 }
        && string.IsNullOrEmpty(contract.ReceiveText)
        && string.IsNullOrEmpty(contract.RewardText);

    /// <summary>Null when the contract breaks a rule here, a furni this hotel does not have included.</summary>
    public WiredContractSnapshot? Translate(RoomCopyContract contract, int itemId)
    {
        var type = (WiredContractType)contract.Type;

        if (!Enum.IsDefined(type))
            return null;

        return WiredContractRules.Normalize(
            new()
            {
                ContractId = itemId,
                Type = type,
                Definition = new()
                {
                    YouGive = [.. (contract.Give ?? []).Where(x => x.Count > 0).Select(Rule)],
                    YouGet = contract.Get is { Count: > 0 } get ? Rule(get) : null,
                },
                PaymentMode = (WiredContractPaymentMode)contract.PaymentMode,
                ReceiveText = contract.ReceiveText ?? string.Empty,
                LayoutType = contract.LayoutType ?? string.Empty,
                RewardCategory = contract.RewardCategory,
                ShowDialog = contract.ShowDialog,
                RewardText = contract.RewardText ?? string.Empty,
            },
            itemId,
            type,
            config,
            definitions
        );
    }

    /// <summary>A contract of this hotel as a room copy writes it: <see cref="Translate"/> the other way round.</summary>
    public static RoomCopyContract Describe(
        WiredContractSnapshot contract,
        IFurnitureDefinitionProvider definitions
    )
    {
        return new()
        {
            Type = (int)contract.Type,
            Give = contract.Definition.YouGive is { IsDefaultOrEmpty: false } give
                ? [.. give.Select(Nodes)]
                : null,
            Get = contract.Definition.YouGet is { } get ? Nodes(get) : null,
            PaymentMode = (int)contract.PaymentMode,
            ReceiveText = contract.ReceiveText,
            LayoutType = contract.LayoutType,
            RewardCategory = contract.RewardCategory,
            ShowDialog = contract.ShowDialog,
            RewardText = contract.RewardText,
        };

        IReadOnlyList<RoomCopyContractNode> Nodes(TradeRequirementRuleSnapshot rule) =>
            [.. rule.Nodes.Select(Node)];

        RoomCopyContractNode Node(TradeRequirementNodeSnapshot node) =>
            node is { Type: TradeRequirementNodeType.Furni, ItemType: { } item }
                ? new()
                {
                    Amount = node.Amount,
                    Name = definitions
                        .TryGetDefinitionBySprite(
                            item.IsWallItem ? ProductType.Wall : ProductType.Floor,
                            item.TypeId
                        )
                        ?.Name,
                    Wall = item.IsWallItem,
                    Sprite = item.TypeId,
                    Poster = item.LegacyPosterId,
                }
                : new() { Amount = node.Amount, Coins = true };
    }

    private TradeRequirementRuleSnapshot Rule(IReadOnlyList<RoomCopyContractNode> nodes) =>
        new() { Nodes = [.. nodes.Select(Node)] };

    // A furni this hotel does not have is left without its type, which the rules refuse.
    private TradeRequirementNodeSnapshot Node(RoomCopyContractNode node)
    {
        if (node.Coins)
            return new()
            {
                Type = TradeRequirementNodeType.Coin,
                Amount = node.Amount,
                ItemType = null,
            };

        var definition = definitions.DefinitionOf(
            node.Name,
            node.Wall == true ? ProductType.Wall : ProductType.Floor,
            node.Sprite ?? 0
        );

        return new()
        {
            Type = TradeRequirementNodeType.Furni,
            Amount = node.Amount,
            ItemType = definition is null
                ? null
                : new()
                {
                    IsWallItem = definition.ProductType == ProductType.Wall,
                    TypeId = definition.SpriteId,
                    LegacyPosterId = node.Poster ?? string.Empty,
                },
        };
    }
}
