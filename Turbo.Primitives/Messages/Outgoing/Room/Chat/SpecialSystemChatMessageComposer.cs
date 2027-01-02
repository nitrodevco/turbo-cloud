using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Room.Chat;

/// <summary>A chat bubble over an avatar whose text is the client's own, picked by its type.</summary>
[GenerateSerializer, Immutable]
public sealed record SpecialSystemChatMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId ObjectId { get; init; }

    [Id(1)]
    public required SpecialSystemChatType ChatType { get; init; }
}
