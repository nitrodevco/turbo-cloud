using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Marketplace;

/// <summary>"Buy" on a private offer made to the player (client build 116, "Private for me").</summary>
public record BuyPrivateMarketplaceOfferMessage : IMessageEvent
{
    public required int OfferId { get; init; }
}
