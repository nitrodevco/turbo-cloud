using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Fireworks through the room's use path, as a double-click reaches it. A firework stands charged
/// (state 1), a use launches it (state 2, whose animation fires the rockets) and it is charged
/// again once its launch has played: the third of Habbo's custom params, in seconds
/// (<c>fireworks_charge_07,10,21,10</c> for fireworks_07). Its owner launches it from anywhere; a
/// guest is walked beside it first.
/// </summary>
public sealed class FireworksTests
{
    private const int FIREWORK = 40;
    private const int OWNER_AVATAR = 1;
    private const int GUEST_AVATAR = 2;
    private const string FIREWORKS_07 = "fireworks_charge_07,10,21,10";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);
    private long _now;

    public FireworksTests() =>
        _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
        {
            OwnerId = (PlayerId)(100 + OWNER_AVATAR),
        };

    [Fact]
    public async Task A_firework_that_comes_in_empty_stands_charged()
    {
        var firework = AddFirework(5, 5, FIREWORKS_07);

        firework.Logic.GetState().Should().Be(FireworksFurniture.EMPTY);

        // As the room does when it places or loads one.
        await firework.Logic.OnAttachAsync(Ct);

        firework.Logic.GetState().Should().Be(FireworksFurniture.CHARGED);
    }

    [Fact]
    public async Task Its_owner_launches_it_from_afar_at_once_and_it_is_charged_again_after_its_launch()
    {
        var owner = _room.Enter(OWNER_AVATAR, 1, 1);
        var firework = await PlaceFireworkAsync(5, 5, FIREWORKS_07);

        await UseAsync(owner);

        firework.Logic.GetState().Should().Be(FireworksFurniture.LAUNCHING);
        owner.IsWalking.Should().BeFalse("someone with rights launches it from where they stand");

        await PassTimeAsync(TimeSpan.FromMilliseconds(20_900));
        firework.Logic.GetState().Should().Be(FireworksFurniture.LAUNCHING);

        await PassTimeAsync(TimeSpan.FromMilliseconds(100));
        firework.Logic.GetState().Should().Be(FireworksFurniture.CHARGED, "21 s have passed");
    }

    [Fact]
    public async Task A_guest_is_walked_beside_it_and_launches_it_on_arrival()
    {
        var guest = _room.Enter(GUEST_AVATAR, 1, 5);
        var firework = await PlaceFireworkAsync(5, 5, FIREWORKS_07);

        await UseAsync(guest);

        firework.Logic.GetState().Should().Be(FireworksFurniture.CHARGED, "not from afar");
        _room.Map.GetTileXY(guest.GoalTileId).Should().Be((4, 5));

        await WalkUntilStoppedAsync(guest);
        await RunFurniTimersAsync();

        (guest.X, guest.Y).Should().Be((4, 5));
        firework.Logic.GetState().Should().Be(FireworksFurniture.LAUNCHING);
    }

    [Fact]
    public async Task A_guest_beside_it_launches_it_at_once()
    {
        var guest = _room.Enter(GUEST_AVATAR, 4, 4);
        var firework = await PlaceFireworkAsync(5, 5, FIREWORKS_07);

        await UseAsync(guest);

        firework.Logic.GetState().Should().Be(FireworksFurniture.LAUNCHING);
        guest.IsWalking.Should().BeFalse();
    }

    [Fact]
    public async Task A_use_while_it_is_launching_neither_launches_it_again_nor_puts_its_end_off()
    {
        var owner = _room.Enter(OWNER_AVATAR, 1, 1);
        var firework = await PlaceFireworkAsync(5, 5, FIREWORKS_07);

        await UseAsync(owner);
        await PassTimeAsync(TimeSpan.FromSeconds(10));
        await UseAsync(owner);
        await PassTimeAsync(TimeSpan.FromSeconds(11));

        firework.Logic.GetState().Should().Be(FireworksFurniture.CHARGED);
    }

    [Fact]
    public async Task Toggle_furni_state_launches_a_charged_one_and_leaves_one_that_is_launching()
    {
        var firework = await PlaceFireworkAsync(5, 5, FIREWORKS_07);

        firework.Logic.CanWiredToggle().Should().BeTrue();
        firework.Logic.GetNextToggleableState().Should().Be(FireworksFurniture.LAUNCHING);
        firework.Logic.GetPrevToggleableState().Should().Be(FireworksFurniture.LAUNCHING);

        // As Toggle Furni State sets it (WiredExecutionContext.ProcessItemStateUpdateAsync).
        await firework.Logic.SetStateAsync(FireworksFurniture.LAUNCHING, false);

        firework.Logic.CanWiredToggle().Should().BeFalse();

        await PassTimeAsync(TimeSpan.FromSeconds(21));

        firework
            .Logic.GetState()
            .Should()
            .Be(FireworksFurniture.CHARGED, "its launch is timed too");
        firework.Logic.CanWiredToggle().Should().BeTrue();
    }

    [Fact]
    public async Task One_whose_custom_params_give_no_length_launches_for_20_seconds()
    {
        var owner = _room.Enter(OWNER_AVATAR, 1, 1);
        var firework = await PlaceFireworkAsync(5, 5, customParams: null);

        await UseAsync(owner);
        await PassTimeAsync(TimeSpan.FromMilliseconds(19_900));
        firework.Logic.GetState().Should().Be(FireworksFurniture.LAUNCHING);

        await PassTimeAsync(TimeSpan.FromMilliseconds(100));
        firework.Logic.GetState().Should().Be(FireworksFurniture.CHARGED);
    }

    [Fact]
    public async Task One_picked_up_while_launching_is_stored_charged()
    {
        var owner = _room.Enter(OWNER_AVATAR, 1, 1);
        var firework = await PlaceFireworkAsync(5, 5, FIREWORKS_07);

        await UseAsync(owner);
        await firework.Logic.OnPickupAsync(_room.ContextFor(owner), Ct);

        firework.Logic.GetState().Should().Be(FireworksFurniture.CHARGED);
    }

    [Fact]
    public void Anyone_may_use_one() =>
        AddFirework(5, 5, FIREWORKS_07)
            .Logic.GetUsagePolicy()
            .Should()
            .Be(FurnitureUsageType.Everybody);

    private IRoomFloorItem AddFirework(
        int x,
        int y,
        string? customParams,
        string? extraData = null
    ) =>
        _room.AddFloorItem(
            FIREWORK,
            x,
            y,
            FireworksFurniture.LOGIC_NAME,
            canWalk: false,
            createLogic: (_, ctx) =>
                _room.Harness.LogicProvider.CreateLogicInstance(FireworksFurniture.LOGIC_NAME, ctx),
            customParams: customParams,
            totalStates: 3,
            className: "fireworks_07",
            extraData: extraData
        );

    private async Task<IRoomFloorItem> PlaceFireworkAsync(int x, int y, string? customParams)
    {
        var firework = AddFirework(x, y, customParams);

        await firework.Logic.OnAttachAsync(Ct);

        return firework;
    }

    private Task UseAsync(RoomPlayerAvatar avatar) =>
        _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(avatar), FIREWORK, param: 0, Ct);

    /// <summary>Room time passes, and the furni's timers it brings due run.</summary>
    private Task PassTimeAsync(TimeSpan time)
    {
        _room.Clock.Advance(time);

        return _room
            .Harness.Module<RoomTimerSystem>()
            .ProcessTimersAsync(_room.Harness.NowMs(), Ct);
    }

    private async Task WalkUntilStoppedAsync(RoomPlayerAvatar avatar)
    {
        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }
    }

    private Task RunFurniTimersAsync() =>
        _room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(_room.Harness.NowMs() + 500, Ct);
}
