using System.Collections.Immutable;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Messages.Incoming.Marketplace;

/// <summary>
/// Client build 116's private offer: what <see cref="MakeOfferMessage"/> offers, for one friend
/// alone (<c>UnknownMakeOfferMessageComposer_41a902</c>, the public layout and the friend's id).
/// </summary>
public record MakePrivateMarketplaceOfferMessage : IMessageEvent
{
    public required int Price { get; init; }
    public required int FurniType { get; init; }
    public required ImmutableArray<int> ItemRefs { get; init; }
    public required PlayerId RecipientId { get; init; }
}
