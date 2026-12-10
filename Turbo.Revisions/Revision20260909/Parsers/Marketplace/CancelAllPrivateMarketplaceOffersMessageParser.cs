using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Parsers.Marketplace;

/// <summary>"Recall all" on "My private offers": no fields.</summary>
internal class CancelAllPrivateMarketplaceOffersMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CancelAllPrivateMarketplaceOffersMessage();
}
