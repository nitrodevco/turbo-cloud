using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A dice lands by a timer of its room. Picked up while it rolled, or in a room that unloaded
/// then, it was stored rolling with nothing left to land it: it rolled on wherever it stood, and
/// refused every throw because it was rolling.
/// </summary>
public sealed class DiceTests
{
    private const int DICE = 10;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_throw_rolls_and_lands_on_a_face()
    {
        var room = await LoadAsync(null);

        (await ThrowAsync(room)).Should().BeTrue();
        State(room).Should().Be(DiceStates.ROLLING);
        (await ThrowAsync(room)).Should().BeFalse("it is rolling already");

        await LandAsync(room);

        State(room).Should().BeInRange(DiceStates.MIN_VALUE, DiceStates.MAX_VALUE);
    }

    [Fact]
    public async Task A_dice_whose_room_unloaded_mid_roll_is_closed_and_can_be_thrown_again()
    {
        // As the row was written while it rolled.
        var room = await LoadAsync("""{"stuff":{"Data":"-1"}}""");

        State(room).Should().Be(DiceStates.OFF);
        Stored(room).Should().NotContain("\"-1\"");
        (await ThrowAsync(room)).Should().BeTrue();

        await LandAsync(room);

        State(room).Should().BeInRange(DiceStates.MIN_VALUE, DiceStates.MAX_VALUE);
    }

    [Fact]
    public async Task A_dice_picked_up_mid_roll_is_stored_closed()
    {
        var room = await LoadAsync(null);

        (await ThrowAsync(room)).Should().BeTrue();
        Stored(room).Should().Contain("\"-1\"");

        await room
            .Harness.State.ItemsById[DICE]
            .Logic.OnPickupAsync(ActionContext.CreateForSystem(1), Ct);

        Stored(room).Should().NotContain("\"-1\"");

        await LandAsync(room);

        State(room).Should().Be(DiceStates.OFF, "nobody is there to see it land");
    }

    [Fact]
    public async Task A_landed_dice_keeps_its_face_when_its_room_loads()
    {
        var room = await LoadAsync("""{"stuff":{"Data":"4"}}""");

        State(room).Should().Be(4);
    }

    private static Task<bool> ThrowAsync(WiredRoom room) =>
        room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer((PlayerId)101, (RoomId)1),
            DICE,
            new ThrowDiceInteraction(),
            Ct
        );

    private static Task LandAsync(WiredRoom room)
    {
        room.Harness.Clock.AdvanceMs(60_000);

        return room.Harness.Room.TimerSystem.ProcessTimersAsync(room.Harness.NowMs(), Ct);
    }

    private static int State(WiredRoom room) =>
        room.Harness.State.ItemsById[DICE].Logic.StuffData.GetState();

    private static string Stored(WiredRoom room) =>
        room.Harness.State.ItemsById[DICE].ExtraData.GetJsonString();

    /// <summary>A room that read the dice from its row, with a player beside it.</summary>
    private static async Task<WiredRoom> LoadAsync(string? extraData)
    {
        var room = new WiredRoom(8, 8);
        RoomFloorItem dice = WiredRoom.NewFloorItem(DICE, 3, 3, "dice");

        dice.SetExtraData(extraData);
        room.Harness.State.IsFurniLoaded = false;
        room.Harness.Fakes.Handlers["LoadByRoomIdAsync"] = _ =>
            Task.FromResult<(
                IReadOnlyList<IRoomFloorItem>,
                IReadOnlyList<IRoomWallItem>,
                IReadOnlyDictionary<PlayerId, string>
            )>(([dice], [], new Dictionary<PlayerId, string>()));
        await room.Harness.Module<RoomFurniModule>().EnsureFurniLoadedAsync(Ct);
        room.Enter(1, 3, 4);

        return room;
    }
}
