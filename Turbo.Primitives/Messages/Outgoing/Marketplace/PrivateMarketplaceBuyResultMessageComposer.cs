using Orleans;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Marketplace;

/// <summary>
/// The answer to buying a private offer (client build 116). The client reads 1 as bought and 4 as
/// short of credits; anything else is "could not be purchased". The offer id must be the one asked
/// for, or the client keeps its button blocked until it gives up.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PrivateMarketplaceBuyResultMessageComposer : IComposer
{
    [Id(0)]
    public required MarketplaceBuyResultCode Result { get; init; }

    [Id(1)]
    public required int OfferId { get; init; }
}
