using Turbo.Primitives.Messages.Incoming.Recycler;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Protocol.Parsers.Recycler;

/// <summary>The client's <c>RecycleItemsMessageComposer</c>: the count, then the strip id in each slot.</summary>
internal class RecycleItemsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new RecycleItemsMessage
        {
            ItemIds = [.. packet.PopList(bytesPerItem: 4, p => RoomObjectId.Parse(p.PopInt()))],
        };
}
