using Turbo.Primitives.Packets;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Protocol.Parsers.Vault.Data;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents.Data;

/// <summary>One trade rule entry as the client's <c>TradeRequirementNode.addToComposer</c> writes it.</summary>
internal static class TradeRequirementNodeParser
{
    public static TradeRequirementNodeSnapshot Parse(IClientPacket packet)
    {
        var type = (TradeRequirementNodeType)packet.PopByte();
        var amount = packet.PopInt();
        var itemType =
            type == TradeRequirementNodeType.Furni ? ChestItemTypeParser.Parse(packet) : null;

        return new TradeRequirementNodeSnapshot
        {
            Type = type,
            Amount = amount,
            ItemType = itemType,
        };
    }
}
