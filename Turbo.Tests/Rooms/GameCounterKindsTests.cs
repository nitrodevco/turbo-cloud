using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Counters;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The kinds of counter and the furni of each: the ones that count down and run the room's game
/// (<c>bb_counter</c>, <c>es_counter</c>, <c>fball_counter</c>,
/// <c>fball_c26_standlesscounter</c>), the ones that count up and run it
/// (<c>wf_game_upcounter1</c> and <c>2</c>, <c>fball_c26_counterup</c>,
/// <c>fball_c26_standlesscounterup</c>), and the one that counts up and runs no game
/// (<c>wf_upcounter1</c>). The three <c>fball_c26</c> ones were plain furniture before.
/// </summary>
public sealed class GameCounterKindsTests
{
    private const int COUNTER = 50;

    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureGameTimerLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private readonly WiredRoom _room = new(10, 10);

    private RoomGameSystem Game => _room.Harness.Module<RoomGameSystem>();

    [Theory]
    [InlineData("bb_counter", FurnitureGameTimerLogic.LOGIC_NAME)]
    [InlineData("es_counter", FurnitureGameTimerLogic.LOGIC_NAME)]
    [InlineData("fball_counter", FurnitureGameTimerLogic.LOGIC_NAME)]
    [InlineData("fball_c26_standlesscounter", FurnitureGameTimerLogic.LOGIC_NAME)]
    [InlineData("fball_c26_counterup", FurnitureGameUpCounterLogic.LOGIC_NAME)]
    [InlineData("fball_c26_standlesscounterup", FurnitureGameUpCounterLogic.LOGIC_NAME)]
    [InlineData("wf_game_upcounter1", "wf_game_upcounter1")]
    [InlineData("wf_game_upcounter2", "wf_game_upcounter2")]
    [InlineData("wf_upcounter1", "wf_upcounter1")]
    [InlineData("hockey_score", FurnitureHockeyScoreLogic.LOGIC_NAME)]
    public void A_counter_of_plain_furniture_runs_the_logic_of_its_class(
        string className,
        string logic
    )
    {
        var definition = _room.AddFloorItem(COUNTER, 5, 5, className: className).Definition;

        RoomObjectLogics
            .Resolve(
                DefaultFurnitureLogic.FLOOR,
                definition,
                REGISTERED.Contains,
                new Dictionary<string, string>()
            )
            .Should()
            .Be(logic);
    }

    [Theory]
    [InlineData("fball_c26_standlesscounter")]
    [InlineData("bb_counter")]
    public async Task A_counter_that_counts_down_runs_holds_and_ends_the_game(string className)
    {
        var counter = Add(className, (s, c) => new FurnitureGameTimerLogic(s, c));
        await counter.AdjustAsync(WiredOperatorType.Set, 60, Ct);

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(2);

        (counter.GetState(), Game.IsGameInPlay).Should().Be((28, true), "it counts down");

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(2);

        (counter.GetState(), Game.IsGameRunning, Game.IsGamePaused)
            .Should()
            .Be((28, true, true), "held, and the game with it");

        await counter.OnUseAsync(Owner, 0, Ct);
        Game.IsGameInPlay.Should().BeTrue("it goes on");

        await counter.OnUseAsync(Owner, 2, Ct);
        Game.IsGameRunning.Should().BeFalse("its reset ends the game");
    }

    [Theory]
    [InlineData("fball_c26_counterup")]
    [InlineData("fball_c26_standlesscounterup")]
    public async Task A_counter_that_counts_up_runs_holds_and_ends_the_game(string className)
    {
        var counter = Add(className, (s, c) => new FurnitureGameUpCounterLogic(s, c));

        counter.IsGameAware.Should().BeTrue();

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(3);

        counter.GetState().Should().BeInRange(2, 3, "it counts up");
        Game.IsGameInPlay.Should().BeTrue("it started the game");

        var held = counter.GetState();

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(2);

        (counter.GetState(), Game.IsGameRunning, Game.IsGamePaused)
            .Should()
            .Be((held, true, true), "held, and the game with it");

        await counter.OnUseAsync(Owner, 0, Ct);
        Game.IsGameInPlay.Should().BeTrue("it goes on");

        await counter.OnUseAsync(Owner, 2, Ct);

        (counter.GetState(), Game.IsGameRunning).Should().Be((0, false), "its reset ends the game");
    }

    [Fact]
    public async Task The_small_wired_counter_counts_up_and_runs_no_game()
    {
        var counter = Add("wf_upcounter1", (s, c) => new FurnitureCounterClock1Logic(s, c));

        counter.IsGameAware.Should().BeFalse();

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(3);

        counter.GetState().Should().BeInRange(2, 3);
        Game.IsGameRunning.Should().BeFalse();
    }

    private T Add<T>(string className, Func<IStuffDataFactory, IRoomFloorItemContext, T> create)
        where T : IRoomObjectLogic =>
        (T)
            _room
                .AddFloorItem(COUNTER, 8, 2, className, className: className, createLogic: (s, c) =>
                    create(s, c)
                )
                .Logic;

    /// <summary>The room's time goes on, its timers run every 250 ms as it does.</summary>
    private async Task TickSecondsAsync(int seconds)
    {
        var timers = _room.Harness.Module<RoomTimerSystem>();

        for (var i = 0; i < seconds * 4; i++)
        {
            _room.Clock.AdvanceMs(250);
            await timers.ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
        }
    }
}
