using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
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
    private readonly RoomWalks _walks;

    public ClubGateTests()
    {
        _walks = new(_room);
        _room.AddFloorItem(
            GATE,
            5,
            5,
            FurnitureClubGateLogic.LOGIC_NAME,
            usagePolicy: FurnitureUsageType.Nobody,
            createLogic: (stuff, ctx) => new FurnitureClubGateLogic(stuff, ctx)
        );
    }

    [Fact]
    public async Task A_member_walks_through_and_it_opens_then_shuts_behind_them()
    {
        WallsBesideGate();
        var avatar = _room.Enter(AVATAR, 6, 5);
        avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(30));

        var path = await _walks.WalkAsync(avatar, 4, 5);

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
        WallsBesideGate();
        var avatar = _room.Enter(AVATAR, 6, 5);

        if (clubDaysLeft is { } days)
            avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(days));

        // Room rights change nothing: it is a Habbo Club gate.
        if (ownsRoom)
            _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
            {
                OwnerId = (PlayerId)PLAYER,
            };

        var path = await _walks.WalkAsync(avatar, 4, 5);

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

    // The gate stands in a diagonal wall across the room. Its corner is no way past it: a
    // diagonal step beside it counts it as a blocked side for whoever it would turn away, so the
    // only way across is through it, where they are stopped.
    [Fact]
    public async Task A_non_member_cannot_cut_past_its_corner()
    {
        for (var x = 1; x <= 9; x++)
            if (x != 5)
                _room.AddFloorItem(200 + x, x, 10 - x, canWalk: false);

        var avatar = _room.Enter(AVATAR, 4, 5);

        var path = await _walks.WalkAsync(avatar, 5, 6);

        path.Should().OnlyContain(tile => tile.X + tile.Y < 10, "it never gets across");
        Notifications().Should().Equal(CustomUserNotificationType.VipGate);
    }

    [Fact]
    public async Task A_pet_does_not_pass()
    {
        WallsBesideGate();
        var pet = _walks.AddPet(6, 5);

        var path = await _walks.WalkAsync(pet, 4, 5);

        path.Distinct().Should().Equal((6, 5));
        StatesShown().Should().BeEmpty();
        _room.Harness.Fakes.Sent<CustomUserNotificationMessageComposer>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_bot_does_not_pass()
    {
        WallsBesideGate();
        var bot = _walks.AddBot(6, 5);

        var path = await _walks.WalkAsync(bot, 4, 5);

        path.Distinct().Should().Equal((6, 5));
        StatesShown().Should().BeEmpty();
        _room.Harness.Fakes.Sent<CustomUserNotificationMessageComposer>().Should().BeEmpty();
    }

    // Leaving the room from it (a disconnect, a kick) is no step off it: it shuts all the same.
    [Fact]
    public async Task It_shuts_when_a_member_standing_in_it_leaves_the_room()
    {
        WallsBesideGate();
        var avatar = _room.Enter(AVATAR, 6, 5);
        avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(30));

        await _walks.WalkAsync(avatar, 5, 5, ticks: 3);

        (avatar.X, avatar.Y).Should().Be((5, 5));
        StatesShown().Should().Equal("1");

        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(_room.ContextFor(avatar), PLAYER, Ct);
        await _walks.PassTimeAsync(GateStates.CLOSE_DELAY);

        StatesShown().Should().Equal("1", "0");
    }

    // Walls either side of the gate: the one short way from 6,5 to 4,5 is through it.
    private void WallsBesideGate()
    {
        _room.AddFloorItem(91, 5, 4, canWalk: false);
        _room.AddFloorItem(92, 5, 6, canWalk: false);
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
