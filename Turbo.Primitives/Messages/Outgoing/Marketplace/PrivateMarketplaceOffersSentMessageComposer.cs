using Orleans;

namespace Turbo.Primitives.Messages.Outgoing.Marketplace;

/// <summary>"My private offers": the private offers the player made, open and sold.</summary>
[GenerateSerializer, Immutable]
public sealed record PrivateMarketplaceOffersSentMessageComposer
    : PrivateMarketplaceOffersMessageComposer;
