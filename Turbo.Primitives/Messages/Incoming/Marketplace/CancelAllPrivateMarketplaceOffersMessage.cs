using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Marketplace;

/// <summary>
/// "Recall all" on "My private offers" (client build 128): take back every open private offer
/// the player made, those outside the list the page shows included.
/// </summary>
public record CancelAllPrivateMarketplaceOffersMessage : IMessageEvent { }
