using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Handshake;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Availability;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Outgoing.Availability;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Inventory.Achievements;
using Turbo.Primitives.Messages.Outgoing.Moderation;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Moderation.Enums;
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
/// Who the login lets in: a banned player is told why and turned away before the session knows
/// who they are, and in maintenance only those holding the bypass node get past.
/// </summary>
public class LoginAdmissionTests
{
    private const int PLAYER = 5;

    private static readonly DateTime NOW = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly Fakes _fakes = new();
    private readonly Turbo.Authentication.PlayPolicies _policies = new(
        Microsoft
            .Extensions
            .Logging
            .Abstractions
            .NullLogger<Turbo.Authentication.PlayPolicies>
            .Instance
    );
    private readonly Dictionary<string, string> _hotelTexts = [];
    private readonly TestEventBus _events = new();
    private readonly ISessionContext _session;
    private readonly SSOTicketMessageHandler _handler;
    private PlayerSanctionSnapshot? _ban;
    private bool _admitted = true;
    private readonly System.Collections.Immutable.ImmutableArray<short> _loginActions = [];

    public LoginAdmissionTests()
    {
        _fakes.Handlers["GetPlayerIdFromTicketAsync"] = _ => Task.FromResult(PLAYER);
        _fakes.Handlers["GetOwnedAsync"] = _ =>
            Task.FromResult(System.Collections.Immutable.ImmutableHashSet<int>.Empty);
        _fakes.Handlers["GetActiveBanAsync"] = _ => Task.FromResult(_ban);
        _fakes.Handlers["AdmitsAsync"] = _ => Task.FromResult(_admitted);
        HotelTextFakes.Use(_fakes, key => _hotelTexts.GetValueOrDefault(key));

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
            _fakes.Create<Turbo.Primitives.Campaigns.ICampaignCalendarService>(),
            _events.System,
            new ManualTimeProvider(NOW)
        );
        _events.Record<Turbo.Primitives.Players.Events.PlayerLoggedInEvent>();
    }

    private static PlayerSanctionSnapshot Ban(DateTime? until, string reason = "spam") =>
        new()
        {
            Id = 1,
            PlayerId = PLAYER,
            Kind = SanctionKind.Ban,
            Reason = reason,
            IssuedAtUtc = NOW,
            ExpiresAtUtc = until,
        };

    private Task LogInAsync() =>
        _handler
            .HandleAsync(
                new SSOTicketMessage { SSO = "ticket" },
                new MessageContext(_session, 0, -1),
                CancellationToken.None
            )
            .AsTask();

    private IEnumerable<object?> SentToSession() =>
        _fakes
            .Log.On<ISessionContext>()
            .Where(x => x.Method == "SendComposerAsync")
            .Select(x => x.Args[0]);

    private bool Closed =>
        _fakes.Log.On<ISessionContext>().Any(x => x.Method == "CloseSessionAsync");

    private bool Bound => _fakes.Log.Of("AddSessionToPlayerAsync").Any();

    /// <summary>The login steps the handler recorded for the admin panel's login funnel.</summary>
    private IEnumerable<string> Steps =>
        _fakes.Log.Of("RecordLoginStep").Select(x => (string)x.Args[2]!);

    [Fact]
    public async Task ABannedPlayer_IsToldWhy_AndTurnedAwayBeforeTheSessionKnowsWhoTheyAre()
    {
        _ban = Ban(NOW.AddDays(3), "spamming the lobby");

        await LogInAsync();

        // The client has words of its own for a ban with an end, and puts the date in itself.
        SentToSession()
            .Should()
            .Equal(
                new BanInfoMessageComposer
                {
                    Reason = "spamming the lobby",
                    SecondsLeft = 3 * 24 * 60 * 60,
                    Text = "",
                },
                new DisconnectReasonEventMessageComposer
                {
                    Reason = DisconnectReasonEventMessageComposer.StillBanned,
                }
            );
        Closed.Should().BeTrue();
        Bound.Should().BeFalse();
        Steps.Should().Equal(Turbo.Primitives.Tracking.ClientLoginSteps.AUTH_FAIL);
    }

    [Fact]
    public async Task APermanentBan_SaysItHasNoEnd()
    {
        _ban = Ban(null);

        await LogInAsync();

        var told = SentToSession().OfType<BanInfoMessageComposer>().Single();

        told.SecondsLeft.Should().Be(BanInfoMessageComposer.NO_END);
        told.Text.Should().Be("You are banned from the hotel. Reason: spam");
    }

    [Fact]
    public async Task TheBanMessage_IsTheHotelsOwnWords_WhenItHasThem()
    {
        _hotelTexts["moderation.ban.message"] = "Banned until %1% (%0%).";
        _ban = Ban(NOW.AddHours(1));

        await LogInAsync();

        var told = SentToSession().OfType<BanInfoMessageComposer>().Single();

        told.SecondsLeft.Should().Be(60 * 60);
        told.Text.Should().Be("Banned until {expiryDate} (spam).");
    }

    [Fact]
    public async Task ABanLongerThanTheClientCanCount_IsToldAsTheLongestItCan()
    {
        _ban = Ban(NOW.AddYears(100));

        await LogInAsync();

        SentToSession()
            .OfType<BanInfoMessageComposer>()
            .Single()
            .SecondsLeft.Should()
            .Be(int.MaxValue);
    }

    [Fact]
    public async Task InMaintenance_APlayerWhoMayNotStay_IsToldWhatTheHotelSaysAndTurnedAway()
    {
        var refusal = new LoginFailedHotelClosedMessageComposer { OpenHour = 18, OpenMinute = 5 };
        _fakes.Handlers[nameof(IHotelAvailability.LoginRefusalAsync)] = _ =>
            Task.FromResult<IComposer>(refusal);
        _admitted = false;

        await LogInAsync();

        SentToSession().Should().ContainSingle().Which.Should().BeSameAs(refusal);
        Closed.Should().BeTrue();
        Bound.Should().BeFalse();
        Steps.Should().Equal(Turbo.Primitives.Tracking.ClientLoginSteps.AUTH_FAIL);
    }

    [Fact]
    public async Task APlayPolicy_RefusesTheLogin_WithItsReasonAndAddress_BeforeTheSessionKnowsWhoTheyAre()
    {
        var asked = new List<PlayRequest>();

        _policies.Register("audit", new Policy(r => Task.FromResult(PlayDecision.Allow), asked));
        _policies.Register(
            "gate",
            new Policy(
                r =>
                    Task.FromResult(
                        PlayDecision.Refuse("Vote for us first.", "https://vote.example.com/")
                    ),
                asked
            )
        );

        await LogInAsync();

        var popup = SentToSession()
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<NotificationDialogMessageComposer>()
            .Which;

        popup.NotificationType.Should().Be(SSOTicketMessageHandler.PLAY_REFUSED);
        popup.Parameters["message"].Should().Be("Vote for us first.");
        popup.Parameters["linkUrl"].Should().Be("https://vote.example.com/");
        popup.Parameters["display"].Should().Be("POP_UP");
        // Same order, so by plugin key: "audit" allows, then "gate" refuses.
        asked
            .Should()
            .HaveCount(2)
            .And.OnlyContain(x => x.PlayerId == PLAYER && x.Source == PlaySource.Login);
        Closed.Should().BeTrue();
        Bound.Should().BeFalse();
        Steps.Should().Equal(Turbo.Primitives.Tracking.ClientLoginSteps.AUTH_FAIL);
    }

    [Fact]
    public async Task APlayPolicy_ThatFails_IsPassedOver()
    {
        _policies.Register(
            "broken",
            new Policy(_ => throw new InvalidOperationException("down"), [])
        );

        await Record.ExceptionAsync(LogInAsync);

        Bound.Should().BeTrue();
        SentToSession().OfType<NotificationDialogMessageComposer>().Should().BeEmpty();
    }

    private sealed class Policy(
        Func<PlayRequest, Task<PlayDecision>> decide,
        List<PlayRequest> asked
    ) : IPlayPolicy
    {
        public async ValueTask<PlayDecision> CheckAsync(PlayRequest request, CancellationToken ct)
        {
            asked.Add(request);

            return await decide(request);
        }
    }

    [Fact]
    public async Task APlayerWhoIsNeitherBannedNorTurnedAway_ReachesTheSession()
    {
        // Everything after the session is bound is the login proper, which the fakes here do not
        // answer: what matters is that it was reached, and nobody was sent away.
        await Record.ExceptionAsync(LogInAsync);

        Bound.Should().BeTrue();
        Closed.Should().BeFalse();
        SentToSession().OfType<BanInfoMessageComposer>().Should().BeEmpty();
        Steps.Should().Equal(Turbo.Primitives.Tracking.ClientLoginSteps.AUTH_OK);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task A_login_raises_PlayerLoggedIn_once_and_a_refused_one_none(
        bool banned,
        int raised
    )
    {
        _ban = banned ? Ban(null) : null;

        await Record.ExceptionAsync(LogInAsync);
        await _events.WhenPublishedAsync<Turbo.Primitives.Players.Events.PlayerLoggedInEvent>(
            raised
        );

        _events
            .Of<Turbo.Primitives.Players.Events.PlayerLoggedInEvent>()
            .Select(x => x.PlayerId.Value)
            .Should()
            .Equal(Enumerable.Repeat(PLAYER, raised));
    }

    private const string ADDRESS = "198.51.100.4";

    /// <summary>
    /// An address ban or a VPN check at login needs the address the
    /// client connected from; the login's play policies and its event carry the session's, and the
    /// event's text leaves it out (personal data).
    /// </summary>
    [Fact]
    public async Task The_login_policies_and_PlayerLoggedIn_carry_the_clients_address()
    {
        var asked = new List<PlayRequest>();

        _fakes.Handlers["get_RemoteAddress"] = _ => ADDRESS;
        _policies.Register("vpn", new Policy(_ => Task.FromResult(PlayDecision.Allow), asked));

        await Record.ExceptionAsync(LogInAsync);
        await _events.WhenPublishedAsync<Turbo.Primitives.Players.Events.PlayerLoggedInEvent>(1);

        asked.Should().ContainSingle().Which.RemoteAddress.Should().Be(ADDRESS);
        var loggedIn = _events.Of<Turbo.Primitives.Players.Events.PlayerLoggedInEvent>().Single();
        loggedIn.RemoteAddress.Should().Be(ADDRESS);
        loggedIn.ToString().Should().NotContain(ADDRESS);
    }

    /// <summary>
    /// An auth log counts failed logins by player and address; every
    /// way a login is turned away raises PlayerLoginFailed with why, whose and from where.
    /// </summary>
    [Theory]
    [InlineData("ticket")]
    [InlineData("ban")]
    [InlineData("maintenance")]
    [InlineData("policy")]
    public async Task A_refused_login_raises_PlayerLoginFailed_with_why_and_the_address(
        string refusal
    )
    {
        _fakes.Handlers["get_RemoteAddress"] = _ => ADDRESS;
        _events.Record<Turbo.Primitives.Players.Events.PlayerLoginFailedEvent>();

        switch (refusal)
        {
            case "ticket":
                _fakes.Handlers["GetPlayerIdFromTicketAsync"] = _ => Task.FromResult(0);
                break;
            case "ban":
                _ban = Ban(null);
                break;
            case "maintenance":
                _admitted = false;
                break;
            default:
                _policies.Register(
                    "gate",
                    new Policy(_ => Task.FromResult(PlayDecision.Refuse("Vote first.")), [])
                );
                break;
        }

        await LogInAsync();
        await _events.WhenPublishedAsync<Turbo.Primitives.Players.Events.PlayerLoginFailedEvent>(1);

        var failed = _events
            .Of<Turbo.Primitives.Players.Events.PlayerLoginFailedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        (failed.Failure, failed.PlayerId?.Value, failed.Reason, failed.RemoteAddress)
            .Should()
            .Be(
                refusal switch
                {
                    "ticket" => (
                        Turbo.Primitives.Players.Events.LoginFailure.InvalidTicket,
                        (int?)null,
                        (string?)null,
                        ADDRESS
                    ),
                    "ban" => (
                        Turbo.Primitives.Players.Events.LoginFailure.Banned,
                        PLAYER,
                        null,
                        ADDRESS
                    ),
                    "maintenance" => (
                        Turbo.Primitives.Players.Events.LoginFailure.Maintenance,
                        PLAYER,
                        null,
                        ADDRESS
                    ),
                    _ => (
                        Turbo.Primitives.Players.Events.LoginFailure.RefusedByPolicy,
                        PLAYER,
                        "Vote first.",
                        ADDRESS
                    ),
                }
            );
        _events.Of<Turbo.Primitives.Players.Events.PlayerLoggedInEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task SuccessfulLoginDeliversPendingRewardsAfterEnablingNotifications()
    {
        _fakes.Handlers["GetSettingsAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSettingsSnapshot>());
        _fakes.Handlers["GetFavouriteRoomIdsAsync"] = _ =>
            Task.FromResult(ImmutableArray<RoomId>.Empty);
        _fakes.Handlers["GetClubGiftInfoAsync"] = _ => Task.FromResult(ClubGiftInfoSnapshot.Empty);
        _fakes.Handlers["GetUnseenItemsAsync"] = _ =>
            Task.FromResult(ImmutableDictionary<UnseenItemCategory, ImmutableArray<int>>.Empty);
        var summary = Activator.CreateInstance<PlayerSummarySnapshot>();
        summary = summary with { AchievementScore = 120 };
        _fakes.Handlers["GetSummaryAsync"] = _ => Task.FromResult(summary);

        await LogInAsync();

        var calls = _fakes.Log.Calls.ToList();
        var enabled = calls.FindIndex(x =>
            x.Method == "SendComposerAsync" && x.Args[0] is InfoFeedEnableMessageComposer
        );
        var delivered = calls.FindIndex(x => x.Method == "DeliverPendingRewardsAsync");
        enabled.Should().BeGreaterThan(-1);
        delivered.Should().BeGreaterThan(enabled);
        _fakes.Log.Of("DeliverPendingRewardsAsync").Should().ContainSingle();
        SentToSession()
            .OfType<AchievementsScoreEventMessageComposer>()
            .Single()
            .Score.Should()
            .Be(120);
        _fakes.Log.Of("ReconcileAsync").Should().ContainSingle();
    }

    [Fact]
    public async Task LoginSendsTheEffectsOnceAndDoesNotEmptyThemAgain()
    {
        // Habbo sends AvatarEffects once at login (hhus, 2026-10-12). Turbo sent the player's
        // effects and then an empty list, which the client takes as the whole list: every
        // effect was gone from the client after each login.
        _fakes.Handlers["GetSettingsAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSettingsSnapshot>());
        _fakes.Handlers["GetFavouriteRoomIdsAsync"] = _ =>
            Task.FromResult(ImmutableArray<RoomId>.Empty);
        _fakes.Handlers["GetClubGiftInfoAsync"] = _ => Task.FromResult(ClubGiftInfoSnapshot.Empty);
        _fakes.Handlers["GetUnseenItemsAsync"] = _ =>
            Task.FromResult(ImmutableDictionary<UnseenItemCategory, ImmutableArray<int>>.Empty);
        _fakes.Handlers["GetSummaryAsync"] = _ =>
            Task.FromResult(Activator.CreateInstance<PlayerSummarySnapshot>());

        await LogInAsync();

        SentToSession()
            .OfType<Turbo.Primitives.Messages.Outgoing.Inventory.Avatareffect.AvatarEffectsMessageComposer>()
            .Should()
            .ContainSingle();
    }
}
