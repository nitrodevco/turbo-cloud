using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The two Banzai furni that are not the game itself: the pyramid, a gate that opens and closes
/// on a timer of its own and never by a use, and the sphere, which shows the room's game: started,
/// held, who leads it and who won it (official client captures 2026-12-25, qlab-ctx45 to ctx47).
/// Both were plain furniture before.
/// </summary>
public sealed class BattleBanzaiSceneryTests
{
    private const int PYRAMID = 40;
    private const int SPHERE = 41;
    private const int COUNTER = 50;

    // Six avatar ticks open, six closed and no spread: three seconds each way.
    private const string PYRAMID_PARAMS = "6,6,0,0";
    private const int PYRAMID_MS = 3000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private readonly WiredRoom _room = new(10, 10);

    private RoomGameSystem Game => _room.Harness.Module<RoomGameSystem>();

    [Fact]
    public async Task The_pyramid_opens_and_closes_by_itself_and_is_walkable_only_while_open()
    {
        var pyramid = await AddPyramidAsync();

        (pyramid.GetState(), pyramid.CanWalk()).Should().Be((0, false), "closed to begin with");

        await TickMsAsync(PYRAMID_MS - 250);
        pyramid.GetState().Should().Be(0, "its time is not up");

        await TickMsAsync(250);
        (pyramid.GetState(), pyramid.CanWalk()).Should().Be((1, true), "open");

        await TickMsAsync(PYRAMID_MS);
        (pyramid.GetState(), pyramid.CanWalk()).Should().Be((0, false), "closed again");
    }

    [Fact]
    public async Task A_use_does_not_change_the_pyramid()
    {
        var pyramid = await AddPyramidAsync();

        await pyramid.OnUseAsync(Owner, 0, Ct);

        pyramid.GetState().Should().Be(0);
        pyramid.GetUsagePolicy().Should().Be(FurnitureUsageType.Nobody);
    }

    [Fact]
    public async Task The_custom_params_give_the_open_and_the_closed_time_in_half_seconds()
    {
        var pyramid = await AddPyramidAsync("4,2,0,0");

        await TickMsAsync(750);
        pyramid.GetState().Should().Be(0, "closed for two half seconds");

        await TickMsAsync(250);
        pyramid.GetState().Should().Be(1);

        await TickMsAsync(1750);
        pyramid.GetState().Should().Be(1, "open for four half seconds");

        await TickMsAsync(250);
        pyramid.GetState().Should().Be(0);
    }

    [Theory]
    [InlineData("10,8,20,12")]
    [InlineData(null)]
    [InlineData("soon")]
    public async Task Habbo_s_pyramid_is_open_5_to_15_seconds_and_closed_4_to_10(
        string? customParams
    )
    {
        var pyramid = await AddPyramidAsync(customParams);
        var open = new List<int>();
        var closed = new List<int>();
        var state = pyramid.GetState();
        var lastedMs = 0;

        // The first time is cut short by where the count starts, so it is left out.
        for (var flips = 0; flips <= 80; )
        {
            await TickMsAsync(250);
            lastedMs += 250;

            if (pyramid.GetState() == state)
                continue;

            if (flips++ > 0)
                (state == 1 ? open : closed).Add(lastedMs);

            state = pyramid.GetState();
            lastedMs = 0;
        }

        open.Should().OnlyContain(ms => ms >= 5000 && ms <= 15000 && ms % 500 == 0);
        closed.Should().OnlyContain(ms => ms >= 4000 && ms <= 10000 && ms % 500 == 0);
        open.Distinct().Should().HaveCountGreaterThan(3, "the time is picked anew each time");
    }

    [Fact]
    public async Task A_pyramid_just_placed_is_open()
    {
        var pyramid = await AddPyramidAsync();

        await pyramid.OnPlaceAsync(Owner, Ct);

        (pyramid.GetState(), pyramid.CanWalk()).Should().Be((1, true));

        await TickMsAsync(PYRAMID_MS);
        pyramid.GetState().Should().Be(0, "and closes when its open time is up");
    }

    [Fact]
    public async Task The_pyramid_stays_open_under_someone_and_closes_as_they_step_off()
    {
        var pyramid = await AddPyramidAsync();

        await TickMsAsync(PYRAMID_MS);
        pyramid.GetState().Should().Be(1);

        var avatar = _room.Enter(1, 4, 4);
        await TickMsAsync(PYRAMID_MS * 10);

        pyramid.GetState().Should().Be(1, "someone stands in it, however long");

        await _room
            .Harness.Module<RoomAvatarModule>()
            .RelocateAvatarAsync(avatar, _room.Harness.Module<RoomMapModule>().ToIdx(4, 5), Ct);
        await TickMsAsync(250);

        pyramid.GetState().Should().Be(0, "its time was up long ago");

        await TickMsAsync(PYRAMID_MS);
        pyramid.GetState().Should().Be(1, "and it goes on from there");
    }

    [Fact]
    public async Task The_pyramid_closes_behind_someone_who_left_without_a_step()
    {
        var pyramid = await AddPyramidAsync();

        await TickMsAsync(PYRAMID_MS);
        var avatar = _room.Enter(1, 4, 4);
        await TickMsAsync(PYRAMID_MS * 2);

        // Gone from the map with no walk-off told to the furni, as on leaving the room.
        _room.Harness.Module<RoomMapModule>().RemoveAvatar(avatar, false);
        await TickMsAsync(500);

        pyramid.GetState().Should().Be(0);
    }

    [Fact]
    public async Task A_picked_up_pyramid_stops_changing()
    {
        var pyramid = await AddPyramidAsync();

        await pyramid.OnPickupAsync(Owner, Ct);
        await TickMsAsync(PYRAMID_MS * 2);

        pyramid.GetState().Should().Be(0);
    }

    [Fact]
    public async Task The_sphere_shows_the_game_running_held_and_over()
    {
        var sphere = AddSphere();
        var counter = AddCounter();

        sphere.GetState().Should().Be(0);

        await counter.OnUseAsync(Owner, 0, Ct);
        sphere.GetState().Should().Be(1, "a game runs");

        await counter.OnUseAsync(Owner, 0, Ct);
        Game.IsGamePaused.Should().BeTrue();
        sphere.GetState().Should().Be(3, "the counter holds the game");

        await counter.OnUseAsync(Owner, 0, Ct);
        sphere.GetState().Should().Be(2, "the game goes on, it does not start again");

        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnUseAsync(Owner, 2, Ct);
        sphere.GetState().Should().Be(0, "the game is over and nobody scored");

        // Each at once: no beat of the room's has passed.
        SphereUpdates().Should().Equal("1", "3", "2", "3", "0");

        await Game.StartGameAsync(Ct);
        sphere.GetState().Should().Be(1, "a new game starts the sphere anew");
    }

    [Fact]
    public async Task The_sphere_shows_who_leads_and_who_won()
    {
        var sphere = AddSphere();
        var counter = AddCounter();

        await counter.OnUseAsync(Owner, 0, Ct);
        await Game.SetScoreAsync(GameTeamType.Red, 5, Ct);
        sphere.GetState().Should().Be(10, "red leads");

        await Game.SetScoreAsync(GameTeamType.Blue, 5, Ct);
        sphere.GetState().Should().Be(10, "red had five points first");

        await Game.SetScoreAsync(GameTeamType.Blue, 10, Ct);
        sphere.GetState().Should().Be(12, "blue leads");

        await counter.OnUseAsync(Owner, 0, Ct);
        sphere.GetState().Should().Be(3);

        await counter.OnUseAsync(Owner, 0, Ct);
        sphere.GetState().Should().Be(12, "a held game goes on with its leader");

        await counter.ControlAsync(WiredClockControlType.Stop, Ct);
        sphere.GetState().Should().Be(22, "blue won, though the game was stopped");

        // As the room does for one just placed.
        await ((IRoomObjectLogic)sphere).OnAttachAsync(Ct);
        sphere.GetState().Should().Be(22, "one placed after the game shows who won it");

        await counter.ControlAsync(WiredClockControlType.Start, Ct);
        sphere.GetState().Should().Be(1, "a new game has no leader");
        SphereUpdates().Should().Equal("1", "10", "12", "3", "12", "22", "1");
    }

    [Fact]
    public async Task The_sphere_follows_a_game_no_counter_owns()
    {
        var sphere = AddSphere();

        await Game.StartGameAsync(Ct);
        sphere.GetState().Should().Be(1);

        await Game.EndGameAsync(Ct);
        sphere.GetState().Should().Be(0);
    }

    [Theory]
    [InlineData("bb_pyramid", FurnitureBattleBanzaiPyramidLogic.LOGIC_NAME)]
    [InlineData("bb_apparatus", FurnitureBattleBanzaiSphereLogic.LOGIC_NAME)]
    [InlineData("bb_apparatus_rc1", FurnitureBattleBanzaiSphereLogic.LOGIC_NAME)]
    [InlineData("nft_bb_apparatus_rc1", FurnitureBattleBanzaiSphereLogic.LOGIC_NAME)]
    [InlineData("bb_knj1", null)]
    public void The_classname_names_the_logic(string className, string? logic) =>
        StockFurnitureLogics.LogicOf(className).Should().Be(logic);

    private async Task<FurnitureBattleBanzaiPyramidLogic> AddPyramidAsync(
        string? customParams = PYRAMID_PARAMS
    )
    {
        var item = _room.AddFloorItem(
            PYRAMID,
            4,
            4,
            FurnitureBattleBanzaiPyramidLogic.LOGIC_NAME,
            className: "bb_pyramid",
            customParams: customParams,
            createLogic: (s, c) => new FurnitureBattleBanzaiPyramidLogic(s, c)
        );
        var pyramid = (FurnitureBattleBanzaiPyramidLogic)item.Logic;

        // As the room does for a furni it loads or one just placed.
        await ((IRoomObjectLogic)pyramid).OnAttachAsync(Ct);

        return pyramid;
    }

    private FurnitureBattleBanzaiSphereLogic AddSphere() =>
        (FurnitureBattleBanzaiSphereLogic)
            _room
                .AddFloorItem(
                    SPHERE,
                    6,
                    6,
                    FurnitureBattleBanzaiSphereLogic.LOGIC_NAME,
                    className: "bb_apparatus",
                    totalStates: 4,
                    createLogic: (s, c) => new FurnitureBattleBanzaiSphereLogic(s, c)
                )
                .Logic;

    private FurnitureGameTimerLogic AddCounter()
    {
        var timer = (FurnitureGameTimerLogic)
            _room
                .AddFloorItem(
                    COUNTER,
                    8,
                    2,
                    FurnitureGameTimerLogic.LOGIC_NAME,
                    className: "bb_counter",
                    createLogic: (s, c) => new FurnitureGameTimerLogic(s, c)
                )
                .Logic;

        timer.AdjustAsync(WiredOperatorType.Set, 60, Ct).GetAwaiter().GetResult();

        return timer;
    }

    /// <summary>The states the room was sent for the sphere, in order.</summary>
    private List<string> SphereUpdates() =>
        [
            .. _room
                .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
                .Where(x => (int)x.ObjectId == SPHERE)
                .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data),
        ];

    /// <summary>The room's time goes on, its timers run every 250 ms as it does.</summary>
    private async Task TickMsAsync(int ms)
    {
        var timers = _room.Harness.Module<RoomTimerSystem>();

        for (var i = 0; i < ms / 250; i++)
        {
            _room.Clock.AdvanceMs(250);
            await timers.ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
        }
    }
}
