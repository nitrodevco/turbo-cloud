using FluentAssertions;
using Microsoft.Extensions.Options;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The pressure, ring and arrow plates: down (state 1) while a user, pet or bot stands on one, up
/// (0) again once nobody does. They were plain furniture, which nobody could press.
/// </summary>
public sealed class PressurePlateTests
{
    private const int PLATE = 90;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);
    private readonly RoomWalks _walks;

    public PressurePlateTests() => _walks = new(_room);

    [Theory]
    [InlineData("wf_pressureplate")]
    [InlineData("wf_ringplate")]
    [InlineData("wf_arrowplate")]
    [InlineData("wf_arrowplate_8dir")]
    public void Each_plate_gets_it_by_its_name_and_nobody_uses_it(string name)
    {
        var logic = NewDefinitions.LogicOf(name);
        var item = _room.AddFloorItem(40, 1, 1, logic, className: name);

        logic.Should().Be(FurniturePressurePlateLogic.LOGIC_NAME);
        _room
            .Harness.LogicProvider.CreateLogicInstance(
                item.Definition.LogicName,
                new RoomFloorItemContext(_room.Harness.Room, item)
            )
            .Should()
            .BeOfType<FurniturePressurePlateLogic>()
            .Which.GetUsagePolicy()
            .Should()
            .Be(FurnitureUsageType.Nobody);
    }

    [Fact]
    public async Task It_goes_down_under_a_player_and_up_behind_them()
    {
        AddPlate();
        var avatar = _room.Enter(1, 6, 5);

        await _walks.WalkAsync(avatar, 5, 5, ticks: 5);
        StatesShown().Should().Equal(["1"], "they still stand on it");

        await _walks.WalkAsync(avatar, 4, 5);
        StatesShown().Should().Equal("1", "0");
    }

    [Fact]
    public async Task It_stays_down_until_the_last_player_is_off_it()
    {
        AddPlate(width: 2);
        var first = _room.Enter(1, 5, 4);
        var second = _room.Enter(2, 6, 4);

        await _walks.WalkAsync(first, 5, 5, ticks: 3);
        await _walks.WalkAsync(second, 6, 5, ticks: 3);
        await _walks.WalkAsync(first, 5, 4, ticks: 3);
        StatesShown().Should().Equal("1");

        await _walks.WalkAsync(second, 6, 4, ticks: 3);
        StatesShown().Should().Equal("1", "0");
    }

    [Fact]
    public async Task Pets_and_bots_press_it_as_users_do()
    {
        AddPlate();

        (await _walks.WalkAsync(_walks.AddPet(6, 5), 4, 5)).Should().Contain([(5, 5), (4, 5)]);
        StatesShown().Should().Equal("1", "0");

        (await _walks.WalkAsync(_walks.AddBot(5, 6), 5, 4)).Should().Contain([(5, 5), (5, 4)]);
        StatesShown().Should().Equal("1", "0", "1", "0");
    }

    // The room puts a pet down on its tile without a step: one it loads and one placed by hand.
    [Fact]
    public async Task It_is_down_under_a_pet_that_stood_on_it_as_the_room_loaded()
    {
        AddPlate();
        _room.Harness.Room.UseAvatarProvider(
            new RoomAvatarProvider(Options.Create(new BotConfig()))
        );
        _room.Harness.Fakes.Handlers["LoadPetsByRoomIdAsync"] = _ =>
            Task.FromResult<IReadOnlyList<PetSnapshot>>([RoomWalks.PetAt(5, 5)]);

        await _room.Harness.Module<RoomPetModule>().EnsurePetsLoadedAsync(Ct);
        await TickAsync();

        StatesShown().Should().Equal("1");
    }

    // Leaving the room from it (a disconnect, a kick) is no step off it.
    [Fact]
    public async Task It_goes_up_when_the_player_on_it_leaves_the_room()
    {
        AddPlate();
        var avatar = _room.Enter(1, 6, 5);
        await _walks.WalkAsync(avatar, 5, 5, ticks: 3);

        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(
            _room.ContextFor(avatar),
            avatar.PlayerId,
            Ct
        );
        await _walks.PassTimeAsync(TimeSpan.FromSeconds(1));

        StatesShown().Should().Equal("1", "0");
    }

    [Fact]
    public async Task Moved_under_a_player_it_goes_down_and_moved_away_it_goes_up()
    {
        var plate = AddPlate();
        _room.Enter(1, 3, 3);

        await MoveAsync(plate, 3, 3);
        StatesShown().Should().Equal("1");

        await MoveAsync(plate, 7, 7);
        StatesShown().Should().Equal("1", "0");
    }

    // Wired lights a plate someone stands on or turns it off, and it stays as wired left it until
    // the next step on or off it.
    [Fact]
    public async Task Wired_may_set_it_and_is_not_overruled_while_nobody_steps()
    {
        var plate = AddPlate();
        var avatar = _room.Enter(1, 6, 5);
        await _walks.WalkAsync(avatar, 5, 5, ticks: 3);

        plate.Logic.CanChangeState().Should().BeTrue();
        await plate.Logic.SetStateAsync(0);
        _room.Map.ComputeTile(5, 5);
        await TickAsync();

        StatesShown().Should().Equal("1", "0");
    }

    // Furni State Is Changed (wf_trg_stuff_state) fires from this event.
    [Fact]
    public async Task Pressing_and_releasing_it_is_a_state_change_wired_hears()
    {
        AddPlate();
        var heard = new PlateStates(_room);
        using var registration = _room.Harness.EventListeners.Register([heard]);
        var avatar = _room.Enter(1, 6, 5);

        await _walks.WalkAsync(avatar, 4, 5);

        heard.States.Should().Equal(1, 0);
    }

    // Who stands on it is the room's to say, so a state stored before is not shown again.
    [Fact]
    public async Task Its_state_is_not_stored_and_it_loads_up()
    {
        var plate = AddPlate("""{"stuff":{"Data":"1"}}""");

        await plate.Logic.OnAttachAsync(Ct);

        plate.Logic.GetState().Should().Be(0);

        var stored = plate.ExtraData.GetJsonString();
        var avatar = _room.Enter(1, 6, 5);
        await _walks.WalkAsync(avatar, 5, 5, ticks: 3);

        plate.Logic.GetState().Should().Be(1);
        plate.ExtraData.GetJsonString().Should().Be(stored);
    }

    /// <summary>Some of the room's ticks go by, in which somebody walks far from the plate.</summary>
    private Task TickAsync() => _walks.WalkAsync(_room.Enter(9, 9, 9), 9, 7, ticks: 5);

    private sealed class PlateStates(WiredRoom room) : IRoomEventListener
    {
        public List<int> States { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            if (evt is RoomItemStateChangedEvent changed && changed.ObjectId == PLATE)
                States.Add(room.FloorItem(PLATE).Logic.GetState());

            return Task.CompletedTask;
        }
    }

    private Task MoveAsync(IRoomFloorItem plate, int x, int y) =>
        _room
            .Harness.Module<RoomFurniModule>()
            .MoveFloorItemAsync(
                ActionContext.CreateForSystem(1),
                plate,
                _room.Map.ToIdx(x, y),
                null,
                null,
                announce: true,
                Ct
            );

    private IRoomFloorItem AddPlate(string? extraData = null, int width = 1) =>
        _room.AddFloorItem(
            PLATE,
            5,
            5,
            FurniturePressurePlateLogic.LOGIC_NAME,
            createLogic: (stuff, ctx) => new FurniturePressurePlateLogic(stuff, ctx),
            width: width,
            extraData: extraData
        );

    private IEnumerable<string> StatesShown() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == PLATE)
            .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data);
}
