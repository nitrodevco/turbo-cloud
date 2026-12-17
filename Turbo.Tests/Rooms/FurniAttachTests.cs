using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A furni is in the room all the way or not at all. One whose logic threw as the room loaded
/// stayed half in it: the load stopped there, and every later one stopped at the first furni the
/// load before had added, so nobody could enter until the room unloaded.
/// </summary>
public sealed class FurniAttachTests
{
    private const int FIRST = 1;
    private const int FAILING = 2;
    private const int OFF_MAP = 3;
    private const int LAST = 4;
    private const string LOGIC = "test_attach";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private readonly WiredRoom _room = new(8, 8);
    private readonly CapturingLogger<IRoomGrain> _log = new();

    public FurniAttachTests() => _room.Harness.Room.UseLogger(_log);

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    [Fact]
    public async Task A_furni_that_fails_to_load_is_left_out_and_the_room_loads_without_it()
    {
        UseLogic(_ => throw new InvalidOperationException("no logic for you"));
        _room.ReadsFurni(() =>
            [
                WiredRoom.NewFloorItem(FIRST, 1, 1),
                WiredRoom.NewFloorItem(FAILING, 2, 2, LOGIC),
                WiredRoom.NewFloorItem(OFF_MAP, 50, 50),
                WiredRoom.NewFloorItem(LAST, 3, 3),
            ]
        );

        await Furni.EnsureFurniLoadedAsync(Ct);

        ItemIds().Should().Equal(FIRST, LAST);
        HeightAt(2, 2).Should().Be(Altitude.Zero);
        HeightAt(3, 3).Should().NotBe(Altitude.Zero);
        _log.AtLeast(LogLevel.Error)
            .Select(x => x.Message)
            .Should()
            .SatisfyRespectively(
                failing => failing.Should().Contain($"Item {FAILING} ").And.Contain(LOGIC),
                offMap => offMap.Should().Contain($"Item {OFF_MAP} ")
            );

        // Entered again: it is loaded, and nothing is read or added twice.
        await Furni.EnsureFurniLoadedAsync(Ct);

        ItemIds().Should().Equal(FIRST, LAST);
    }

    [Fact]
    public async Task A_load_that_is_cut_short_is_taken_up_where_it_stopped()
    {
        using var gaveUp = new CancellationTokenSource();
        UseLogic(ct =>
        {
            gaveUp.Cancel();
            ct.ThrowIfCancellationRequested();
        });
        _room.ReadsFurni(() =>
            [
                WiredRoom.NewFloorItem(FIRST, 1, 1),
                WiredRoom.NewFloorItem(FAILING, 2, 2, LOGIC),
                WiredRoom.NewFloorItem(LAST, 3, 3),
            ]
        );

        var cutShort = () => Furni.EnsureFurniLoadedAsync(gaveUp.Token);

        await cutShort.Should().ThrowAsync<OperationCanceledException>();
        ItemIds().Should().Equal(FIRST);
        var first = _room.FloorItem(FIRST);

        await Furni.EnsureFurniLoadedAsync(Ct);

        ItemIds().Should().Equal(FIRST, FAILING, LAST);
        _room.FloorItem(FIRST).Should().BeSameAs(first);
        HeightAt(1, 1).Should().NotBe(Altitude.Zero);
        HeightAt(2, 2).Should().NotBe(Altitude.Zero);
        _log.AtLeast(LogLevel.Error).Should().BeEmpty();
    }

    [Fact]
    public async Task A_furni_that_fails_as_it_is_placed_is_gone_from_the_room_and_can_be_placed_again()
    {
        var fails = true;
        UseLogic(_ =>
        {
            if (fails)
                throw new InvalidOperationException("not yet");
        });
        var heard = new Listener(Furni);
        using var listening = _room.Harness.EventListeners.Register([heard]);
        var item = WiredRoom.NewFloorItem(FAILING, 0, 0, LOGIC);
        var place = () =>
            Furni.PlaceFloorItemAsync(Owner, item, 2, 2, Rotation.North, CancellationToken.None);

        await place.Should().ThrowAsync<InvalidOperationException>();

        ItemIds().Should().BeEmpty();
        HeightAt(2, 2).Should().Be(Altitude.Zero);
        heard
            .Events.Should()
            .Equal([nameof(RoomItemAttatchedEvent), nameof(RoomItemDetachedEvent)]);
        _room
            .Harness.Room.TimerSystem.IsPending(FAILING)
            .Should()
            .BeFalse("what its logic scheduled went with it");

        fails = false;

        (await place()).Should().BeTrue();
        ItemIds().Should().Equal(FAILING);
        HeightAt(2, 2).Should().NotBe(Altitude.Zero);
    }

    [Fact]
    public async Task The_room_knows_its_furni_by_what_their_logic_is()
    {
        UseLogic(_ => { });
        Furni.LogicsOf<ITestCapability>().Should().BeEmpty("the room is empty");

        foreach (var (id, logic) in new[] { (FIRST, LOGIC), (2, "gate"), (LAST, LOGIC) })
            (
                await Furni.PlaceFloorItemAsync(
                    Owner,
                    WiredRoom.NewFloorItem(id, 0, 0, logic),
                    id,
                    id,
                    Rotation.North,
                    Ct
                )
            )
                .Should()
                .BeTrue();

        Furni
            .LogicsOf<ITestCapability>()
            .Cast<object>()
            .Should()
            .Equal(_room.FloorItem(FIRST).Logic, _room.FloorItem(LAST).Logic);
        Furni.LogicsOf<FurnitureGateLogic>().Should().ContainSingle();
        Furni.LogicsOf<FurnitureFloorLogic>().Should().HaveCount(3, "each is one");

        var heard = new Listener(Furni);
        using var listening = _room.Harness.EventListeners.Register([heard]);

        // Each is taken away while the room's answer is walked.
        foreach (var capability in Furni.LogicsOf<ITestCapability>())
            (await _room.Harness.Room.RemoveItemByIdAsync(Owner, capability.Id, true, Ct))
                .Should()
                .BeTrue();

        heard.CapableAtDetach.Should().Equal([2, 1], "one leaving is here while it detaches");
        Furni.LogicsOf<ITestCapability>().Should().BeEmpty();
        Furni.LogicsOf<FurnitureGateLogic>().Should().ContainSingle();
    }

    /// <summary>
    /// The room's dictionary gives a new furni the place of one that left, so what "the first
    /// roller" was depended on when the room was first asked for its rollers.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Furni_are_found_in_the_order_they_came_into_the_room(bool askedBefore)
    {
        _room.AddFloorItem(5, 1, 1, "gate", createLogic: Gate);
        _room.AddFloorItem(4, 2, 2, "gate", createLogic: Gate);
        _room.AddFloorItem(3, 3, 3, "gate", createLogic: Gate);

        if (askedBefore)
            Furni.LogicsOf<FurnitureGateLogic>().Should().HaveCount(3);

        (await _room.Harness.Room.RemoveItemByIdAsync(Owner, 4, true, Ct)).Should().BeTrue();
        _room.AddFloorItem(2, 2, 2, "gate", createLogic: Gate);

        Furni
            .LogicsOf<FurnitureGateLogic>()
            .Select(x => x.Context.ObjectId.Value)
            .Should()
            .Equal(5, 3, 2);

        static FurnitureGateLogic Gate(IStuffDataFactory stuffData, IRoomFloorItemContext ctx) =>
            new(stuffData, ctx);
    }

    private int[] ItemIds() => [.. Furni.Items.Select(x => x.ObjectId.Value)];

    private Altitude HeightAt(int x, int y) => _room.Map.GetTileHeight(_room.Map.ToIdx(x, y));

    /// <summary>Registers <see cref="LOGIC"/>, which runs this once it has told the room it came.</summary>
    private void UseLogic(Action<CancellationToken> onAttach) =>
        _room.Harness.LogicProvider.RegisterLogic(
            LOGIC,
            _room.Harness.Services,
            typeof(IRoomFloorItemContext),
            (sp, ctx) =>
                new TestLogic(
                    sp.GetRequiredService<IStuffDataFactory>(),
                    (IRoomFloorItemContext)ctx,
                    onAttach
                )
        );

    /// <summary>Something a furni can do, whatever class its logic is.</summary>
    private interface ITestCapability
    {
        int Id { get; }
    }

    private sealed class TestLogic(
        IStuffDataFactory stuffData,
        IRoomFloorItemContext ctx,
        Action<CancellationToken> onAttach
    ) : FurnitureFloorLogic(stuffData, ctx), ITestCapability
    {
        public int Id => _ctx.ObjectId.Value;

        public override async Task OnAttachAsync(CancellationToken ct)
        {
            await base.OnAttachAsync(ct);

            TimerSystem.Schedule(_ctx.ObjectId, 1000, _ => Task.CompletedTask);
            onAttach(ct);
        }
    }

    /// <summary>What the room tells of its furni, and how many it still has as one detaches.</summary>
    private sealed class Listener(RoomFurniModule furni) : IRoomEventListener
    {
        public List<string> Events { get; } = [];
        public List<int> CapableAtDetach { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            if (evt is RoomItemAttatchedEvent or RoomItemDetachedEvent)
                Events.Add(evt.GetType().Name);

            if (evt is RoomItemDetachedEvent)
                CapableAtDetach.Add(furni.LogicsOf<ITestCapability>().Length);

            return Task.CompletedTask;
        }
    }
}
