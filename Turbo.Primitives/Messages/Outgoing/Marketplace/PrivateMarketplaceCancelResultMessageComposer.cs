using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Marketplace;

/// <summary>
/// The answer to taking back a private offer (client build 116): the offer ids it was asked for,
/// which the client releases, and whether they were taken back. The layout of
/// <see cref="MarketplaceCancelAllOffersResultMessageComposer"/>.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PrivateMarketplaceCancelResultMessageComposer : IComposer
{
    [Id(0)]
    public required ImmutableArray<int> OfferIds { get; init; }

    [Id(1)]
    public required bool Success { get; init; }
}
