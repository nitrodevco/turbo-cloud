using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>
/// What a paid name change costs the player and what stands in its way (client build 116). Sent
/// only to a session that named <c>paid_name_change</c>; the client offers the change only once
/// it has one.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PaidNameChangeOfferMessageComposer : IComposer
{
    [Id(0)]
    public required PaidNameChangeOfferSnapshot Offer { get; init; }
}
