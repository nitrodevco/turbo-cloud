using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Authentication;
using Turbo.Database.Entities.Players;
using Turbo.Gamedata.Figures;
using Turbo.Habbo.Files;
using Turbo.Players.Accounts;
using Turbo.Players.Avatars;
using Turbo.Players.Configuration;
using Turbo.Players.Onboarding;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Moderation.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Avatars;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Events;
using Turbo.Primitives.Players.Grains.Settings;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Onboarding;
using Turbo.Primitives.Policies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// Client build 153's avatar switcher down to the rows and the login: what an account is, the
/// slots it has, what a new avatar is refused for, and that a switch logs in as another avatar of
/// the player's own account and never as anyone else.
/// </summary>
public sealed class PlayerAvatarServiceTests : IDisposable
{
    private const int ALICE = 1;
    private const int ALICES_SECOND = 2;
    private const int BOB = 3;
    private const string ADDRESS = "203.0.113.7";
    private const string LOOK = "hr-100-1.hd-180-1";
    private static readonly DateTime NOW = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly TestEventBus _events = new();
    private readonly ManualTimeProvider _clock = new(NOW);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PlayerAvatarServiceTests()
    {
        _db.Insert(Player(ALICE, "Alice"));
        _db.Insert(Player(BOB, "Bob"));
        _db.Insert(Player(ALICES_SECOND, "Alicia", account: ALICE));
        _fakes.Handlers[nameof(IFigureDataProvider.GetAsync)] = _ =>
            Task.FromResult(FigureData.Empty);
        _events.Record<PlayerRegisteredEvent>();
    }

    public void Dispose() => _db.Dispose();

    private static PlayerEntity Player(
        int id,
        string name,
        int? account = null,
        bool locked = false,
        bool system = false
    ) =>
        new()
        {
            Id = id,
            Name = name,
            Figure = LOOK,
            Gender = AvatarGenderType.Male,
            PlayerStatus = PlayerStatusType.Offline,
            AccountPlayerEntityId = account,
            SafetyLocked = locked,
            IsSystemAccount = system,
        };

    private PlayerAvatarService Service(
        AvatarsConfig? config = null,
        IGamePolicies? policies = null
    )
    {
        var players = Options.Create(new PlayerConfig { Avatars = config ?? new AvatarsConfig() });

        return new(
            _db,
            players,
            _fakes.Create<IGrainFactory>(),
            new PlayerAccountService(
                _db,
                new PassThroughWordFilter(),
                Options.Create(new OnboardingConfig { Enabled = true }),
                players,
                new PlayerNamePolicy(Options.Create(new PlayerConfig { BlockedNames = ["MOD-*"] })),
                NullLogger<IPlayerAccountService>.Instance,
                _events.System,
                policies
            ),
            new LoginTicketService(_db, _clock),
            _fakes.Create<ISanctionService>(),
            _fakes.Create<IFigureDataProvider>(),
            NullLogger<PlayerAvatarService>.Instance
        );
    }

    private static NewAvatar Avatar(
        string name = "Alex",
        string gender = "M",
        string figure = LOOK,
        bool isPublic = true
    ) => new(name, gender, figure, isPublic);

    private async Task<PlayerEntity?> ReadAsync(int id)
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db.Players.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, Ct);
    }

    [Theory]
    [InlineData(ALICE)]
    [InlineData(ALICES_SECOND)]
    public async Task An_account_lists_the_same_avatars_whichever_of_them_asks(int asking)
    {
        var roster = await Service().GetRosterAsync(asking, Ct);

        roster
            .Avatars.Select(x => (x.Id.Value, x.Name, x.Figure))
            .Should()
            .Equal((ALICE, "Alice", LOOK), (ALICES_SECOND, "Alicia", LOOK));
        (roster.CreatableSlots, roster.EmptySlots).Should().Be((3, 0), "5 less the 2 there are");
    }

    [Fact]
    public async Task A_player_with_no_other_avatar_is_an_account_of_their_own()
    {
        var roster = await Service().GetRosterAsync(BOB, Ct);

        roster.Avatars.Should().ContainSingle().Which.Id.Value.Should().Be(BOB);
        roster.CreatableSlots.Should().Be(4);
    }

    [Fact]
    public async Task A_limit_lowered_below_what_an_account_has_leaves_no_slot_and_every_avatar()
    {
        var roster = await Service(new AvatarsConfig { MaxPerAccount = 1 })
            .GetRosterAsync(ALICE, Ct);

        roster.Avatars.Should().HaveCount(2);
        (roster.CreatableSlots, roster.EmptySlots).Should().Be((0, 0));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public async Task A_player_who_may_not_use_it_sees_their_slots_empty_and_makes_and_switches_to_none(
        bool enabled,
        bool locked,
        bool system
    )
    {
        const int CAROL = 10;

        _db.Insert(Player(CAROL, "Carol", locked: locked, system: system));
        _db.Insert(Player(CAROL + 1, "Carola", account: CAROL));

        var service = Service(new AvatarsConfig { Enabled = enabled });
        var roster = await service.GetRosterAsync(CAROL, Ct);
        var made = await service.CreateAsync(CAROL, Avatar(), ADDRESS, Ct);
        var switched = await service.SwitchAsync(CAROL, $"{CAROL + 1}", ADDRESS, Ct);

        (await service.IsAvailableAsync(CAROL, Ct)).Should().BeFalse();
        (await service.MayCreateAsync(CAROL, Ct)).Should().BeFalse();
        roster.Avatars.Should().HaveCount(2);
        (roster.CreatableSlots, roster.EmptySlots).Should().Be((0, 3));
        made.Should().Be(NewAvatarResult.Failed(CreateAvatarFailureType.OutOfSlots));
        switched.Should().Be(AvatarSwitch.Refused(SwitchAvatarStatusType.NotAvailable));
    }

    [Fact]
    public async Task A_new_avatar_is_a_player_of_the_same_account_whose_name_step_is_done()
    {
        // Asked for by the account's second avatar: the account stays the first's.
        var made = await Service()
            .CreateAsync(ALICES_SECOND, Avatar(" Alex ", "F", LOOK), ADDRESS, Ct);

        made.Created.Should().NotBeNull();

        var row = (await ReadAsync(made.Created!.Id))!;

        (made.Created.Name, made.Created.Figure).Should().Be(("Alex", LOOK));
        (row.Name, row.Gender, row.AccountPlayerEntityId)
            .Should()
            .Be(("Alex", AvatarGenderType.Female, ALICE));
        row.OnboardingNamePending.Should().BeFalse("the player has just named it");
        row.OnboardingRoomPending.Should().BeTrue("it has no room yet");
        _fakes
            .Log.Of(nameof(IPlayerSettingsGrain.SetProfileHiddenAsync))
            .Should()
            .BeEmpty("a profile is public unless asked otherwise");

        await _events.WhenPublishedAsync<PlayerRegisteredEvent>(1);

        var registered = _events.Of<PlayerRegisteredEvent>().Single();

        (registered.Source, registered.RemoteAddress)
            .Should()
            .Be((RegistrationSource.Avatar, ADDRESS));
    }

    [Fact]
    public async Task An_avatar_with_a_private_profile_has_it_hidden()
    {
        var made = await Service().CreateAsync(ALICE, Avatar(isPublic: false), ADDRESS, Ct);

        var hidden = _fakes
            .Log.Of(nameof(IPlayerSettingsGrain.SetProfileHiddenAsync))
            .Should()
            .ContainSingle()
            .Subject;

        hidden.Args[0].Should().Be(true);
        Convert.ToInt64(hidden.Key).Should().Be(made.Created!.Id.Value);
    }

    [Fact]
    public async Task An_avatar_is_kept_when_its_profile_could_not_be_hidden()
    {
        _fakes.Handlers[nameof(IPlayerSettingsGrain.SetProfileHiddenAsync)] = _ =>
            throw new TimeoutException();

        var made = await Service().CreateAsync(ALICE, Avatar(isPublic: false), ADDRESS, Ct);

        made.Created.Should().NotBeNull();
    }

    [Theory]
    [InlineData("Al", "M", LOOK, CreateAvatarFailureType.InvalidName)]
    [InlineData("al ex", "M", LOOK, CreateAvatarFailureType.InvalidName)]
    [InlineData("MOD-Alex", "M", LOOK, CreateAvatarFailureType.InvalidName)]
    [InlineData("bob", "M", LOOK, CreateAvatarFailureType.InvalidName)]
    [InlineData("Alice", "M", LOOK, CreateAvatarFailureType.InvalidName)]
    [InlineData("Alex", "M", "", CreateAvatarFailureType.InvalidFigure)]
    [InlineData("Alex", "M", "not a figure", CreateAvatarFailureType.InvalidFigure)]
    [InlineData("Alex", "U", LOOK, CreateAvatarFailureType.InvalidFigure)]
    [InlineData("Alex", "", LOOK, CreateAvatarFailureType.InvalidFigure)]
    public async Task What_is_wrong_with_a_new_avatar_has_its_own_answer_and_makes_none(
        string name,
        string gender,
        string figure,
        CreateAvatarFailureType failure
    )
    {
        var service = Service();

        (await service.CreateAsync(ALICE, Avatar(name, gender, figure), ADDRESS, Ct))
            .Should()
            .Be(NewAvatarResult.Failed(failure));
        (await service.GetRosterAsync(ALICE, Ct)).Avatars.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_figure_longer_than_the_hotel_keeps_is_refused()
    {
        var figure = string.Join('.', Enumerable.Repeat("hd-180-1", 40));

        (await Service().CreateAsync(ALICE, Avatar(figure: figure), ADDRESS, Ct))
            .Failure.Should()
            .Be(CreateAvatarFailureType.InvalidFigure);
    }

    [Fact]
    public async Task A_new_avatar_wears_only_what_a_player_without_the_club_may()
    {
        var data = FigureDataProvider.Build(
            FigureDataFile.Parse(
                Encoding.UTF8.GetBytes(
                    """
                    <?xml version="1.0" encoding="UTF-8"?>
                    <figuredata>
                      <colors>
                        <palette id="1"><color id="1" index="0" club="0" selectable="1">FFCB98</color></palette>
                      </colors>
                      <sets>
                        <settype type="hd" paletteid="1" mand_m_0="1" mand_f_0="1" mand_m_1="1" mand_f_1="1">
                          <set id="180" gender="M" club="0" colorable="1" selectable="1" preselectable="1"/>
                        </settype>
                        <settype type="ha" paletteid="1" mand_m_0="0" mand_f_0="0" mand_m_1="0" mand_f_1="0">
                          <set id="1" gender="U" club="2" colorable="1" selectable="1" preselectable="0"/>
                          <set id="2" gender="U" club="0" colorable="1" selectable="1" preselectable="0" sellable="1"/>
                        </settype>
                      </sets>
                    </figuredata>
                    """
                )
            )
        );
        _fakes.Handlers[nameof(IFigureDataProvider.GetAsync)] = _ => Task.FromResult(data);

        var club = await Service()
            .CreateAsync(ALICE, Avatar("Alex", figure: "hd-180-1.ha-1-1"), ADDRESS, Ct);
        var sold = await Service()
            .CreateAsync(ALICE, Avatar("Alexa", figure: "hd-180-1.ha-2-1"), ADDRESS, Ct);

        club.Created!.Figure.Should().Be("hd-180-1");
        sold.Created!.Figure.Should().Be("hd-180-1");
        (await ReadAsync(club.Created.Id))!.Figure.Should().Be("hd-180-1");
    }

    [Fact]
    public async Task A_registration_policys_refusal_has_no_answer_of_its_own()
    {
        _fakes.Handlers[nameof(IGamePolicies.DecideRegistrationAsync)] = _ =>
            ValueTask.FromResult(RegistrationDecision.Refuse("Too many from here."));

        (
            await Service(policies: _fakes.Create<IGamePolicies>())
                .CreateAsync(ALICE, Avatar(), ADDRESS, Ct)
        )
            .Should()
            .Be(NewAvatarResult.Failed(CreateAvatarFailureType.Refused));
    }

    [Fact]
    public async Task An_account_makes_avatars_up_to_its_limit()
    {
        var service = Service(new AvatarsConfig { MaxPerAccount = 3 });

        (await service.CreateAsync(ALICE, Avatar("Alex"), ADDRESS, Ct))
            .Created.Should()
            .NotBeNull();
        (await service.CreateAsync(ALICE, Avatar("Alexa"), ADDRESS, Ct))
            .Failure.Should()
            .Be(CreateAvatarFailureType.OutOfSlots);
        (await service.MayCreateAsync(ALICES_SECOND, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task The_limit_is_counted_again_as_an_avatar_is_saved()
    {
        // Another session's avatar lands after this one was told there is a slot.
        _db.BeforeNextTransaction = () =>
        {
            _db.Insert(Player(20, "Alexa", account: ALICE));

            return Task.CompletedTask;
        };

        var made = await Service(new AvatarsConfig { MaxPerAccount = 3 })
            .CreateAsync(ALICE, Avatar("Alex"), ADDRESS, Ct);

        made.Failure.Should().Be(CreateAvatarFailureType.OutOfSlots);
        (await Service().GetRosterAsync(ALICE, Ct))
            .Avatars.Select(x => x.Name)
            .Should()
            .Equal("Alice", "Alicia", "Alexa");
    }

    [Theory]
    [InlineData(ALICE, ALICES_SECOND)]
    [InlineData(ALICES_SECOND, ALICE)]
    public async Task A_switch_logs_in_once_as_the_other_avatar_and_only_for_a_while(
        int from,
        int to
    )
    {
        var service = Service(new AvatarsConfig { TicketMinutes = 5 });
        var login = new AuthenticationService(_db, _clock);

        var first = await service.SwitchAsync(from, $"{to}", ADDRESS, Ct);

        first.Status.Should().Be(SwitchAvatarStatusType.Ok);
        first.ToString().Should().NotContain(first.Ticket);
        (await login.GetPlayerIdFromTicketAsync(first.Ticket, Ct)).Should().Be(to);
        (await login.GetPlayerIdFromTicketAsync(first.Ticket, Ct)).Should().Be(0, "used up");

        var late = await service.SwitchAsync(from, $"{to}", ADDRESS, Ct);

        await using (var db = await _db.CreateDbContextAsync(Ct))
            (await db.SecurityTickets.SingleAsync(Ct)).IpAddress.Should().Be(ADDRESS);

        _clock.Advance(TimeSpan.FromMinutes(5));

        (await login.GetPlayerIdFromTicketAsync(late.Ticket, Ct)).Should().Be(0, "too late");
    }

    [Theory]
    [InlineData("3")] // Bob, who has an account of his own
    [InlineData("1")] // Alice herself
    [InlineData("999")]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("+2")]
    [InlineData(" 2")]
    [InlineData("2.0")]
    [InlineData("99999999999999999999")]
    [InlineData("Alicia")]
    [InlineData("")]
    public async Task Only_another_avatar_of_the_players_own_account_gets_a_ticket(string avatarId)
    {
        (await Service().SwitchAsync(ALICE, avatarId, ADDRESS, Ct))
            .Should()
            .Be(AvatarSwitch.Refused(SwitchAvatarStatusType.NotFound));

        await using var db = await _db.CreateDbContextAsync(Ct);

        (await db.SecurityTickets.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task A_banned_avatar_gets_no_ticket()
    {
        _fakes.Handlers[nameof(ISanctionService.GetActiveBanAsync)] = call =>
            Task.FromResult(
                (PlayerId)call.Args[0]! == ALICES_SECOND
                    ? (PlayerSanctionSnapshot?)
                        System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
                            typeof(PlayerSanctionSnapshot)
                        )
                    : null
            );

        (await Service().SwitchAsync(ALICE, $"{ALICES_SECOND}", ADDRESS, Ct))
            .Should()
            .Be(AvatarSwitch.Refused(SwitchAvatarStatusType.Banned));
    }

    [Theory]
    // Another avatar's name: free, the player's own, one that is another player's.
    [InlineData("Alex", NameCheckPurpose.FirstName, false, NameCheckResult.Available)]
    [InlineData("Alice", NameCheckPurpose.FirstName, false, NameCheckResult.Taken)]
    [InlineData("Bob", NameCheckPurpose.FirstName, false, NameCheckResult.Taken)]
    // The paid change goes by its own rules, whatever slots there are.
    [InlineData("Alex", NameCheckPurpose.PaidChange, false, NameCheckResult.ChangeNotAllowed)]
    [InlineData("Alex", NameCheckPurpose.PaidChange, true, NameCheckResult.Available)]
    [InlineData("Alice", NameCheckPurpose.PaidChange, true, NameCheckResult.Available)]
    // An older client, which has no switcher.
    [InlineData("Alex", NameCheckPurpose.OwnName, false, NameCheckResult.ChangeNotAllowed)]
    [InlineData("Alex", NameCheckPurpose.OwnName, true, NameCheckResult.Available)]
    public async Task A_name_is_available_for_what_the_player_may_take_it_for(
        string name,
        NameCheckPurpose purpose,
        bool mayChange,
        NameCheckResult result
    )
    {
        _fakes.Handlers[nameof(IPlayerNameChangeService.MayChangeNowAsync)] = _ =>
            Task.FromResult(mayChange);

        (await Onboarding(new AvatarsConfig()).CheckNameAsync(ALICE, name, purpose, Ct))
            .Result.Should()
            .Be(result);
    }

    [Fact]
    public async Task A_free_name_is_no_avatars_to_a_player_with_no_slot_but_a_new_players_to_take()
    {
        const int NEW = 30;
        var newcomer = Player(NEW, "NewUser");
        newcomer.OnboardingNamePending = true;
        _db.Insert(newcomer);

        var onboarding = Onboarding(new AvatarsConfig { MaxPerAccount = 1 });

        (await onboarding.CheckNameAsync(ALICE, "Alex", NameCheckPurpose.FirstName, Ct))
            .Result.Should()
            .Be(NameCheckResult.ChangeNotAllowed);
        (await onboarding.CheckNameAsync(NEW, "Alex", NameCheckPurpose.FirstName, Ct))
            .Result.Should()
            .Be(NameCheckResult.Available);
        (await onboarding.CheckNameAsync(NEW, "NewUser", NameCheckPurpose.FirstName, Ct))
            .Result.Should()
            .Be(NameCheckResult.Available, "they may keep the name they signed up with");
    }

    private PlayerOnboardingService Onboarding(AvatarsConfig config) =>
        new(
            _db,
            _fakes.Create<IGrainFactory>(),
            new PassThroughWordFilter(),
            Options.Create(new OnboardingConfig { Enabled = true }),
            new PlayerNamePolicy(Options.Create(new PlayerConfig())),
            _fakes.Create<IPlayerNameChangeService>(),
            Service(config)
        );
}
