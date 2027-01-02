using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Messages.Outgoing.Notifications;

/// <summary>
/// The hint arrow beside a part of the client's toolbar, until the player clicks that part or the
/// arrow is sent to nothing.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ElementPointerMessageComposer : IComposer
{
    [Id(0)]
    public required ClientHintElementType Element { get; init; }
}
