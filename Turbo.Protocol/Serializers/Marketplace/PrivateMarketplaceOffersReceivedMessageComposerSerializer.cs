using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.Protocol.Serializers.Marketplace;

internal class PrivateMarketplaceOffersReceivedMessageComposerSerializer(int header)
    : PrivateMarketplaceOffersMessageComposerSerializer<PrivateMarketplaceOffersReceivedMessageComposer>(
        header
    );
