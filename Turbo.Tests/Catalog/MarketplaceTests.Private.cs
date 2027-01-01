using FluentAssertions;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Players;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Client build 116's marketplace: a private offer is made to one friend, who alone may buy it;
/// it is in no public search, list or price, never expires, and its seller takes it back like any
/// other, or with all their others (build 128's "Recall all"). The search's "Type" filter tells
/// the limited editions from the rest.
/// </summary>
public sealed partial class MarketplaceTests
{
    [Fact]
    public async Task A_private_offer_is_its_recipients_alone_and_off_the_public_marketplace()
    {
        Friends(SELLER, BUYER);

        (await _marketplace.MakePrivateOfferAsync(SELLER, 100, [-Give(SELLER, CHAIR)], BUYER, Ct))
            .Should()
            .Be(MarketplaceMakeOfferCode.Success);

        (
            await _marketplace.SearchOffersAsync(
                -1,
                -1,
                "",
                1,
                true,
                MarketplaceOfferSourceType.All,
                Ct
            )
        )
            .Offers.Should()
            .BeEmpty("it is no one else's to see");
        (await _marketplace.GetOwnOffersAsync(SELLER, 1, Ct))
            .Offers.Should()
            .BeEmpty("it is on the private pages");

        var received = (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Should()
            .ContainSingle()
            .Subject;

        (received.RecipientId, received.SellerId)
            .Should()
            .Be((new PlayerId(BUYER), new PlayerId(SELLER)));
        (received.Offer.Price, received.Offer.Status, received.Offer.TimeLeftMinutes)
            .Should()
            .Be((100, MarketplaceOfferStatus.Open, 0));
        (
            await _marketplace.GetPrivateOffersAsync(
                OTHER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Should()
            .BeEmpty();

        var offerId = received.Offer.OfferId;

        (await _marketplace.BuyOfferAsync(OTHER, offerId, Ct))
            .Code.Should()
            .Be(MarketplaceBuyResultCode.SoldOut, "the public purchase is not the way to it");
        (await _marketplace.BuyPrivateOfferAsync(OTHER, offerId, Ct))
            .Should()
            .Be(MarketplaceBuyResultCode.SoldOut, "it is not made to them");
        _credits[OTHER].Should().Be(1000);

        (await _marketplace.BuyPrivateOfferAsync(BUYER, offerId, Ct))
            .Should()
            .Be(MarketplaceBuyResultCode.Bought);

        _credits[BUYER].Should().Be(900);
        _inventories[BUYER].Values.Select(x => x.Definition).Should().Equal(CHAIR);
        (await _marketplace.GetOwnOffersAsync(SELLER, 1, Ct))
            .CreditsWaiting.Should()
            .Be(_marketplace.Revenue(100), "a private sale's revenue waits with the rest");
        (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Should()
            .BeEmpty("it is bought");
        (
            await _marketplace.GetPrivateOffersAsync(
                SELLER,
                MarketplacePrivateOfferDirectionType.Sent,
                Ct
            )
        )
            .Single()
            .Offer.Status.Should()
            .Be(MarketplaceOfferStatus.Sold);
    }

    [Fact]
    public async Task A_private_sale_moves_no_public_price()
    {
        Friends(SELLER, BUYER);
        await _marketplace.MakePrivateOfferAsync(SELLER, 5000, [-Give(SELLER, CHAIR)], BUYER, Ct);
        var offerId = (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Single()
            .Offer.OfferId;

        _credits[BUYER] = 10000;
        await _marketplace.BuyPrivateOfferAsync(BUYER, offerId, Ct);

        var stats = await _marketplace.GetItemStatsAsync(
            1,
            _catalog.Definitions.TryGetDefinition(CHAIR)!.SpriteId,
            null,
            Ct
        );

        (stats.AveragePrice, stats.OfferCount, stats.Days.Length).Should().Be((0, 0, 0));
    }

    [Theory]
    [InlineData(OTHER)]
    [InlineData(SELLER)]
    public async Task A_private_offer_is_made_to_a_friend_only(int recipient)
    {
        Friends(SELLER, BUYER);
        var chair = Give(SELLER, CHAIR);

        (await _marketplace.MakePrivateOfferAsync(SELLER, 100, [-chair], recipient, Ct))
            .Should()
            .Be(MarketplaceMakeOfferCode.NotAFriend);

        _inventories[SELLER].Should().ContainKey(chair, "nothing was listed");
    }

    [Fact]
    public async Task A_private_offer_never_expires_and_no_public_recall_takes_it()
    {
        Friends(SELLER, BUYER);
        await _marketplace.MakePrivateOfferAsync(SELLER, 100, [-Give(SELLER, CHAIR)], BUYER, Ct);

        _time.Advance(TimeSpan.FromDays(60));

        (await _marketplace.GetOwnOffersAsync(SELLER, 3, Ct)).Offers.Should().BeEmpty();
        (await _marketplace.ClearOwnHistoryAsync(SELLER, 3, Ct)).Should().BeTrue();
        (await _marketplace.CancelAllOffersAsync(SELLER, Ct)).Should().BeEmpty();

        var offer = (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Single()
            .Offer;

        offer.Status.Should().Be(MarketplaceOfferStatus.Open);
        (await _marketplace.BuyPrivateOfferAsync(BUYER, offer.OfferId, Ct))
            .Should()
            .Be(MarketplaceBuyResultCode.Bought);
    }

    [Fact]
    public async Task Its_seller_takes_a_private_offer_back_and_no_one_else_does()
    {
        Friends(SELLER, BUYER);
        var chair = Give(SELLER, CHAIR);
        await _marketplace.MakePrivateOfferAsync(SELLER, 100, [-chair], BUYER, Ct);
        var offerId = (
            await _marketplace.GetPrivateOffersAsync(
                SELLER,
                MarketplacePrivateOfferDirectionType.Sent,
                Ct
            )
        )
            .Single()
            .Offer.OfferId;

        (await _marketplace.CancelOfferAsync(BUYER, offerId, Ct)).Should().BeFalse();
        (await _marketplace.CancelOfferAsync(SELLER, offerId, Ct)).Should().BeTrue();

        _inventories[SELLER].Values.Select(x => x.Definition).Should().Equal(CHAIR);
        (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Should()
            .BeEmpty();
        (await _marketplace.BuyPrivateOfferAsync(BUYER, offerId, Ct))
            .Should()
            .Be(MarketplaceBuyResultCode.SoldOut);
    }

    [Fact]
    public async Task Recall_all_takes_back_every_open_private_offer_and_leaves_the_rest()
    {
        Friends(SELLER, BUYER);
        await _marketplace.MakePrivateOfferAsync(SELLER, 10, [-Give(SELLER, CHAIR)], BUYER, Ct);
        await _marketplace.MakePrivateOfferAsync(SELLER, 20, [-Give(SELLER, LAMP)], BUYER, Ct);
        await _marketplace.MakePrivateOfferAsync(SELLER, 30, [-Give(SELLER, LAMP)], BUYER, Ct);
        await _marketplace.MakeOfferAsync(SELLER, 40, [-Give(SELLER, CHAIR)], Ct);
        var sent = await _marketplace.GetPrivateOffersAsync(
            SELLER,
            MarketplacePrivateOfferDirectionType.Sent,
            Ct
        );
        var sold = sent.Single(x => x.Offer.Price == 10).Offer.OfferId;
        await _marketplace.BuyPrivateOfferAsync(BUYER, sold, Ct);
        _time.Advance(TimeSpan.FromDays(60));

        (await _marketplace.CancelAllPrivateOffersAsync(BUYER, Ct))
            .Should()
            .BeEmpty("an offer made to them is not theirs to take back");

        var taken = await _marketplace.CancelAllPrivateOffersAsync(SELLER, Ct);

        taken.Should().BeEquivalentTo(sent.Select(x => x.Offer.OfferId).Where(x => x != sold));
        _inventories[SELLER]
            .Values.Select(x => x.Definition)
            .Should()
            .BeEquivalentTo([LAMP, LAMP], "the sold chair is the buyer's, the public one listed");
        (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Should()
            .BeEmpty();
        (
            await _marketplace.GetPrivateOffersAsync(
                SELLER,
                MarketplacePrivateOfferDirectionType.Sent,
                Ct
            )
        )
            .Should()
            .ContainSingle()
            .Which.Offer.Status.Should()
            .Be(MarketplaceOfferStatus.Sold);
        (await _marketplace.GetOwnOffersAsync(SELLER, 3, Ct))
            .Offers.Should()
            .ContainSingle("the public offer, expired, stays for the public recall");
        (await _marketplace.CancelAllPrivateOffersAsync(SELLER, Ct))
            .Should()
            .BeEmpty("nothing is left to take back");
    }

    [Fact]
    public async Task A_recipient_short_of_credits_keeps_them_and_the_offer_stays_open()
    {
        Friends(SELLER, BUYER);
        await _marketplace.MakePrivateOfferAsync(SELLER, 5000, [-Give(SELLER, CHAIR)], BUYER, Ct);
        var offerId = (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Single()
            .Offer.OfferId;

        (await _marketplace.BuyPrivateOfferAsync(BUYER, offerId, Ct))
            .Should()
            .Be(MarketplaceBuyResultCode.NotEnoughCredits);

        _credits[BUYER].Should().Be(1000);
        (
            await _marketplace.GetPrivateOffersAsync(
                BUYER,
                MarketplacePrivateOfferDirectionType.Received,
                Ct
            )
        )
            .Should()
            .ContainSingle();
    }

    [Theory]
    [InlineData(MarketplaceOfferSourceType.All, new[] { CHAIR, LAMP })]
    [InlineData(MarketplaceOfferSourceType.Collectibles, new[] { LAMP })]
    [InlineData(MarketplaceOfferSourceType.Furni, new[] { CHAIR })]
    public async Task The_type_filter_tells_the_limited_editions_from_the_rest(
        MarketplaceOfferSourceType source,
        int[] definitions
    )
    {
        await _marketplace.MakeOfferAsync(SELLER, 10, [-Give(SELLER, CHAIR)], Ct);
        await _marketplace.MakeOfferAsync(SELLER, 20, [-Give(SELLER, LAMP, "ltd:3/50")], Ct);

        var page = await _marketplace.SearchOffersAsync(-1, -1, "", 2, true, source, Ct);

        page.Offers.Select(x => x.FurniTypeId)
            .Should()
            .BeEquivalentTo(
                definitions.Select(x => _catalog.Definitions.TryGetDefinition(x)!.SpriteId)
            );
        page.TotalItemsFound.Should().Be(definitions.Length);
    }

    /// <summary>The players are each other's friends, as the seller's messenger answers.</summary>
    private void Friends(int one, int other) =>
        _catalog.Fakes.Handlers["IsFriendAsync"] = call =>
            Task.FromResult(
                ((long)call.Key! == one && ((PlayerId)call.Args[0]!).Value == other)
                    || ((long)call.Key! == other && ((PlayerId)call.Args[0]!).Value == one)
            );
}
