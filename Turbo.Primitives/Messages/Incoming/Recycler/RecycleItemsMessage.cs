using System.Collections.Immutable;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Incoming.Recycler;

public record RecycleItemsMessage : IMessageEvent
{
    public required ImmutableArray<RoomObjectId> ItemIds { get; init; }
}
