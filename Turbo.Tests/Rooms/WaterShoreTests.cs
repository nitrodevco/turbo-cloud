using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Mapping;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Providers;
using Turbo.Rooms.Systems;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The shore of a water area (<c>bw_water_1</c> and the other <c>furniture_water_area</c> furni):
/// its state tells the client which tiles around it the water joins, and the client draws the
/// shore toward every other one. The shore bitmap reaches past the tile, so a shore toward a wall
/// climbs it. Habbo draws water against a wall or the floor's edge with no shore; the room counted
/// only the same water as joined, and the client drew the shore up the walls.
/// <para>
/// A corner (a tile only diagonal to the water) draws no shore: it says how the shore beside it
/// ends. Joined, the shore is cut square through the water's corner, as if water went on round it,
/// so a wall there cut a pool's floor side square at the foot of the wall.
/// </para>
/// </summary>
public sealed class WaterShoreTests
{
    private const int WATER = 10;
    private const int WATER_DEFINITION = 500;

    // A wall of holes along the top and down the left side.
    private const string WALLED = "xxxxxx\rx00000\rx00000\rx00000\rx00000";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Joined to the left and above, in the water's own tiles (0,0 its top left): a shore only
    // toward the floor on its right and below. Not at its corners, though the wall goes on there:
    // the shores of its right and lower sides end along the wall's foot.
    private static readonly string JOINED_LEFT_AND_ABOVE = Joined(
        (x, y) => (x < 0 && y is 0 or 1) || (y < 0 && x is 0 or 1)
    );

    [Fact]
    public async Task Against_a_wall_it_draws_no_shore()
    {
        var room = new WiredRoom(model: Model(WALLED));

        await PlaceAsync(room, WATER, 1, 1);

        ShownStates(room, WATER).Should().Equal(JOINED_LEFT_AND_ABOVE);
    }

    [Fact]
    public async Task Against_the_edge_of_the_map_it_draws_no_shore()
    {
        var room = new WiredRoom(10, 10);

        await PlaceAsync(room, WATER, 0, 0);

        ShownStates(room, WATER).Should().Equal(JOINED_LEFT_AND_ABOVE);
    }

    [Fact]
    public async Task On_open_floor_it_draws_every_shore()
    {
        var room = new WiredRoom(10, 10);

        await PlaceAsync(room, WATER, 3, 3);

        ShownStates(room, WATER).Should().Equal("0");
    }

    [Fact]
    public async Task Put_beside_other_water_it_joins_it_and_the_room_is_shown_both()
    {
        var room = new WiredRoom(10, 10);

        await PlaceAsync(room, WATER, 3, 3);
        await PlaceAsync(room, WATER + 1, 5, 3);

        ShownStates(room, WATER).Should().Equal("0", Joined((x, y) => x == 2 && y is 0 or 1));
        ShownStates(room, WATER + 1)
            .Should()
            .Equal(
                [Joined((x, y) => x == -1 && y is 0 or 1)],
                "the new water comes with its state, and is not told it again"
            );
    }

    [Fact]
    public async Task Put_corner_to_corner_with_other_water_it_joins_it_at_the_corner()
    {
        var room = new WiredRoom(10, 10);

        await PlaceAsync(room, WATER, 3, 3);
        await PlaceAsync(room, WATER + 1, 5, 5);

        ShownStates(room, WATER).Should().Equal("0", Joined((x, y) => (x, y) == (2, 2)));
        ShownStates(room, WATER + 1).Should().Equal(Joined((x, y) => (x, y) == (-1, -1)));
    }

    private static string Joined(Func<int, int, bool> joins) =>
        WaterAreaMask.Build(2, 2, joins).ToString();

    private static async Task PlaceAsync(WiredRoom room, int id, int x, int y)
    {
        // One definition for every water here: different waters do not join.
        var water = WiredRoom.NewFloorItem(
            id,
            0,
            0,
            className: "bw_water_1",
            width: 2,
            length: 2,
            definitionId: WATER_DEFINITION
        );

        water.UseDefinition(
            water.Definition with
            {
                LogicName = StockFurnitureLogics.LogicOf("bw_water_1")!,
                StackHeight = Altitude.Zero,
                TotalStates = 1,
                CustomParams = "30,0.5",
            }
        );

        (
            await room
                .Harness.Module<RoomFurniModule>()
                .PlaceFloorItemAsync(
                    ActionContext.CreateForSystem(1),
                    water,
                    x,
                    y,
                    Rotation.North,
                    Ct
                )
        )
            .Should()
            .BeTrue();
    }

    /// <summary>A water's state as the room was shown it, in order: as it came, then each change.</summary>
    private static IEnumerable<string> ShownStates(WiredRoom room, int id) =>
        room
            .Harness.Fakes.SentToRoom<IComposer>()
            .Select(composer =>
                composer switch
                {
                    ObjectAddMessageComposer add when add.FloorItem.ObjectId == id => (
                        (LegacyStuffSnapshot)add.FloorItem.StuffData
                    ).Data,
                    ObjectDataUpdateMessageComposer update when update.ObjectId == id => (
                        (LegacyStuffSnapshot)update.StuffData
                    ).Data,
                    _ => null,
                }
            )
            .OfType<string>();

    private static RoomModelSnapshot Model(string rows)
    {
        var model = RoomModelProvider.CleanModelString(rows);
        var compiled = RoomModelProvider.CompileModelFromString(model);

        return new RoomModelSnapshot
        {
            Id = 1,
            Name = "water_shore_test",
            Model = model,
            DoorX = 5,
            DoorY = 4,
            DoorRotation = Rotation.West,
            Width = compiled.Width,
            Height = compiled.Height,
            Size = compiled.Width * compiled.Height,
            BaseHeights = compiled.Heights,
            BaseFlags = compiled.Flags,
        };
    }
}
