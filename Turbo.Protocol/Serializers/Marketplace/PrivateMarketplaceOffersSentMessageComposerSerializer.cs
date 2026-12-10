using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.Protocol.Serializers.Marketplace;

internal class PrivateMarketplaceOffersSentMessageComposerSerializer(int header)
    : PrivateMarketplaceOffersMessageComposerSerializer<PrivateMarketplaceOffersSentMessageComposer>(
        header
    );
