using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Marketplace;

/// <summary>
/// Client build 116's private marketplace pages asking for their list: "Private for me" and "My
/// private offers" are two packets with no fields, told apart by their headers.
/// </summary>
public record GetPrivateMarketplaceOffersMessage : IMessageEvent
{
    public required MarketplacePrivateOfferDirectionType Direction { get; init; }
}
