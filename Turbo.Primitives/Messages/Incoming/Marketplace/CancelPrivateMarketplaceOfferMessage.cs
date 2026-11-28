using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Marketplace;

/// <summary>"Take back" on a private offer the player made (client build 116, "My private offers").</summary>
public record CancelPrivateMarketplaceOfferMessage : IMessageEvent
{
    public required int OfferId { get; init; }
}
