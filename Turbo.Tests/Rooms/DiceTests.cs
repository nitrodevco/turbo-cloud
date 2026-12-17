using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains.Modules;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A dice keeps its face while its room is unloaded, and is closed by being picked up or placed. It
/// lands by a timer of its room: one still rolling as the room unloaded was stored rolling with
/// nothing left to land it, and refused every throw because it was rolling. It is closed instead.
/// </summary>
public sealed class DiceTests
{
    private const int DICE = 10;
    private const int THROWER = 1;

    private readonly RoomLoads _loads = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WiredRoom Room => _loads.Room!;

    private int State => Room.Harness.State.ItemsById[DICE].Logic.StuffData.GetState();

    [Fact]
    public async Task A_throw_rolls_and_lands_on_a_face()
    {
        await LoadAsync(null);

        (await ThrowAsync()).Should().BeTrue();
        State.Should().Be(DiceStates.ROLLING);
        (await ThrowAsync()).Should().BeFalse("it is rolling already");

        await PassTimeAsync();

        State.Should().BeInRange(DiceStates.MIN_VALUE, DiceStates.MAX_VALUE);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task A_dice_keeps_whichever_face_it_landed_on_when_its_room_reloads(int face)
    {
        await LoadAsync(null);

        // Thrown until it lands on that face.
        for (var throws = 0; State != face && throws < 1000; throws++)
        {
            await CloseAsync();
            await ThrowAsync();
            await PassTimeAsync();
        }

        State.Should().Be(face);

        await ReloadAsync();

        State.Should().Be(face);

        await PassTimeAsync();

        State.Should().Be(face);
    }

    [Fact]
    public async Task A_dice_whose_room_unloaded_mid_roll_is_closed_and_can_be_thrown_again()
    {
        await LoadAsync(null);
        await ThrowAsync();
        await ReloadAsync();

        State.Should().Be(DiceStates.OFF);

        await PassTimeAsync();

        State.Should().Be(DiceStates.OFF, "the roll is over");
        (await ThrowAsync()).Should().BeTrue();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(DiceStates.ROLLING)]
    public async Task A_dice_picked_up_is_closed(int state)
    {
        await LoadAsync(state);

        var dice = Room.Harness.State.ItemsById[DICE];

        (
            await Room.Harness.Room.ObjectModule.RemoveObjectAsync(
                ActionContext.CreateForSystem(1),
                dice,
                Ct
            )
        )
            .Should()
            .BeTrue();

        dice.ExtraData.GetJsonString().Should().Contain("\"0\"");

        await PassTimeAsync();

        dice.Logic.StuffData.GetState().Should().Be(DiceStates.OFF, "it is not there to land");
    }

    // One in an inventory since before picking up closed it, or given with a state of its own.
    [Theory]
    [InlineData(4)]
    [InlineData(DiceStates.ROLLING)]
    public async Task A_dice_placed_is_closed(int state)
    {
        const int PLACED = 11;

        await LoadAsync(null);

        var dice = WiredRoom.NewFloorItem(PLACED, 0, 0, "dice", extraData: Stored(state));

        (
            await Room
                .Harness.Module<RoomFurniModule>()
                .PlaceFloorItemAsync(
                    ActionContext.CreateForSystem(1),
                    dice,
                    5,
                    5,
                    Rotation.North,
                    Ct
                )
        )
            .Should()
            .BeTrue();

        dice.Logic.StuffData.GetState().Should().Be(DiceStates.OFF);

        await PassTimeAsync();

        dice.Logic.StuffData.GetState().Should().Be(DiceStates.OFF, "nobody threw it");
    }

    private static string Stored(int state) => $$$"""{"stuff":{"Data":"{{{state}}}"}}""";

    private Task<bool> ThrowAsync() => InteractAsync(new ThrowDiceInteraction());

    private Task<bool> CloseAsync() => InteractAsync(new DiceOffInteraction());

    private Task<bool> InteractAsync(FurnitureInteraction interaction) =>
        Room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer((PlayerId)(100 + THROWER), (RoomId)1),
            DICE,
            interaction,
            Ct
        );

    private Task PassTimeAsync()
    {
        _loads.Clock.AdvanceMs(60_000);

        return Room.Harness.Room.TimerSystem.ProcessTimersAsync(Room.Harness.NowMs(), Ct);
    }

    private async Task LoadAsync(int? state)
    {
        _loads.AddFloorItem(DICE, 3, 3, "dice", extraData: state is { } x ? Stored(x) : null);
        await _loads.LoadAsync(Ct);
        Room.Enter(THROWER, 3, 4);
    }

    /// <summary>The thrower leaves, the empty room unloads, and they come back to it.</summary>
    private async Task ReloadAsync()
    {
        Room.Harness.State.AvatarsByObjectId.Remove((RoomObjectId)THROWER);
        await _loads.UnloadAsync(Ct);
        await _loads.LoadAsync(Ct);
        Room.Enter(THROWER, 3, 4);
    }
}
