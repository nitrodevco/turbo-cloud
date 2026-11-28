using Turbo.Primitives.Messages.Outgoing.Marketplace;

namespace Turbo.Revisions.Revision20260909.Serializers.Marketplace;

internal class PrivateMarketplaceOffersSentMessageComposerSerializer(int header)
    : PrivateMarketplaceOffersMessageComposerSerializer<PrivateMarketplaceOffersSentMessageComposer>(
        header
    );
