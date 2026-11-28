using Orleans;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Room.Furniture;

/// <summary>
/// The answer to <c>RelinkTeleport</c>, which the client's dialog waits for: it then says the
/// teleports were linked, or that they could not be.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record TeleportRelinkResultMessageComposer : IComposer
{
    [Id(0)]
    public required TeleportRelinkResultType Result { get; init; }
}
