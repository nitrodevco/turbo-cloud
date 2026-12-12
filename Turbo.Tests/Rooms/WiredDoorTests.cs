using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Furniture;
using Turbo.Database.Migrations;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The Glass Door and the Wall Of Flame through the room's use, walk and wired paths, as the
/// official client capture of 2026-10-17 has them: state 0 blocks the tile (a walk onto it is
/// refused, one across goes round), state 1 is floor at the door's own height, and neither a use
/// nor wired changes a door someone stands in. Both are the <c>gate</c> logic, by their
/// definition's logic column; each was a class under its own classname.
/// </summary>
public sealed class WiredDoorTests
{
    private const string GATE_LOGIC = "gate";
    private const int DOOR = 90;
    private const int OTHER_DOOR = 91;
    private const int OWNER_AVATAR = 1;
    private const int OWNER = 100 + OWNER_AVATAR;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private long _now;

    public WiredDoorTests()
    {
        _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
        {
            OwnerId = (PlayerId)OWNER,
        };
    }

    // A definition still on the default logic, or on the logic of its classname that no class
    // answers to any more, is a gate in the room.
    [Theory]
    [InlineData("wf_glassdoor", "default_floor")]
    [InlineData("wf_firegate", "default_floor")]
    [InlineData("wf_glassdoor", "wf_glassdoor")]
    [InlineData("wf_firegate", "wf_firegate")]
    [InlineData("wf_glassdoor*2", "default_floor")]
    public void Each_door_gets_the_gate_logic_by_its_name(string name, string logic)
    {
        var item = _room.AddFloorItem(40, 1, 1, logic, className: name);

        _room
            .Harness.LogicProvider.CreateLogicInstance(
                logic,
                new RoomFloorItemContext(_room.Harness.Room, item)
            )
            .Should()
            .BeOfType<FurnitureGateLogic>();
    }

    [Theory]
    [InlineData("wf_floor_switch1", "default_floor")]
    [InlineData("wf_floor_switch2", "default_floor")]
    [InlineData("wf_floor_switch1", "wf_floor_switch1")]
    [InlineData("wf_floor_switch2", "wf_floor_switch2")]
    public void Each_floor_switch_gets_the_one_switch_logic_by_its_name(string name, string logic)
    {
        var item = _room.AddFloorItem(40, 1, 1, logic, className: name);

        _room
            .Harness.LogicProvider.CreateLogicInstance(
                logic,
                new RoomFloorItemContext(_room.Harness.Room, item)
            )
            .Should()
            .BeOfType<FurnitureFloorSwitchLogic>();
        StockFurnitureLogics.LogicOf(name).Should().Be(FurnitureFloorSwitchLogic.LOGIC_NAME);
    }

    // Up: a definition on the default logic or on its classname's gets its new one; one staff
    // put on something else is left as it is.
    [Fact]
    public void The_migration_makes_the_doors_gates_and_the_switches_one_switch()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES "
                + "('wf_glassdoor', 'wf_glassdoor'), ('wf_firegate', 'default_floor'), "
                + "('wf_glassdoor*2', 'dice'), ('wf_glassdoorX', 'default_floor'), "
                + "('wf_floor_switch1', 'wf_floor_switch1'), "
                + "('wf_floor_switch2', 'wf_floor_switch2'), "
                + "('wf_floor_switch3', 'default_floor');"
        );

        DataMigrations.Run(connection, new ConsolidateGateAndFloorSwitchLogics(), up: true);
        DataMigrations.Run(connection, new ConsolidateGateAndFloorSwitchLogics(), up: true);

        Rows(connection)
            .Should()
            .Equal(
                "wf_firegate=gate",
                "wf_floor_switch1=wf_floor_switch",
                "wf_floor_switch2=wf_floor_switch",
                "wf_floor_switch3=default_floor",
                "wf_glassdoor=gate",
                "wf_glassdoor*2=dice",
                "wf_glassdoorX=default_floor"
            );

        DataMigrations.Run(connection, new ConsolidateGateAndFloorSwitchLogics(), up: false);

        Rows(connection)
            .Should()
            .Equal(
                "wf_firegate=wf_firegate",
                "wf_floor_switch1=wf_floor_switch1",
                "wf_floor_switch2=wf_floor_switch2",
                "wf_floor_switch3=default_floor",
                "wf_glassdoor=wf_glassdoor",
                "wf_glassdoor*2=dice",
                "wf_glassdoorX=default_floor"
            );
    }

    private static List<string> Rows(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );

    [Theory]
    [InlineData("wf_glassdoor", 0.2)]
    [InlineData("wf_firegate", 0.0)]
    public async Task A_shut_door_blocks_its_tile_and_an_open_one_is_stood_on_at_its_height(
        string name,
        double height
    )
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddDoor(DOOR, 3, 3, name, height);

        (await WalkRequestAsync(3, 3)).Should().BeFalse("state 0 blocks the door's tile");

        await WalkToAsync(avatar, 5, 3, onEachStep: () =>
            (avatar.X, avatar.Y).Should().NotBe((3, 3), "a walk across a shut door goes round")
        );
        (avatar.X, avatar.Y).Should().Be((5, 3));

        await UseAsync(DOOR);
        await WalkToAsync(avatar, 3, 3);

        (avatar.X, avatar.Y).Should().Be((3, 3), "state 1 is floor");
        avatar.Z.Value.Should().BeApproximately(height, 0.001);
    }

    [Fact]
    public async Task A_use_switches_between_its_two_states()
    {
        var door = AddDoor(DOOR, 3, 3, "wf_glassdoor", 0.2);

        await UseAsync(DOOR);
        door.Logic.GetState().Should().Be(1);

        await UseAsync(DOOR);
        door.Logic.GetState().Should().Be(0);
    }

    [Fact]
    public async Task A_use_does_not_shut_a_door_someone_stands_in()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var door = AddDoor(DOOR, 3, 3, "wf_glassdoor", 0.2);

        await UseAsync(DOOR);
        await WalkToAsync(avatar, 3, 3);
        await UseAsync(DOOR);

        door.Logic.GetState().Should().Be(1);
    }

    [Fact]
    public async Task Wired_leaves_a_door_someone_stands_in_out_of_its_state_update()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var stoodIn = AddDoor(DOOR, 3, 3, "wf_glassdoor", 0.2);
        var free = AddDoor(OTHER_DOOR, 6, 6, "wf_firegate", 0);

        await UseAsync(DOOR);
        await WalkToAsync(avatar, 3, 3);

        var ctx = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };

        foreach (var door in new[] { stoodIn, free })
            await ctx.ProcessItemStateUpdateAsync(door, door.Logic.GetNextToggleableState());

        stoodIn.Logic.GetState().Should().Be(1);
        free.Logic.GetState().Should().Be(1);
        ctx.FloorItemStateUpdates.Select(x => (int)x.Item1).Should().Equal(OTHER_DOOR);
    }

    private Task<bool> WalkRequestAsync(int x, int y) =>
        _room.Harness.Room.WalkAvatarToAsync(ActionContext.CreateForPlayer(OWNER, 1), x, y, Ct);

    private Task UseAsync(int id) =>
        _room.Harness.Room.UseItemByIdAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            id,
            param: -1,
            Ct
        );

    /// <summary>Walks the avatar there tick by tick, running the room's timers between ticks.</summary>
    private async Task WalkToAsync(RoomPlayerAvatar avatar, int x, int y, Action? onEachStep = null)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct))
            .Should()
            .BeTrue();

        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            onEachStep?.Invoke();
        }
    }

    private IRoomFloorItem AddDoor(int objectId, int x, int y, string name, double stackHeight)
    {
        var item = new RoomFloorItem
        {
            ObjectId = objectId,
            OwnerId = OWNER,
            OwnerName = "owner",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = 1000 + objectId,
                SpriteId = 1000 + objectId,
                Name = name,
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                LogicName = GATE_LOGIC,
                TotalStates = 2,
                Width = 1,
                Length = 1,
                StackHeight = Altitude.FromValue(stackHeight),
                CanStack = false,
                CanWalk = true,
                CanSit = false,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
                UsagePolicy = FurnitureUsageType.Controller,
                CustomParams = "",
                ExtraData = null,
            },
        };

        item.SetExtraData(null);
        item.SetPosition(x, y);
        item.SetPositionZ(Altitude.Zero);
        item.SetRotation(Rotation.North);

        var context = new RoomFloorItemContext(_room.Harness.Room, item);

        item.SetLogic(_room.Harness.LogicProvider.CreateLogicInstance(GATE_LOGIC, context));

        _room.Harness.State.ItemsById.Add((RoomObjectId)objectId, item);
        _room.Map.AddItem(item);

        return item;
    }
}
