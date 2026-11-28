using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Marketplace;

/// <summary>
/// A list of private marketplace offers (client build 116). The two lists are one layout under two
/// headers, so each is a composer of its own:
/// <see cref="PrivateMarketplaceOffersReceivedMessageComposer"/> and
/// <see cref="PrivateMarketplaceOffersSentMessageComposer"/>.
/// </summary>
[GenerateSerializer, Immutable]
public abstract record PrivateMarketplaceOffersMessageComposer : IComposer
{
    [Id(0)]
    public required ImmutableArray<MarketplacePrivateOfferSnapshot> Offers { get; init; }
}
