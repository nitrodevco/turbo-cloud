using Orleans;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Marketplace;

/// <summary>
/// The answer to a private offer (client build 116): the same result codes as a public posting,
/// <see cref="MarketplaceMakeOfferCode.NotAFriend"/> among them.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PrivateMarketplaceMakeOfferResultMessageComposer : IComposer
{
    [Id(0)]
    public required MarketplaceMakeOfferCode Result { get; init; }
}
