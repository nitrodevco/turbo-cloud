using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Incoming.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Players;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Client build 116's marketplace on the wire: the search's sixth int, the "Type" filter, and the
/// private marketplace's packets in the port's own block, each list under its own header.
/// </summary>
public sealed class PrivateMarketplacePacketTests
{
    private const int SELLER = 7;
    private const int FRIEND = 8;

    [Fact]
    public void The_search_reads_the_type_filter_and_an_older_client_searches_everything()
    {
        var newer = (GetMarketplaceOffersMessage)
            PacketHarness.Parse(
                PacketHarness.Incoming("GetMarketplaceOffersMessageEvent"),
                PacketHarness.Payload(w => w.Int(-1).Int(-1).String("").Int(1).Bool(true).Int(1))
            );
        var older = (GetMarketplaceOffersMessage)
            PacketHarness.Parse(
                PacketHarness.Incoming("GetMarketplaceOffersMessageEvent"),
                PacketHarness.Payload(w => w.Int(-1).Int(-1).String("").Int(1).Bool(true))
            );
        var unknown = (GetMarketplaceOffersMessage)
            PacketHarness.Parse(
                PacketHarness.Incoming("GetMarketplaceOffersMessageEvent"),
                PacketHarness.Payload(w => w.Int(-1).Int(-1).String("").Int(1).Bool(true).Int(9))
            );

        newer.OfferSource.Should().Be(MarketplaceOfferSourceType.Collectibles);
        newer.CombineUniques.Should().BeTrue();
        older.OfferSource.Should().Be(MarketplaceOfferSourceType.All);
        unknown.OfferSource.Should().Be(MarketplaceOfferSourceType.All);
    }

    [Fact]
    public void The_private_requests_have_the_headers_and_layouts_the_client_writes()
    {
        PacketHarness.Incoming("MakePrivateMarketplaceOfferMessageEvent").Should().Be(7740);
        PacketHarness.Incoming("GetPrivateMarketplaceOffersReceivedMessageEvent").Should().Be(7741);
        PacketHarness.Incoming("GetPrivateMarketplaceOffersSentMessageEvent").Should().Be(7742);
        PacketHarness.Incoming("BuyPrivateMarketplaceOfferMessageEvent").Should().Be(7743);
        PacketHarness.Incoming("CancelPrivateMarketplaceOfferMessageEvent").Should().Be(7744);

        var offer = (MakePrivateMarketplaceOfferMessage)
            PacketHarness.Parse(
                7740,
                PacketHarness.Payload(w => w.Int(100).Int(1).Int(2).Int(-501).Int(-502).Int(FRIEND))
            );

        (offer.Price, offer.FurniType, offer.RecipientId)
            .Should()
            .Be((100, 1, new PlayerId(FRIEND)));
        offer.ItemRefs.Should().Equal(-501, -502);
        PacketHarness
            .Parse(7741, [])
            .Should()
            .Be(
                new GetPrivateMarketplaceOffersMessage
                {
                    Direction = MarketplacePrivateOfferDirectionType.Received,
                }
            );
        PacketHarness
            .Parse(7742, [])
            .Should()
            .Be(
                new GetPrivateMarketplaceOffersMessage
                {
                    Direction = MarketplacePrivateOfferDirectionType.Sent,
                }
            );
        PacketHarness
            .Parse(7743, PacketHarness.Payload(w => w.Int(33)))
            .Should()
            .Be(new BuyPrivateMarketplaceOfferMessage { OfferId = 33 });
        PacketHarness
            .Parse(7744, PacketHarness.Payload(w => w.Int(33)))
            .Should()
            .Be(new CancelPrivateMarketplaceOfferMessage { OfferId = 33 });
    }

    [Fact]
    public void The_private_answers_have_the_layouts_the_client_reads()
    {
        var list = PacketHarness.Encode(
            new PrivateMarketplaceOffersSentMessageComposer { Offers = [Private(33)] }
        );

        list.Header.Should().Be(7742);
        list.PopInt().Should().Be(1);
        list.PopInt().Should().Be(FRIEND, "the recipient comes first");
        list.PopInt().Should().Be(SELLER);
        list.PopInt().Should().Be(33);
        list.PopInt().Should().Be((int)MarketplaceOfferStatus.Open);
        list.PopInt().Should().Be((int)MarketplaceFurniType.Floor);
        list.PopInt().Should().Be(4010, "the furni type id, before the stuff data");
        list.PopInt().Should().Be(0, "legacy stuff data");
        list.PopString().Should().Be("1");
        list.PopInt().Should().Be(100);
        list.PopInt().Should().Be(0, "a private offer does not expire");
        list.PopInt().Should().Be(90);
        list.End.Should().BeTrue("no offer count and no total follow");

        PacketHarness
            .Encode(new PrivateMarketplaceOffersReceivedMessageComposer { Offers = [] })
            .Header.Should()
            .Be(7741);

        var made = PacketHarness.Encode(
            new PrivateMarketplaceMakeOfferResultMessageComposer
            {
                Result = MarketplaceMakeOfferCode.NotAFriend,
            }
        );

        made.Header.Should().Be(7740);
        made.PopInt().Should().Be(7);
        made.End.Should().BeTrue();

        var bought = PacketHarness.Encode(
            new PrivateMarketplaceBuyResultMessageComposer
            {
                Result = MarketplaceBuyResultCode.NotEnoughCredits,
                OfferId = 33,
            }
        );

        bought.Header.Should().Be(7743);
        bought.PopInt().Should().Be(4);
        bought.PopInt().Should().Be(33);
        bought.End.Should().BeTrue();

        var taken = PacketHarness.Encode(
            new PrivateMarketplaceCancelResultMessageComposer { OfferIds = [33], Success = true }
        );

        taken.Header.Should().Be(7744);
        taken.PopInt().Should().Be(1);
        taken.PopInt().Should().Be(33);
        taken.PopBoolean().Should().BeTrue();
        taken.End.Should().BeTrue();
    }

    [Theory]
    [InlineData(7741, MarketplacePrivateOfferDirectionType.Received)]
    [InlineData(7742, MarketplacePrivateOfferDirectionType.Sent)]
    public async Task Each_private_list_is_answered_under_its_own_header(
        int header,
        MarketplacePrivateOfferDirectionType direction
    )
    {
        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(IMarketplaceService)] =
            harness.Fakes.Create<IMarketplaceService>();
        harness.Fakes.Handlers[nameof(IMarketplaceService.GetPrivateOffersAsync)] = _ =>
            Task.FromResult(ImmutableArray.Create(Private(33)));

        var reply = (await harness.SendAsync(header, [], SELLER)).Should().ContainSingle().Subject;

        harness
            .Fakes.Log.Of(nameof(IMarketplaceService.GetPrivateOffersAsync))
            .Single()
            .Args[1]
            .Should()
            .Be(direction);
        reply.Header.Should().Be(header);
        reply.PopInt().Should().Be(1);
    }

    [Fact]
    public async Task A_private_take_back_answers_for_the_offer_asked_for()
    {
        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(IMarketplaceService)] =
            harness.Fakes.Create<IMarketplaceService>();
        harness.Fakes.Handlers[nameof(IMarketplaceService.CancelOfferAsync)] = _ =>
            Task.FromResult(false);

        var reply = (await harness.SendAsync(7744, PacketHarness.Payload(w => w.Int(33)), SELLER))
            .Should()
            .ContainSingle()
            .Subject;

        reply.PopInt().Should().Be(1);
        reply.PopInt().Should().Be(33);
        reply.PopBoolean().Should().BeFalse();
    }

    /// <summary>
    /// Build 128's "Recall all" on "My private offers": an empty packet, answered under the take
    /// back's header with every offer taken back, and a success also when there was none, which
    /// releases the client's "all" lock without an alert.
    /// </summary>
    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 33, 34 })]
    public async Task Recall_all_answers_for_every_private_offer_taken_back(int[] taken)
    {
        PacketHarness.Incoming("CancelAllPrivateMarketplaceOffersMessageEvent").Should().Be(7745);
        PacketHarness.Parse(7745, []).Should().BeOfType<CancelAllPrivateMarketplaceOffersMessage>();

        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(IMarketplaceService)] =
            harness.Fakes.Create<IMarketplaceService>();
        harness.Fakes.Handlers[nameof(IMarketplaceService.CancelAllPrivateOffersAsync)] = _ =>
            Task.FromResult(ImmutableArray.Create(taken));

        var reply = (await harness.SendAsync(7745, [], SELLER)).Should().ContainSingle().Subject;

        harness
            .Fakes.Log.Of(nameof(IMarketplaceService.CancelAllPrivateOffersAsync))
            .Should()
            .ContainSingle()
            .Which.Args[0]
            .Should()
            .Be(new PlayerId(SELLER));
        harness
            .Fakes.Log.Of(nameof(IMarketplaceService.CancelAllOffersAsync))
            .Should()
            .BeEmpty("the public offers stay");
        reply.Header.Should().Be(7744);
        reply.PopInt().Should().Be(taken.Length);

        foreach (var offerId in taken)
            reply.PopInt().Should().Be(offerId);

        reply.PopBoolean().Should().BeTrue();
        reply.End.Should().BeTrue();
    }

    private static MarketplacePrivateOfferSnapshot Private(int offerId) =>
        new()
        {
            RecipientId = FRIEND,
            SellerId = SELLER,
            Offer = new MarketplaceOfferSnapshot
            {
                OfferId = offerId,
                FurniTypeId = 4010,
                FurniType = MarketplaceFurniType.Floor,
                ExtraData = "",
                StuffData = new LegacyStuffSnapshot { StuffBitmask = 0, Data = "1" },
                Price = 100,
                Status = MarketplaceOfferStatus.Open,
                TimeLeftMinutes = 0,
                AveragePrice = 90,
                OfferCount = 1,
            },
        };
}
