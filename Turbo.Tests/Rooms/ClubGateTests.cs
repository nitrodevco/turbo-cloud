using FluentAssertions;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The HC Gate (<c>vip_gate</c>): a walk is planned through it as through any open tile. A
/// Habbo Club member steps in, it opens (bars drawn back, state 1) and shuts behind them once
/// they are off it; anyone else's walk stops in front of it and they get CustomUserNotification
/// 3, the client's "To get through this gate you need to be a member of Habbo HC!" window, as a
/// double-click by a non-member does.
/// </summary>
public sealed class ClubGateTests
{
    private const int GATE = 90;
    private const int AVATAR = 1;
    private const int PLAYER = 100 + AVATAR;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private long _now;

    public ClubGateTests()
    {
        _room.AddFloorItem(
            GATE,
            5,
            5,
            FurnitureClubGateLogic.LOGIC_NAME,
            usagePolicy: FurnitureUsageType.Nobody,
            createLogic: (stuff, ctx) => new FurnitureClubGateLogic(stuff, ctx)
        );
        // Walls either side of the gate: the one short way from 6,5 to 4,5 is through it.
        _room.AddFloorItem(91, 5, 4, canWalk: false);
        _room.AddFloorItem(92, 5, 6, canWalk: false);
    }

    [Fact]
    public async Task A_member_walks_through_and_it_opens_then_shuts_behind_them()
    {
        var avatar = _room.Enter(AVATAR, 6, 5);
        avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(30));

        var path = await WalkAsync(avatar, 4, 5);

        path.Distinct().Should().Equal((6, 5), (5, 5), (4, 5));
        StatesShown().Should().Equal("1", "0");
        Notifications().Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(-1, false)]
    [InlineData(null, true)]
    public async Task Anyone_else_is_stopped_in_front_of_it_and_told_why(
        int? clubDaysLeft,
        bool ownsRoom
    )
    {
        var avatar = _room.Enter(AVATAR, 6, 5);

        if (clubDaysLeft is { } days)
            avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(days));

        // Room rights change nothing: it is a Habbo Club gate.
        if (ownsRoom)
            _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
            {
                OwnerId = (PlayerId)PLAYER,
            };

        var path = await WalkAsync(avatar, 4, 5);

        path.Distinct().Should().Equal((6, 5));
        avatar.IsWalking.Should().BeFalse();
        Notifications().Should().Equal(CustomUserNotificationType.VipGate);
        StatesShown().Should().BeEmpty();
    }

    [Fact]
    public async Task A_double_click_tells_a_non_member_why_and_does_nothing_for_a_member()
    {
        var avatar = _room.Enter(AVATAR, 6, 5);

        await _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(avatar), GATE, 0, Ct);

        Notifications().Should().Equal(CustomUserNotificationType.VipGate);

        avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(30));

        await _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(avatar), GATE, 0, Ct);

        Notifications().Should().ContainSingle();
        StatesShown().Should().BeEmpty();
    }

    /// <summary>Walks the avatar towards a tile, a step a tick, and lets time pass; where it stood after each tick.</summary>
    private async Task<List<(int X, int Y)>> WalkAsync(RoomPlayerAvatar avatar, int x, int y)
    {
        await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct);

        var path = new List<(int, int)> { (avatar.X, avatar.Y) };

        for (var tick = 0; tick < 20; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            path.Add((avatar.X, avatar.Y));

            _room.Clock.AdvanceMs(1_000);
            await _room
                .Harness.Module<RoomTimerSystem>()
                .ProcessTimersAsync(_room.Harness.NowMs(), Ct);
        }

        return path;
    }

    private IEnumerable<string> StatesShown() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == GATE)
            .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data);

    private IEnumerable<CustomUserNotificationType> Notifications() =>
        _room
            .Harness.Fakes.SentToPlayer<CustomUserNotificationMessageComposer>(PLAYER)
            .Select(x => x.Code);
}
