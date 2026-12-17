using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Achievements.Grains;
using Turbo.Primitives.Achievements.Snapshots;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// An achievement resolution furni in its room: what its owner asks goes to their
/// <see cref="IPlayerResolutionGrain"/> with what its definition offers, and what that grain says
/// back is what it shows, as the string array the client draws (state, badge, name, date). It
/// asks again when its room loads and when the time is up.
/// </summary>
public sealed class AchievementResolutionFurniTests
{
    private const int STATUE = 90;

    // The owner the harness gives its furni.
    private const int OWNER = 1;
    private const int GUEST = 2;
    private const int ACHIEVEMENT = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);

    public AchievementResolutionFurniTests()
    {
        // The answer arrives as a remote interaction, which makes sure the room is loaded: it
        // keeps no pets or bots to read.
        _room.Harness.State.IsPetsLoaded = true;
        _room.Harness.State.IsBotsLoaded = true;
    }

    [Fact]
    public async Task What_its_owner_asks_is_told_to_their_resolutions()
    {
        Add(
            """{"achievement_resolution":{"achievements":["RoomEntry","Login"],"endsAt":"2027-01-31T00:00:00Z"}}"""
        );

        (await AskAsync(OWNER, Open())).Should().BeTrue();
        (await AskAsync(OWNER, Open(ACHIEVEMENT))).Should().BeTrue();
        (await AskAsync(OWNER, new ResetResolutionInteraction())).Should().BeTrue();

        var told = _room.Harness.Fakes.Log.On<IPlayerResolutionGrain>().ToList();

        told.Select(x => x.Method)
            .Should()
            .Equal(
                nameof(IPlayerResolutionGrain.OpenAsync),
                nameof(IPlayerResolutionGrain.MakeAsync),
                nameof(IPlayerResolutionGrain.ResetAsync)
            );
        told.Select(x => Convert.ToInt32(x.Key)).Should().OnlyContain(x => x == OWNER);
        told[1].Args[1].Should().Be(ACHIEVEMENT);
        told.Select(x => (ResolutionFurniSnapshot)x.Args[0]!)
            .Should()
            .AllSatisfy(furni =>
            {
                furni.ItemId.Should().Be((RoomObjectId)STATUE);
                furni.Achievements.Should().Equal("RoomEntry", "Login");
                furni.EndsAtUtc.Should().Be(new DateTime(2027, 1, 31, 0, 0, 0, DateTimeKind.Utc));
            });
    }

    [Fact]
    public async Task Nobody_but_its_owner_may_ask_anything()
    {
        Add();

        (await AskAsync(GUEST, Open())).Should().BeFalse();
        (await AskAsync(GUEST, Open(ACHIEVEMENT))).Should().BeFalse();
        (await AskAsync(GUEST, new ResetResolutionInteraction())).Should().BeFalse();

        _room.Harness.Fakes.Log.On<IPlayerResolutionGrain>().Should().BeEmpty();
    }

    [Fact]
    public async Task It_shows_the_trophy_it_was_told_it_became()
    {
        var statue = Add();

        await ShowAsync(
            new()
            {
                State = ResolutionStates.ACHIEVED,
                BadgeCode = "ACH_RoomEntry2",
                PlayerName = "resolver",
                Date = "19-12-2026",
            }
        );

        Shown(statue).Should().Equal("2", "ACH_RoomEntry2", "resolver", "19-12-2026");
    }

    [Theory]
    [InlineData(ResolutionStates.ACHIEVED)]
    [InlineData(ResolutionStates.FAILED)]
    public async Task One_that_is_over_takes_no_more_questions(int state)
    {
        Add();
        await ShowAsync(new() { State = state });

        (await AskAsync(OWNER, Open())).Should().BeFalse();
        (await AskAsync(OWNER, new ResetResolutionInteraction())).Should().BeFalse();
    }

    [Fact]
    public async Task A_player_cannot_tell_it_what_to_show()
    {
        var statue = Add();
        var forged = new ShowResolutionInteraction { State = ResolutionStates.ACHIEVED };

        (await AskAsync(OWNER, forged)).Should().BeFalse();

        statue.Logic.StuffData.GetState().Should().Be(ResolutionStates.NOT_STARTED);
    }

    [Fact]
    public async Task It_asks_what_became_of_it_once_the_time_is_up()
    {
        var statue = Add();

        await ShowAsync(Running(days: 60));
        Shown(statue).Should().Equal("1", ResolutionFurniData.NO_BADGE, "", "");

        await RunTimersAsync(TimeSpan.FromDays(59));
        Settled().Should().Be(0);

        await RunTimersAsync(TimeSpan.FromDays(61));
        Settled().Should().Be(1);
    }

    [Fact]
    public async Task One_that_was_dropped_or_picked_up_waits_for_nothing()
    {
        var statue = Add();

        await ShowAsync(Running(days: 1));
        await ShowAsync(new() { State = ResolutionStates.NOT_STARTED });
        await RunTimersAsync(TimeSpan.FromDays(2));

        await ShowAsync(Running(days: 1));
        await statue.Logic.OnPickupAsync(ActionContext.CreateForPlayer(OWNER, 1), Ct);
        await RunTimersAsync(TimeSpan.FromDays(2));

        Settled().Should().Be(0);
    }

    [Fact]
    public async Task Only_one_that_runs_asks_again_when_its_room_loads()
    {
        var statue = Add();

        await statue.Logic.OnAttachAsync(Ct);
        Settled().Should().Be(0);

        await ShowAsync(Running(days: 1));
        await statue.Logic.OnAttachAsync(Ct);
        Settled().Should().Be(1);
    }

    [Theory]
    [InlineData("ny2013_res")]
    [InlineData("ny2013_extrares")]
    [InlineData("ach_resolution_test")]
    [InlineData("china_c24_resolution1")]
    [InlineData("china_c24_resolution2")]
    public void Habbos_resolution_furni_have_the_logic_by_their_names(string className) =>
        StockFurnitureLogics.LogicOf(className).Should().Be("achievement_resolution");

    private IRoomFloorItem Add(string? definitionExtraData = null) =>
        _room.AddFloorItem(
            STATUE,
            5,
            5,
            "achievement_resolution",
            totalStates: 4,
            createLogic: (stuff, ctx) => new FurnitureAchievementResolutionLogic(stuff, ctx),
            definitionExtraData: definitionExtraData
        );

    private static OpenResolutionInteraction Open(int achievementId = 0) =>
        new() { AchievementId = achievementId };

    private ShowResolutionInteraction Running(int days) =>
        new()
        {
            State = ResolutionStates.IN_PROGRESS,
            EndsAtUtc = _room.Clock.GetUtcNow().UtcDateTime.AddDays(days),
        };

    private Task<bool> AskAsync(int playerId, FurnitureInteraction interaction) =>
        _room
            .Harness.State.ItemsById[(RoomObjectId)STATUE]
            .Logic.OnInteractAsync(ActionContext.CreateForPlayer(playerId, 1), interaction, Ct);

    private async Task ShowAsync(ShowResolutionInteraction show) =>
        (await _room.Harness.Room.InteractWithItemRemotelyAsync(STATUE, show, Ct))
            .Should()
            .BeTrue();

    private Task RunTimersAsync(TimeSpan after) =>
        _room
            .Harness.Module<RoomTimerSystem>()
            .ProcessTimersAsync(_room.Harness.NowMs() + (long)after.TotalMilliseconds, Ct);

    private int Settled() =>
        _room.Harness.Fakes.Log.Of(nameof(IPlayerResolutionGrain.SettleAsync)).Count();

    private static IReadOnlyList<string> Shown(IRoomFloorItem item) =>
        ((IStringStuffData)item.Logic.StuffData).Data;
}
