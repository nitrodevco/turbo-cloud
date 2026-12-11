using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Parsers.Vault.Data;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

/// <summary>
/// The client's <c>SelfDonateItemMessageComposer</c> (<c>SelfDonationTool.onDonate</c>): the
/// chosen <c>ChestItemType</c>, then the amount.
/// </summary>
internal class SelfDonateItemMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SelfDonateItemMessage
        {
            Type = ChestItemTypeParser.Parse(packet),
            Amount = packet.PopInt(),
        };
}
