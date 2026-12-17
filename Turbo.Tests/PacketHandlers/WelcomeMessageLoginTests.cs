using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Handshake;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Availability;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Hotel.Grains;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Outgoing.Availability;
using Turbo.Primitives.Messages.Outgoing.Callforhelp;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Moderation.Snapshots;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Settings;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Texts;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.PacketHandlers;

/// <summary>
/// What a login sends unasked. The welcome message staff set in the admin panel is not among it:
/// the client asks for it as the message of the day (GetMOTD).
/// </summary>
public class WelcomeMessageLoginTests
{
    private const int PLAYER = 5;

    private readonly Fakes _fakes = new();
    private readonly Turbo.Authentication.PlayPolicies _policies = new(
        Microsoft
            .Extensions
            .Logging
            .Abstractions
            .NullLogger<Turbo.Authentication.PlayPolicies>
            .Instance
    );
    private readonly ISessionContext _session;
    private readonly SSOTicketMessageHandler _handler;
    private string _welcome = string.Empty;

    public WelcomeMessageLoginTests()
    {
        _fakes.Handlers["GetPlayerIdFromTicketAsync"] = _ => Task.FromResult(PLAYER);
        _fakes.Handlers["GetOwnedAsync"] = _ =>
            Task.FromResult(System.Collections.Immutable.ImmutableHashSet<int>.Empty);
        _fakes.Handlers["AdmitsAsync"] = _ => Task.FromResult(true);
        _fakes.Handlers["GetSettingsAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSettingsSnapshot>());
        _fakes.Handlers["GetFavouriteRoomIdsAsync"] = _ =>
            Task.FromResult(ImmutableArray<RoomId>.Empty);
        _fakes.Handlers["GetClubGiftInfoAsync"] = _ => Task.FromResult(ClubGiftInfoSnapshot.Empty);
        _fakes.Handlers["GetUnseenItemsAsync"] = _ =>
            Task.FromResult(ImmutableDictionary<UnseenItemCategory, ImmutableArray<int>>.Empty);
        _fakes.Handlers["GetSummaryAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSummarySnapshot>());
        _fakes.Handlers[nameof(ICallForHelpService.GetTopicsAsync)] = _ => Task.FromResult(TOPICS);
        _fakes.Handlers[nameof(IWelcomeMessageGrain.GetMessageAsync)] = _ =>
            Task.FromResult(_welcome);

        _fakes.Handlers["GetLoginActionsAsync"] = _ => Task.FromResult(_loginActions);

        _session = _fakes.Create<ISessionContext>("session");
        _handler = new SSOTicketMessageHandler(
            _fakes.Create<IAuthenticationService>(),
            _fakes.Create<ISessionGateway>(),
            _fakes.Create<Orleans.IGrainFactory>(),
            _fakes.Create<INavigatorService>(),
            _fakes.Create<ISanctionService>(),
            _fakes.Create<IHotelAvailability>(),
            _fakes.Create<IHotelTextProvider>(),
            _fakes.Create<Turbo.Primitives.Figures.IPlayerClothingService>(),
            _fakes.Create<ICallForHelpService>(),
            _fakes.Create<Turbo.Primitives.Players.Onboarding.IPlayerOnboardingService>(),
            _fakes.Create<Turbo.Primitives.Moderation.IModerationToolService>(),
            _fakes.Create<Turbo.Primitives.Moderation.IModerationIssueService>(),
            _fakes.Create<Turbo.Primitives.Players.Notifications.IPlayerNoticeService>(),
            _fakes.Create<Turbo.Primitives.Tracking.IClientTelemetry>(),
            _policies,
            _fakes.Create<Turbo.Primitives.Campaigns.ICampaignCalendarService>()
        );
    }

    private static readonly ImmutableArray<CfhCategorySnapshot> TOPICS =
    [
        new()
        {
            Name = "game_interruption",
            Topics =
            [
                new()
                {
                    Id = 22,
                    Name = "flooding",
                    Consequence = "mods_till_logout",
                },
            ],
        },
    ];

    private ImmutableArray<short> _loginActions = [];

    private Task LogInAsync() =>
        _handler
            .HandleAsync(
                new SSOTicketMessage { SSO = "ticket" },
                new MessageContext(_session, 0, -1),
                CancellationToken.None
            )
            .AsTask();

    private List<object?> SentToSession() =>
        [
            .. _fakes
                .Log.On<ISessionContext>()
                .Where(x => x.Method == "SendComposerAsync")
                .Select(x => x.Args[0]),
        ];

    [Fact]
    public async Task InMaintenance_StaffWhoGetIn_AreToldTheHotelIsClosed_AfterItsStatus()
    {
        var notice = new InfoHotelClosedMessageComposer
        {
            OpenHour = 18,
            OpenMinute = 5,
            UserThrownOutAtClose = false,
        };
        _fakes.Handlers[nameof(IHotelAvailability.ClosedNotice)] = _ => notice;

        await LogInAsync();

        var sent = SentToSession().ToList();
        sent.Should().ContainSingle(x => ReferenceEquals(x, notice));
        sent.IndexOf(notice)
            .Should()
            .BeGreaterThan(sent.FindIndex(x => x is AvailabilityStatusMessageComposer));
    }

    [Fact]
    public async Task TheNewUserFlowsSteps_AreTheLoginsSuggestedActions()
    {
        _loginActions = [0, 1];

        await LogInAsync();

        SentToSession()
            .OfType<Turbo.Primitives.Messages.Outgoing.Handshake.AuthenticationOKMessage>()
            .Should()
            .ContainSingle()
            .Which.SuggestedLoginActions.Should()
            .Equal(0, 1);
    }

    [Fact]
    public async Task TheCallForHelpTopics_AreSentAtLogin()
    {
        await LogInAsync();

        SentToSession()
            .OfType<CfhTopicsInitMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.Categories.Should()
            .Equal(TOPICS);
    }

    // The client forgets its count on AuthenticationOK and never asks for it (build 140).
    [Fact]
    public async Task HowManyGroupInvitationsAreOpen_IsSentAtLogin_AfterAuthenticationOK()
    {
        await LogInAsync();

        var calls = _fakes.Log.Calls.ToList();
        var count = calls.FindIndex(x =>
            x.Interface == typeof(Turbo.Primitives.Guilds.Grains.IPlayerGuildInvitationGrain)
            && x.Method == "SendCountAsync"
        );

        count
            .Should()
            .BeGreaterThan(
                calls.FindIndex(x =>
                    x.Args.FirstOrDefault()
                    is Turbo.Primitives.Messages.Outgoing.Handshake.AuthenticationOKMessage
                )
            );
    }

    [Fact]
    public async Task TheRewardTracks_AreSentAtLogin_Unasked()
    {
        await LogInAsync();

        _fakes
            .Log.Of("SendTracksAsync")
            .Should()
            .ContainSingle()
            .Which.Interface.Should()
            .Be<Turbo.Primitives.Quests.Grains.IPlayerRewardTrackGrain>();
    }

    [Fact]
    public async Task AWelcomeMessage_IsNotPushedAtLogin_TheClientAsksForIt()
    {
        _welcome = "Welcome to the hotel!";

        await LogInAsync();

        var sent = SentToSession();
        sent.Should().NotBeEmpty();
        sent.OfType<MOTDNotificationEventMessageComposer>().Should().BeEmpty();
    }

    [Fact]
    public async Task TheLogin_IsNotTheFirstLoginOfTheDay()
    {
        await LogInAsync();

        SentToSession()
            .OfType<Turbo.Primitives.Messages.Outgoing.Handshake.IsFirstLoginOfDayMessage>()
            .Should()
            .ContainSingle()
            .Which.IsFirstLoginOfDay.Should()
            .BeFalse();
    }
}
