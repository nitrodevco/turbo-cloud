using System.Collections.Immutable;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Handshake;
using Turbo.PacketHandlers.Hotlooks;
using Turbo.Players.Configuration;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Incoming.Hotlooks;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Hotlooks;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players;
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
/// Client build 153's avatar switcher on the wire: its packets in the port's own block, the
/// endings only a client that named the feature reads, and the check of a name that says what it
/// is for. Every other client is sent the bytes it was.
/// </summary>
public sealed class AvatarSwitcherPacketTests
{
    private const int PLAYER = 7;
    private const string ADDRESS = "203.0.113.7";

    private static readonly AccountAvatarSnapshot Alice = new()
    {
        Id = PLAYER,
        Name = "Alice",
        Figure = "hd-180-1",
    };

    private static readonly AvatarRosterSnapshot Roster = new()
    {
        Avatars =
        [
            Alice,
            new()
            {
                Id = 9,
                Name = "Alicia",
                Figure = "hd-600-1",
            },
        ],
        CreatableSlots = 2,
        EmptySlots = 1,
    };

    [Fact]
    public void The_requests_are_read_as_the_client_writes_them()
    {
        PacketHarness.Incoming("GetAvatarListMessageEvent").Should().Be(7790);
        PacketHarness.Incoming("CreateAvatarMessageEvent").Should().Be(7791);
        PacketHarness.Incoming("SwitchAvatarMessageEvent").Should().Be(7792);

        PacketHarness.Parse(7790, []).Should().Be(new GetAvatarListMessage());
        PacketHarness
            .Parse(7791, NewAvatarPayload())
            .Should()
            .Be(
                new CreateAvatarMessage
                {
                    Name = "Alex",
                    Gender = "F",
                    Figure = "hd-600-1",
                    RoomType = "",
                    IsProfilePublic = true,
                    RequestId = 41,
                }
            );
        PacketHarness
            .Parse(7792, PacketHarness.Payload(w => w.Int(42).String("9")))
            .Should()
            .Be(new SwitchAvatarMessage { RequestId = 42, AvatarId = "9" });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_list_ends_with_the_empty_slots_only_for_a_client_that_reads_them(bool capacity)
    {
        var list = Encode(
            new AvatarListMessageComposer { Roster = Roster },
            capacity ? ClientFeatures.AVATAR_ROSTER_CAPACITY : null
        );

        list.Header.Should().Be(7790);
        list.PopInt().Should().Be(2);
        PopAvatar(list).Should().Be(("7", "Alice", "hd-180-1"));
        PopAvatar(list).Should().Be(("9", "Alicia", "hd-600-1"));
        list.PopInt().Should().Be(2, "the slots an avatar can be made in");
        list.PopInt().Should().Be(0);

        if (capacity)
            list.PopInt().Should().Be(1, "the slots left empty");

        list.End.Should().BeTrue();
    }

    [Fact]
    public void A_new_avatar_or_why_there_is_none_carries_the_request_back()
    {
        var made = PacketHarness.Encode(
            new CreateAvatarResultMessageComposer
            {
                Avatar = Alice,
                Failure = CreateAvatarFailureType.Refused,
                RequestId = 41,
            }
        );

        made.Header.Should().Be(7791);
        PopAvatar(made).Should().Be(("7", "Alice", "hd-180-1"));
        made.PopInt().Should().Be(41);
        made.End.Should().BeTrue();

        var none = PacketHarness.Encode(
            new CreateAvatarResultMessageComposer
            {
                Avatar = null,
                Failure = CreateAvatarFailureType.InvalidName,
                RequestId = 41,
            }
        );

        PopAvatar(none).Should().Be(("-3", "", ""));
        none.PopInt().Should().Be(41);
        none.End.Should().BeTrue();
    }

    [Theory]
    [InlineData(SwitchAvatarStatusType.Ok, "OK", "a-ticket")]
    [InlineData(SwitchAvatarStatusType.NotAvailable, "NOT_AVAILABLE", "")]
    [InlineData(SwitchAvatarStatusType.NotFound, "NOT_FOUND", "")]
    [InlineData(SwitchAvatarStatusType.Banned, "BANNED", "")]
    public void A_switch_is_answered_with_a_word_and_the_ticket(
        SwitchAvatarStatusType status,
        string word,
        string ticket
    )
    {
        var composer = new SwitchAvatarResultMessageComposer
        {
            RequestId = 42,
            Status = status,
            Ticket = ticket,
        };
        var result = PacketHarness.Encode(composer);

        result.Header.Should().Be(7792);
        result.PopInt().Should().Be(42);
        result.PopString().Should().Be(word);
        result.PopString().Should().Be(ticket);
        result.End.Should().BeTrue();
        composer.ToString().Should().NotContain("a-ticket", "a log keeps what it prints");
    }

    [Fact]
    public void The_state_names_the_avatar_it_is_about()
    {
        var state = PacketHarness.Encode(
            new AvatarManagementStateMessageComposer { AvatarId = PLAYER, IsAvailable = true }
        );

        state.Header.Should().Be(7793);
        state.PopString().Should().Be("7");
        state.PopBoolean().Should().BeTrue();
        state.End.Should().BeTrue();
    }

    [Fact]
    public void The_user_object_ends_with_the_avatar_id_only_where_it_is_read_and_available()
    {
        var available = UserObject(isAvailable: true);
        var plain = Bytes(available);

        // What a client without the feature is sent never changes.
        Bytes(UserObject(isAvailable: false)).Should().Equal(plain);
        Bytes(UserObject(isAvailable: false), ClientFeatures.AVATAR_MANAGEMENT)
            .Should()
            .Equal(plain);
        Bytes(available, ClientFeatures.AVATAR_MANAGEMENT)
            .Should()
            .Equal([.. plain, 0, 1, (byte)'7']);
    }

    [Theory]
    [InlineData(new string[0], true, false, null)]
    [InlineData(new[] { ClientFeatures.AVATAR_MANAGEMENT }, true, true, null)]
    [InlineData(new[] { ClientFeatures.AVATAR_MANAGEMENT }, false, false, null)]
    [InlineData(
        new[] { ClientFeatures.AVATAR_MANAGEMENT, ClientFeatures.AVATAR_MANAGEMENT_STATE },
        true,
        true,
        true
    )]
    [InlineData(
        new[] { ClientFeatures.AVATAR_MANAGEMENT, ClientFeatures.AVATAR_MANAGEMENT_STATE },
        false,
        false,
        false
    )]
    public async Task The_login_tells_a_client_with_the_switcher_whether_the_player_may_use_it(
        string[] features,
        bool available,
        bool inUserObject,
        bool? state
    )
    {
        var fakes = new Fakes();

        fakes.Handlers["GetSummaryAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSummarySnapshot>());
        fakes.Handlers[nameof(IPlayerOnboardingService.GetLoginActionsAsync)] = _ =>
            Task.FromResult(ImmutableArray<short>.Empty);
        fakes.Handlers[nameof(IPlayerAvatarService.IsAvailableAsync)] = _ =>
            Task.FromResult(available);

        await new InfoRetrieveMessageHandler(
            fakes.Create<Orleans.IGrainFactory>(),
            Options.Create(new PlayerConfig()),
            fakes.Create<IPlayerOnboardingService>(),
            fakes.Create<IPlayerSafetyLockService>(),
            fakes.Create<IPlayerNameChangeService>(),
            fakes.Create<IPlayerAvatarService>()
        ).HandleAsync(
            new InfoRetrieveMessage(),
            Context(fakes, features),
            TestContext.Current.CancellationToken
        );

        var sent = fakes.Sent().ToList();

        sent[0]
            .Should()
            .BeOfType<UserObjectMessage>()
            .Which.AvatarManagementAvailable.Should()
            .Be(inUserObject);
        sent.Skip(1)
            .Should()
            .Equal(
                state is { } shown
                    ?
                    [
                        new AvatarManagementStateMessageComposer
                        {
                            AvatarId = PLAYER,
                            IsAvailable = shown,
                        },
                    ]
                    : []
            );
    }

    [Theory]
    [InlineData(false, false, NameCheckPurpose.OwnName)]
    [InlineData(true, false, NameCheckPurpose.FirstName)]
    [InlineData(true, true, NameCheckPurpose.PaidChange)]
    public async Task A_name_check_says_what_it_is_for_and_only_the_paid_ones_answer_says_so_back(
        bool feature,
        bool paid,
        NameCheckPurpose purpose
    )
    {
        var harness = Harness<IPlayerOnboardingService>();

        harness.Fakes.Handlers[nameof(IPlayerOnboardingService.CheckNameAsync)] = _ =>
            Task.FromResult(new NameCheck(NameCheckResult.Available, "Alex", []));

        if (feature)
            harness.Fakes.Handlers["get_ClientFeatures"] = _ =>
                ClientFeatures.Known([ClientFeatures.AVATAR_MANAGEMENT]);

        var reply = (
            await harness.SendAsync(
                PacketHarness.Incoming("CheckUserNameMessageEvent"),
                PacketHarness.Payload(w =>
                {
                    w.String("Alex");

                    if (paid)
                        w.Bool(true);
                }),
                PLAYER
            )
        )
            .Should()
            .ContainSingle()
            .Subject;

        harness
            .Fakes.Log.Of(nameof(IPlayerOnboardingService.CheckNameAsync))
            .Single()
            .Args[2]
            .Should()
            .Be(purpose);
        reply.PopInt().Should().Be(0);
        reply.PopString().Should().Be("Alex");
        reply.PopInt().Should().Be(0);

        if (paid)
            reply.PopBoolean().Should().BeTrue();

        reply.End.Should().BeTrue();
    }

    [Fact]
    public async Task A_new_avatar_is_asked_of_the_service_as_it_was_sent()
    {
        var harness = Harness<IPlayerAvatarService>();

        harness.Fakes.Handlers["get_RemoteAddress"] = _ => ADDRESS;
        harness.Fakes.Handlers[nameof(IPlayerAvatarService.CreateAsync)] = _ =>
            Task.FromResult(NewAvatarResult.Failed(CreateAvatarFailureType.OutOfSlots));

        var reply = (await harness.SendAsync(7791, NewAvatarPayload(), PLAYER)).Single();

        harness
            .Fakes.Log.Of(nameof(IPlayerAvatarService.CreateAsync))
            .Single()
            .Args.Take(3)
            .Should()
            .Equal(new PlayerId(PLAYER), new NewAvatar("Alex", "F", "hd-600-1", true), ADDRESS);
        PopAvatar(reply).Should().Be(("-2", "", ""));
        reply.PopInt().Should().Be(41);
    }

    [Fact]
    public async Task A_switch_is_asked_of_the_service_for_the_sessions_player_and_address()
    {
        var harness = Harness<IPlayerAvatarService>();

        harness.Fakes.Handlers["get_RemoteAddress"] = _ => ADDRESS;
        harness.Fakes.Handlers[nameof(IPlayerAvatarService.SwitchAsync)] = _ =>
            Task.FromResult(AvatarSwitch.To("a-ticket"));

        var reply = (
            await harness.SendAsync(7792, PacketHarness.Payload(w => w.Int(42).String("9")), PLAYER)
        ).Single();

        harness
            .Fakes.Log.Of(nameof(IPlayerAvatarService.SwitchAsync))
            .Single()
            .Args.Take(3)
            .Should()
            .Equal(new PlayerId(PLAYER), "9", ADDRESS);
        (reply.PopInt(), reply.PopString(), reply.PopString()).Should().Be((42, "OK", "a-ticket"));
    }

    [Fact]
    public async Task The_list_is_the_sessions_players()
    {
        var harness = Harness<IPlayerAvatarService>();

        harness.Fakes.Handlers[nameof(IPlayerAvatarService.GetRosterAsync)] = call =>
            Task.FromResult((PlayerId)call.Args[0]! == PLAYER ? Roster : null!);

        var reply = (await harness.SendAsync(7790, [], PLAYER)).Single();

        reply.PopInt().Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("m,m,f")]
    [InlineData("M,m")]
    public async Task A_client_with_the_switcher_always_gets_a_look_of_each_gender(string genders)
    {
        var fakes = new Fakes();
        var config = new PlayerConfig
        {
            HotLooks =
            [
                .. genders
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(
                        (gender, i) => new HotLookConfig { Gender = gender, Figure = $"hd-{i}-1" }
                    ),
            ],
        };

        await new GetHotLooksMessageHandler(Options.Create(config)).HandleAsync(
            new GetHotLooksMessage { Amount = 2 },
            Context(fakes, [ClientFeatures.AVATAR_MANAGEMENT]),
            TestContext.Current.CancellationToken
        );

        fakes
            .Sent()
            .Single()
            .Should()
            .BeOfType<HotLooksMessageComposer>()
            .Which.Looks.Select(x => x.Gender.ToLowerInvariant())
            .Should()
            .Equal("m", "f");
    }

    [Fact]
    public async Task A_hotel_without_looks_sends_an_older_client_none()
    {
        var fakes = new Fakes();

        await new GetHotLooksMessageHandler(Options.Create(new PlayerConfig())).HandleAsync(
            new GetHotLooksMessage { Amount = 20 },
            Context(fakes, []),
            TestContext.Current.CancellationToken
        );

        fakes
            .Sent()
            .Single()
            .Should()
            .BeOfType<HotLooksMessageComposer>()
            .Which.Looks.Should()
            .BeEmpty();
    }

    private static byte[] NewAvatarPayload() =>
        PacketHarness.Payload(w =>
            w.String("Alex").String("F").String("hd-600-1").String("").Bool(true).Int(41)
        );

    private static PacketHarness Harness<TService>()
        where TService : class
    {
        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(TService)] = harness.Fakes.Create<TService>();

        return harness;
    }

    private static MessageContext Context(Fakes fakes, string[] features)
    {
        fakes.Handlers["get_ClientFeatures"] = _ => ClientFeatures.Known(features);

        return new MessageContext(fakes.Create<ISessionContext>(), PLAYER, -1);
    }

    private static UserObjectMessage UserObject(bool isAvailable) =>
        new()
        {
            Player = Activator.CreateInstance<PlayerSummarySnapshot>() with
            {
                PlayerId = PLAYER,
                Name = "Alice",
                Figure = "hd-180-1",
                Motto = "",
            },
            MaxRespectPerDay = 3,
            AvatarManagementAvailable = isAvailable,
        };

    private static (string, string, string) PopAvatar(ClientPacket packet) =>
        (packet.PopString(), packet.PopString(), packet.PopString());

    private static ClientPacket Encode(IComposer composer, string? feature) =>
        feature is null
            ? PacketHarness.Encode(composer)
            : new ClientPacket(
                PacketHarness.Protocol.Serializers[composer.GetType()].Header,
                Bytes(composer, feature)
            );

    /// <summary>The payload a session that named <paramref name="feature"/> is written.</summary>
    private static byte[] Bytes(IComposer composer, string? feature = null)
    {
        var type = composer.GetType();
        var serializer = feature is null
            ? PacketHarness.Protocol.Serializers[type]
            : PacketHarness.Protocol.FeatureSerializers[feature][type];
        using var written = serializer.Serialize(composer);

        return written.ToArray()[6..];
    }
}
