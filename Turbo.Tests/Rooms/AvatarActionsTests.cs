using FluentAssertions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Rooms.Grains.Modules;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The avatar menu's actions as Habbo answers them (hhus, 2026-10-12): waving while dancing
/// stops the dance first (Dance 0, then the wave), and Sit sits at 0.55 ("sit 0.55").
/// </summary>
public sealed class AvatarActionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_wave_stops_a_dance()
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);
        var avatars = room.Harness.Module<RoomAvatarModule>();

        await avatars.SetAvatarDanceAsync(avatar.ObjectId, AvatarDanceType.Dance, Ct);
        await avatars.SetAvatarExpressionAsync(avatar.ObjectId, AvatarExpressionType.Wave, Ct);

        avatar.DanceType.Should().Be(AvatarDanceType.None);
    }

    [Fact]
    public async Task Sitting_down_on_the_floor_sits_at_habbos_height()
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);

        await room
            .Harness.Module<RoomAvatarModule>()
            .SetAvatarPostureAsync(avatar.ObjectId, AvatarPostureType.Sit, Ct);

        avatar.Statuses[AvatarStatusType.Sit].Should().Be("0.55 1");
    }

    /// <summary>
    /// The sit status's last token is the client's <c>canStandUp</c>: 1 on the floor, which shows
    /// the own avatar menu's Stand button (Flash <c>OwnAvatarMenuView.as:205</c>) and lets build
    /// 116 drag the sitter round, and 0 on a seat, as Habbo writes it ("/sit 1.2 0/" on a seat).
    /// Turbo wrote the height alone, so no one sitting on the floor could stand up but by walking.
    /// </summary>
    [Fact]
    public async Task A_floor_sitter_may_stand_up_and_a_seated_one_may_not()
    {
        var room = new WiredRoom(6, 6);
        room.AddFloorItem(10, 4, 4, canWalk: false, canSit: true);
        var onFloor = room.Enter(1, 2, 2);
        var onSeat = room.Enter(2, 4, 4);

        await room
            .Harness.Module<RoomAvatarModule>()
            .SetAvatarPostureAsync(onFloor.ObjectId, AvatarPostureType.Sit, Ct);
        await room.Map.InvokeAvatarAsync(onSeat, Ct);

        onFloor.GetSnapshot().Status.Should().Contain("/sit 0.55 1/");
        onSeat.GetSnapshot().Status.Should().MatchRegex("/sit [0-9.]+ 0/");
    }
}
