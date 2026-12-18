using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The furni that float (<c>bw_boat</c>, <c>bw_chair</c>, the gondolas and lilies; custom params
/// <c>1,&lt;sink&gt;</c>): afloat, state 1, while every tile under them holds water, and lower by
/// their sink. They were plain furniture: a boat put in the pool stood on it in state 0, as on
/// dry ground, and any rights holder could switch it to its ripples anywhere. Only a few of the
/// water furni Habbo draws as water were water areas, so a Thai boat had no water to float on.
/// </summary>
public sealed class FloatingFurniTests
{
    private const int WATER = 10;
    private const int CHAIR = 20;
    private const int BLOCK = 30;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private readonly WiredRoom _room = new(10, 10);

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    // Stack height and custom params as Habbo's furnidata has them; afloat, the beach line's art is
    // drawn lower by the sink (bw_boat 10 of the 32 pixels a tile's height is drawn in).
    [Theory]
    [InlineData("bw_chair", 100, "1,-0.3", 70)]
    [InlineData("bw_boat", 80, "1,-0.3", 50)]
    [InlineData("bw_sboard", 60, "1,-0.1", 50)]
    [InlineData("thai_c21_boat1", 80, "1, -0.1", 70)]
    [InlineData("js_jetski", 100, "1,0", 100)]
    [InlineData("val13_gond_post", 0, "1,-0.3", 0)]
    public async Task Placed_on_water_it_floats_lower_by_its_sink(
        string name,
        int stackHeight,
        string customParams,
        int height
    )
    {
        await PlaceAsync(Water(WATER), 2, 2);
        var chair = await PlaceAsync(Floating(CHAIR, name, stackHeight, customParams), 3, 3);

        chair.Logic.Should().BeOfType<FurnitureFloatingLogic>();
        chair.Logic.GetState().Should().Be(1);
        HeightOf(chair.GetStackHeight()).Should().Be(height);
        HeightOf(_room.Map.GetTileHeight(_room.Map.ToIdx(3, 3))).Should().Be(height);
        _room
            .Harness.Fakes.SentToRoom<ObjectAddMessageComposer>()
            .Where(x => x.FloorItem.ObjectId == CHAIR)
            .Select(x => ((LegacyStuffSnapshot)x.FloorItem.StuffData).Data)
            .Should()
            .Equal(["1"], "the room is shown it afloat as it comes");
        StatesShown().Should().BeEmpty();
    }

    [Fact]
    public async Task On_dry_ground_or_partly_on_water_it_stays_aground()
    {
        await PlaceAsync(Water(WATER), 2, 2);

        var sofa = await PlaceAsync(Floating(CHAIR, "bw_sofa", 100, "1,-0.3", width: 2), 3, 2);
        var chair = await PlaceAsync(Floating(CHAIR + 1, "bw_chair", 100, "1,-0.3"), 7, 7);

        sofa.Logic.GetState().Should().Be(0, "one of its tiles is dry");
        HeightOf(sofa.GetStackHeight()).Should().Be(100);
        chair.Logic.GetState().Should().Be(0);
    }

    [Fact]
    public async Task Lifted_off_the_water_it_does_not_float()
    {
        await PlaceAsync(Water(WATER), 2, 2);
        await PlaceAsync(WiredRoom.NewFloorItem(BLOCK, 0, 0), 2, 2);

        var chair = await PlaceAsync(Floating(CHAIR, "bw_chair", 100, "1,-0.3"), 2, 2);

        HeightOf(chair.Z).Should().Be(100);
        chair.Logic.GetState().Should().Be(0);
    }

    [Fact]
    public async Task Moved_onto_water_it_floats_and_moved_off_it_comes_aground()
    {
        await PlaceAsync(Water(WATER), 2, 2);
        var chair = await PlaceAsync(Floating(CHAIR, "bw_chair", 100, "1,-0.3"), 7, 7);

        await MoveAsync(chair, 2, 3);

        chair.Logic.GetState().Should().Be(1);
        HeightOf(_room.Map.GetTileHeight(_room.Map.ToIdx(2, 3))).Should().Be(70);
        _room
            .Harness.Fakes.SentToRoom<ObjectUpdateMessageComposer>()
            .Should()
            .Contain(x => x.FloorItem.ObjectId == CHAIR && HeightOf(x.FloorItem.StackHeight) == 70);

        await MoveAsync(chair, 7, 7);

        chair.Logic.GetState().Should().Be(0);
        HeightOf(_room.Map.GetTileHeight(_room.Map.ToIdx(7, 7))).Should().Be(100);
        StatesShown().Should().Equal("1", "0");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_comes_aground_when_the_water_under_it_is_picked_up_or_moved(bool pickedUp)
    {
        var water = await PlaceAsync(Water(WATER), 2, 2);
        var chair = await PlaceAsync(Floating(CHAIR, "bw_chair", 100, "1,-0.3"), 3, 3);

        if (pickedUp)
            await _room.Harness.Module<RoomObjectModule>().RemoveObjectAsync(Owner, water, Ct, 1);
        else
            await MoveAsync(water, 6, 6);

        chair.Logic.GetState().Should().Be(0);
        HeightOf(_room.Map.GetTileHeight(_room.Map.ToIdx(3, 3))).Should().Be(100);
        StatesShown().Should().Equal("0");
    }

    // A room reads its furni in no order of their own: the furni may come before its water.
    [Fact]
    public async Task Read_before_the_water_under_it_it_floats_once_the_room_has_both()
    {
        _room.ReadsFurni(() =>
            [At(Floating(CHAIR, "bw_chair", 100, "1,-0.3"), 3, 3), At(Water(WATER), 2, 2)]
        );

        await Furni.EnsureFurniLoadedAsync(Ct);

        var chair = _room.FloorItem(CHAIR);

        chair.Logic.GetState().Should().Be(1);
        HeightOf(_room.Map.GetTileHeight(_room.Map.ToIdx(3, 3))).Should().Be(70);
        StatesShown().Should().BeEmpty("the room is shown it as it is once it is read");
    }

    // Morningstar's InteractionWaterItem ignores the click; only the water sets it.
    [Fact]
    public async Task A_use_or_wired_leaves_it_as_the_water_has_it()
    {
        await PlaceAsync(Water(WATER), 2, 2);
        var afloat = await PlaceAsync(Floating(CHAIR, "bw_chair", 100, "1,-0.3"), 3, 3);
        var aground = await PlaceAsync(Floating(CHAIR + 1, "bw_chair", 100, "1,-0.3"), 7, 7);

        await _room.Harness.Room.UseItemByIdAsync(Owner, CHAIR, param: -1, Ct);
        await _room.Harness.Room.UseItemByIdAsync(Owner, CHAIR + 1, param: -1, Ct);

        var toggle = _room.AddBox<WiredActionToggleItemState>(7, 0, 0, "wf_act_toggle_state");
        (
            await _room.SaveAsync<UpdateActionMessage>(
                7,
                intParams: [0],
                stuffIds: [CHAIR, CHAIR + 1],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        var wired = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };
        await toggle.ExecuteAsync(wired, Ct);

        afloat.Logic.GetState().Should().Be(1);
        aground.Logic.GetState().Should().Be(0);
        wired.FloorItemStateUpdates.Should().BeEmpty();
        StatesShown().Should().BeEmpty();
    }

    // Its state is the water's: picked up, it goes back to the inventory as it came.
    [Fact]
    public async Task Picked_up_off_the_water_it_keeps_no_state()
    {
        await PlaceAsync(Water(WATER), 2, 2);
        var chair = await PlaceAsync(Floating(CHAIR, "bw_chair", 100, "1,-0.3"), 3, 3);

        chair.Logic.GetState().Should().Be(1);

        await _room.Harness.Module<RoomObjectModule>().RemoveObjectAsync(Owner, chair, Ct, 1);

        chair.ExtraData.GetJsonString().Should().NotContain("\"1\"");
    }

    // Every furni Habbo draws as a water area (furniture_water_area in its visualization).
    [Theory]
    [InlineData("bw_water_1")]
    [InlineData("bw_nt_water_2")]
    [InlineData("dream_c24_waterfloor")]
    [InlineData("hween10_pond")]
    [InlineData("hween_c15_sdwater")]
    [InlineData("jp_c22_water")]
    [InlineData("jungle_c16_watertile")]
    [InlineData("seaside_c26_rainbowwater")]
    [InlineData("stellar_c23_galaxywater")]
    [InlineData("sunsetcafe_c20_shallow")]
    [InlineData("thai_c21_crystalwater")]
    [InlineData("val15_water")]
    public async Task Each_water_furni_is_water_to_float_on(string name)
    {
        var water = await PlaceAsync(Water(WATER, name), 2, 2);
        var boat = await PlaceAsync(Floating(CHAIR, "thai_c21_boat1", 80, "1, -0.1"), 2, 2);

        water.Logic.Should().BeOfType<FurnitureWaterAreaLogic>();
        boat.Logic.GetState().Should().Be(1);
    }

    private async Task<IRoomFloorItem> PlaceAsync(RoomFloorItem item, int x, int y)
    {
        (await Furni.PlaceFloorItemAsync(Owner, item, x, y, Rotation.North, Ct)).Should().BeTrue();

        return item;
    }

    private Task MoveAsync(IRoomFloorItem item, int x, int y) =>
        Furni.MoveFloorItemAsync(
            Owner,
            item,
            _room.Map.ToIdx(x, y),
            null,
            null,
            announce: true,
            Ct
        );

    private IEnumerable<string> StatesShown() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == CHAIR || x.ObjectId == CHAIR + 1)
            .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data);

    /// <summary>
    /// A 2x2 water furni as Habbo's definitions have it, 0 high, on the logic the furni library
    /// gives it.
    /// </summary>
    private static RoomFloorItem Water(int id, string name = "bw_water_1")
    {
        var item = WiredRoom.NewFloorItem(id, 0, 0, className: name, width: 2, length: 2);

        item.UseDefinition(
            item.Definition with
            {
                LogicName = LibraryLogicOf(name),
                StackHeight = Altitude.Zero,
                TotalStates = 1,
                CustomParams = "30,0.5",
            }
        );

        return item;
    }

    /// <summary>A floating furni on the logic the furni library gives it by its name.</summary>
    private static RoomFloorItem Floating(
        int id,
        string name,
        int stackHeight,
        string customParams,
        int width = 1
    )
    {
        var item = WiredRoom.NewFloorItem(
            id,
            0,
            0,
            className: name,
            customParams: customParams,
            canSit: true,
            canWalk: false,
            width: width
        );

        item.UseDefinition(
            item.Definition with
            {
                LogicName = LibraryLogicOf(name),
                StackHeight = Altitude.FromInt(stackHeight),
            }
        );

        return item;
    }

    private static string LibraryLogicOf(string name) =>
        StockFurnitureLogics.LogicOf(name) ?? DefaultFurnitureLogic.FLOOR;

    private static RoomFloorItem At(RoomFloorItem item, int x, int y)
    {
        item.SetPosition(x, y);

        return item;
    }

    /// <summary>The height in hundredths, rounded.</summary>
    private static int HeightOf(Altitude height) => (int)Math.Round(height.Value * 100);
}
