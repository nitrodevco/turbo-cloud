using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Migrations;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The kinds of counter and the furni of each: the ones that count down and run the room's game
/// (<c>bb_counter</c>, <c>es_counter</c>, <c>fball_counter</c>,
/// <c>fball_c26_standlesscounter</c>), the ones that count up and run it
/// (<c>wf_game_upcounter1</c> and <c>2</c>, <c>fball_c26_counterup</c>,
/// <c>fball_c26_standlesscounterup</c>), and the one that counts up and runs no game
/// (<c>wf_upcounter1</c>), and the hourglass (<c>wf_upcounter2</c>), which counts as that one
/// does and shows no time. There is one logic a kind (before, eight classes and a
/// list of classnames in the room code), and a counter that counts down takes its times from its
/// definition's custom params (before, they were written in the server).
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
    [InlineData("fball_c26_counterup", FurnitureGameCounterLogic.LOGIC_NAME)]
    [InlineData("fball_c26_standlesscounterup", FurnitureGameCounterLogic.LOGIC_NAME)]
    [InlineData("wf_game_upcounter1", FurnitureGameCounterLogic.LOGIC_NAME)]
    [InlineData("wf_game_upcounter2", FurnitureGameCounterLogic.LOGIC_NAME)]
    [InlineData("wf_upcounter1", FurnitureCounterClockLogic.LOGIC_NAME)]
    [InlineData("wf_upcounter2", FurnitureHourglassCounterLogic.LOGIC_NAME)]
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
        var counter = Add(className, (s, c) => new FurnitureGameCounterLogic(s, c));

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

    [Theory]
    [InlineData("30,60,120,180,300,600", new[] { 60, 120, 180, 300, 600, 30 })]
    [InlineData("15, 45", new[] { 45, 15, 45 })]
    [InlineData("90,x,,-5,20", new[] { 20, 90, 20 })]
    public async Task A_reset_goes_through_the_times_its_definition_lists(
        string customParams,
        int[] shown
    )
    {
        var counter = Add("bb_counter", (s, c) => new FurnitureGameTimerLogic(s, c), customParams);
        var first = customParams
            .Split(',')
            .Select(x => x.Trim())
            .First(x => int.TryParse(x, out _));
        await counter.SetStateAsync(int.Parse(first));

        List<int> states = [];
        foreach (var _ in shown)
        {
            await counter.OnUseAsync(Owner, 2, Ct);
            states.Add(counter.GetState());
        }

        states.Should().Equal(shown);
    }

    [Fact]
    public async Task A_timer_whose_definition_lists_no_times_has_the_default_one()
    {
        var counter = Add("bb_counter", (s, c) => new FurnitureGameTimerLogic(s, c));

        await counter.OnUseAsync(Owner, 2, Ct);
        await counter.OnUseAsync(Owner, 2, Ct);

        counter.GetState().Should().Be(new RoomConfig().GameDefaultDurationSeconds);
    }

    // Up: a definition on the default logic, on the one it had, or on its own gets its kind's;
    // one staff put on something else is left. A timer with no times gets Sulake's.
    [Fact]
    public void The_migration_gives_each_counter_its_kinds_logic_and_a_timer_its_times()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT, custom_params TEXT);"
                + "INSERT INTO furniture_definitions VALUES "
                + "('wf_upcounter1', 'wf_upcounter1', NULL), ('wf_upcounter2', 'default_floor', NULL), "
                + "('wf_game_upcounter1', 'wf_game_upcounter1', NULL), "
                + "('wf_game_upcounter2', 'dice', NULL), "
                + "('fball_c26_counterup', 'game_upcounter', NULL), "
                + "('fball_c26_standlesscounterup', 'default_floor', NULL), "
                + "('bb_counter', 'default_floor', NULL), ('es_counter', 'game_timer', ''), "
                + "('fball_counter', 'default_floor', '10,20'), "
                + "('fball_c26_standlesscounter', 'default_floor', NULL), "
                + "('bbXcounter', 'default_floor', NULL), ('shop_counter', 'default_floor', NULL);"
        );

        DataMigrations.Run(connection, new ConsolidateCounterLogics(), up: true);

        Rows(connection)
            .Should()
            .Equal(
                "bbXcounter=default_floor|",
                "bb_counter=game_timer|30,60,120,180,300,600",
                "es_counter=game_timer|30,60,120,180,300,600",
                "fball_c26_counterup=game_up_counter|",
                "fball_c26_standlesscounter=game_timer|30,60,120,180,300,600",
                "fball_c26_standlesscounterup=game_up_counter|",
                "fball_counter=game_timer|10,20",
                "shop_counter=default_floor|",
                "wf_game_upcounter1=game_up_counter|",
                "wf_game_upcounter2=dice|",
                "wf_upcounter1=up_counter|",
                "wf_upcounter2=up_counter|"
            );

        DataMigrations.Run(connection, new ConsolidateCounterLogics(), up: false);

        Rows(connection)
            .Should()
            .Contain([
                "wf_upcounter1=wf_upcounter1|",
                "wf_game_upcounter1=wf_game_upcounter1|",
                "fball_c26_counterup=game_upcounter|",
                "bb_counter=default_floor|30,60,120,180,300,600",
                "wf_game_upcounter2=dice|",
            ]);
    }

    // Up: the hourglass leaves the Small Wired Counter's logic; one staff put on something else
    // is left as it is. Down puts it back.
    [Fact]
    public void The_migration_gives_the_hourglass_its_own_logic()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT, custom_params TEXT);"
                + "INSERT INTO furniture_definitions VALUES "
                + "('wf_upcounter1', 'up_counter', NULL), ('wf_upcounter2', 'up_counter', NULL), "
                + "('wf_upcounter2*1', 'default_floor', NULL), ('wf_upcounter2*2', 'dice', NULL), "
                + "('wfXupcounter2', 'up_counter', NULL);"
        );

        DataMigrations.Run(connection, new MapHourglassCounterLogic(), up: true);

        Rows(connection)
            .Should()
            .Equal(
                "wfXupcounter2=up_counter|",
                "wf_upcounter1=up_counter|",
                "wf_upcounter2=hourglass_counter|",
                "wf_upcounter2*1=hourglass_counter|",
                "wf_upcounter2*2=dice|"
            );

        DataMigrations.Run(connection, new MapHourglassCounterLogic(), up: false);

        Rows(connection)
            .Should()
            .Contain(["wf_upcounter2=up_counter|", "wf_upcounter2*1=up_counter|"]);
    }

    /// <summary>
    /// The Hourglass Counter's state is where its clock is, not its time: 1 while it runs, 2
    /// held or stopped, 0 at rest; a click starts it or runs it on, and a click while it runs
    /// puts it back to rest at 0 (official client capture 2026-12-13). It ran as a Small Wired
    /// Counter, whose state is the seconds counted and whose click holds.
    /// </summary>
    [Fact]
    public async Task The_hourglass_shows_where_its_clock_is_and_a_click_while_it_runs_puts_it_to_rest()
    {
        var hourglass = Add("wf_upcounter2", (s, c) => new FurnitureHourglassCounterLogic(s, c));

        await hourglass.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(4);

        (hourglass.GetState(), hourglass.HalfSeconds >= 6).Should().Be((1, true), "it runs");

        await hourglass.ControlAsync(WiredClockControlType.Pause, Ct);
        var held = hourglass.HalfSeconds;
        hourglass.GetState().Should().Be(2, "held");

        await hourglass.OnUseAsync(Owner, 0, Ct);
        (hourglass.GetState(), hourglass.HalfSeconds).Should().Be((1, held), "it runs on");

        await hourglass.ControlAsync(WiredClockControlType.Stop, Ct);
        hourglass.GetState().Should().Be(2, "stopped");

        await hourglass.OnUseAsync(Owner, 2, Ct);
        (hourglass.GetState(), hourglass.HalfSeconds).Should().Be((1, held), "it runs on");

        await hourglass.OnUseAsync(Owner, 0, Ct);
        (hourglass.GetState(), hourglass.HalfSeconds).Should().Be((0, 0), "back to rest");

        await hourglass.ControlAsync(WiredClockControlType.Start, Ct);
        await hourglass.ControlAsync(WiredClockControlType.Reset, Ct);
        hourglass.GetState().Should().Be(0);
    }

    private static List<string> Rows(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic || '|' || COALESCE(custom_params, '') "
                + "FROM furniture_definitions ORDER BY name;"
        );

    [Fact]
    public async Task The_small_wired_counter_counts_up_and_runs_no_game()
    {
        var counter = Add("wf_upcounter1", (s, c) => new FurnitureCounterClockLogic(s, c));

        counter.IsGameAware.Should().BeFalse();

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(3);

        counter.GetState().Should().BeInRange(2, 3);
        Game.IsGameRunning.Should().BeFalse();
    }

    private T Add<T>(
        string className,
        Func<IStuffDataFactory, IRoomFloorItemContext, T> create,
        string? customParams = null
    )
        where T : IRoomObjectLogic =>
        (T)
            _room
                .AddFloorItem(
                    COUNTER,
                    8,
                    2,
                    className,
                    customParams: customParams,
                    className: className,
                    createLogic: (s, c) => create(s, c)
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
