using System.Collections.Immutable;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Handshake;
using Turbo.Players.Configuration;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Avatars;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Onboarding;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// Client build 116's paid name change on the wire: its packets in the port's own block, the offer
/// and reserved names a client naming <c>paid_name_change</c> is sent with its user object (it
/// never asks for them), and the change and release, always answered.
/// </summary>
public sealed class PaidNameChangePacketTests
{
    private const int PLAYER = 1;

    private static readonly PaidNameChangeOfferSnapshot Offer = new()
    {
        CooldownDays = 3,
        ReservedNamesLimit = 2,
        CreditsPrice = 25,
        ActivityPointsPrice = 10,
        ActivityPointType = 5,
        Banned = true,
    };

    private static readonly ImmutableArray<ReservedNameSnapshot> Reserved =
    [
        new() { Id = 11, Name = "Hutch" },
        new() { Id = 12, Name = "Hutchy" },
    ];

    [Fact]
    public void The_packets_have_the_headers_and_layouts_the_client_writes_and_reads()
    {
        PacketHarness.Incoming("ReleaseReservedNameMessageEvent").Should().Be(7731);
        PacketHarness.Incoming("PurchaseNameChangeMessageEvent").Should().Be(7732);

        PacketHarness
            .Parse(7731, PacketHarness.Payload(w => w.Int(12)))
            .Should()
            .Be(new ReleaseReservedNameMessage { ReservedNameId = 12 });
        PacketHarness
            .Parse(7732, PacketHarness.Payload(w => w.String("Hutchy")))
            .Should()
            .Be(new PurchaseNameChangeMessage { Name = "Hutchy" });

        var offer = PacketHarness.Encode(new PaidNameChangeOfferMessageComposer { Offer = Offer });

        offer.Header.Should().Be(7730);
        offer.PopInt().Should().Be(3, "the days left");
        offer.PopInt().Should().Be(2, "the reserved names limit");
        offer.PopInt().Should().Be(25, "credits");
        offer.PopInt().Should().Be(10, "the activity points");
        offer.PopInt().Should().Be(5, "their type");
        offer.PopBoolean().Should().BeTrue("banned");
        offer.End.Should().BeTrue();

        var reserved = PacketHarness.Encode(new ReservedNamesMessageComposer { Names = Reserved });

        reserved.Header.Should().Be(7731);
        reserved.PopInt().Should().Be(2);
        reserved.PopInt().Should().Be(11);
        reserved.PopString().Should().Be("Hutch");
        reserved.PopInt().Should().Be(12);
        reserved.PopString().Should().Be("Hutchy");
        reserved.End.Should().BeTrue();

        var result = PacketHarness.Encode(
            new PaidNameChangeResultMessageComposer
            {
                Result = PaidNameChangeResultType.NameReserved,
                Name = "Hutchy",
            }
        );

        result.Header.Should().Be(7732);
        result.PopShort().Should().Be(4);
        result.PopString().Should().Be("Hutchy");
        result.End.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task The_user_object_brings_the_offer_and_reserved_names_only_to_a_client_with_the_window(
        bool feature,
        bool enabled
    )
    {
        var fakes = new Fakes();

        fakes.Handlers["GetSummaryAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSummarySnapshot>());
        fakes.Handlers[nameof(IPlayerOnboardingService.GetLoginActionsAsync)] = _ =>
            Task.FromResult(ImmutableArray<short>.Empty);
        fakes.Handlers[nameof(IPlayerNameChangeService.GetOfferAsync)] = _ =>
            Task.FromResult(enabled ? Offer : null);
        fakes.Handlers[nameof(IPlayerNameChangeService.GetReservedNamesAsync)] = _ =>
            Task.FromResult(Reserved);

        if (feature)
            fakes.Handlers["get_ClientFeatures"] = _ =>
                ClientFeatures.Known([ClientFeatures.PAID_NAME_CHANGE]);

        await new InfoRetrieveMessageHandler(
            fakes.Create<Orleans.IGrainFactory>(),
            Options.Create(new PlayerConfig()),
            fakes.Create<IPlayerOnboardingService>(),
            fakes.Create<IPlayerSafetyLockService>(),
            fakes.Create<IPlayerNameChangeService>(),
            fakes.Create<IPlayerAvatarService>()
        ).HandleAsync(
            new InfoRetrieveMessage(),
            new MessageContext(fakes.Create<ISessionContext>(), PLAYER, -1),
            TestContext.Current.CancellationToken
        );

        var sent = fakes.Sent().ToList();

        sent[0].Should().BeOfType<UserObjectMessage>();
        sent.Skip(1)
            .Select(x => x.GetType())
            .Should()
            .Equal(
                (feature, enabled) switch
                {
                    (false, _) => [],
                    (true, true) =>
                    [
                        typeof(PaidNameChangeOfferMessageComposer),
                        typeof(ReservedNamesMessageComposer),
                    ],
                    (true, false) => [typeof(ReservedNamesMessageComposer)],
                }
            );
    }

    [Fact]
    public async Task A_change_is_asked_of_the_service_and_answered_with_its_result()
    {
        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(IPlayerNameChangeService)] =
            harness.Fakes.Create<IPlayerNameChangeService>();
        harness.Fakes.Handlers[nameof(IPlayerNameChangeService.ChangeNameAsync)] = _ =>
            Task.FromResult(PaidNameChangeResultType.NoClub);

        var reply = (
            await harness.SendAsync(7732, PacketHarness.Payload(w => w.String(" Hutchy ")))
        )
            .Should()
            .ContainSingle()
            .Subject;

        var asked = harness
            .Fakes.Log.Of(nameof(IPlayerNameChangeService.ChangeNameAsync))
            .Should()
            .ContainSingle()
            .Subject;

        asked.Args[0].Should().Be(new Turbo.Primitives.Players.PlayerId(PLAYER));
        asked.Args[1].Should().Be(" Hutchy ");
        reply.Header.Should().Be(7732);
        reply.PopShort().Should().Be(6);
        reply.PopString().Should().Be("Hutchy");
    }

    [Fact]
    public async Task A_release_is_answered_with_the_reserved_names_left()
    {
        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(IPlayerNameChangeService)] =
            harness.Fakes.Create<IPlayerNameChangeService>();
        harness.Fakes.Handlers[nameof(IPlayerNameChangeService.ReleaseReservedNameAsync)] = _ =>
            Task.FromResult(ImmutableArray.Create(Reserved[1]));

        var reply = (await harness.SendAsync(7731, PacketHarness.Payload(w => w.Int(11))))
            .Should()
            .ContainSingle()
            .Subject;

        harness
            .Fakes.Log.Of(nameof(IPlayerNameChangeService.ReleaseReservedNameAsync))
            .Should()
            .ContainSingle()
            .Which.Args[1]
            .Should()
            .Be(11);
        reply.Header.Should().Be(7731);
        reply.PopInt().Should().Be(1);
        reply.PopInt().Should().Be(12);
        reply.PopString().Should().Be("Hutchy");
    }
}
