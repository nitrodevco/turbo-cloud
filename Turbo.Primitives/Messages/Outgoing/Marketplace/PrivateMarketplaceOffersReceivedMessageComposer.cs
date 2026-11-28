using Orleans;

namespace Turbo.Primitives.Messages.Outgoing.Marketplace;

/// <summary>"Private for me": the open offers made to the player.</summary>
[GenerateSerializer, Immutable]
public sealed record PrivateMarketplaceOffersReceivedMessageComposer
    : PrivateMarketplaceOffersMessageComposer;
