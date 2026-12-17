using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Players;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The group gate (<c>gld_gate</c>), bought for a group: a member of that group steps in, it opens
/// (state 1) and shuts behind them; anyone else's walk stops in front of it, and nothing is said,
/// since the client has no window for it. It was a plain gate, which let anyone through once
/// someone with rights opened it.
/// </summary>
public sealed class GuildGateTests
{
    private const int GATE = 90;
    private const int AVATAR = 1;
    private const int PLAYER = 100 + AVATAR;
    private const int GROUP = 901;
    private const int OTHER_GROUP = 902;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private readonly RoomWalks _walks;

    public GuildGateTests() => _walks = new(_room);

    [Fact]
    public async Task A_member_walks_through_and_it_opens_then_shuts_behind_them()
    {
        AddGate();
        var avatar = EnterAsMemberOf(OTHER_GROUP, GROUP);

        var path = await _walks.WalkAsync(avatar, 4, 5);

        path.Distinct().Should().Equal((6, 5), (5, 5), (4, 5));
        StatesShown().Should().Equal("1", "0");
    }

    // A member wears whichever group they like: the gate asks for the membership, not the badge.
    [Fact]
    public async Task Wearing_another_groups_badge_keeps_no_member_out()
    {
        AddGate();
        var avatar = EnterAsMemberOf(GROUP, OTHER_GROUP);
        avatar.SetFavouriteGuild(OTHER_GROUP, WornGuildStatus.Member, "other");

        var path = await _walks.WalkAsync(avatar, 4, 5);

        path.Should().Contain((4, 5));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(OTHER_GROUP, false)]
    [InlineData(null, true)]
    public async Task Anyone_else_is_stopped_in_front_of_it_and_told_nothing(
        int? memberOf,
        bool ownsRoom
    )
    {
        AddGate();
        var avatar = EnterAsMemberOf(memberOf is { } group ? [group] : []);

        // Room rights change nothing: it is a group's gate.
        if (ownsRoom)
            _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
            {
                OwnerId = (PlayerId)PLAYER,
            };

        var path = await _walks.WalkAsync(avatar, 4, 5);

        path.Distinct().Should().Equal((6, 5));
        avatar.IsWalking.Should().BeFalse();
        StatesShown().Should().BeEmpty();
        _room.Harness.Fakes.Sent<CustomUserNotificationMessageComposer>().Should().BeEmpty();
    }

    // One bought while it was a plain gate holds only that gate's state.
    [Theory]
    [InlineData(null)]
    [InlineData("""{"stuff":{"Data":"1"}}""")]
    [InlineData("""{"stuff":{"Data":["0","0","","",""]}}""")]
    public async Task A_gate_of_no_group_admits_nobody(string? extraData)
    {
        AddGate(extraData);
        var avatar = EnterAsMemberOf(GROUP);

        var path = await _walks.WalkAsync(avatar, 4, 5);

        path.Distinct().Should().Equal((6, 5));
    }

    [Fact]
    public async Task Pets_and_bots_do_not_pass()
    {
        AddGate();

        (await _walks.WalkAsync(_walks.AddPet(6, 5), 4, 5)).Distinct().Should().Equal((6, 5));
        (await _walks.WalkAsync(_walks.AddBot(7, 5), 4, 5)).Should().NotContain((4, 5));
        StatesShown().Should().BeEmpty();
    }

    // Its tile is open to planning, and a diagonal step needs only one side free: past its corner
    // counts as blocked for whoever it turns away, as with the HC gate.
    [Fact]
    public async Task Nobody_else_cuts_past_its_corner()
    {
        AddGate(walls: false);

        for (var x = 1; x <= 9; x++)
            if (x != 5)
                _room.AddFloorItem(200 + x, x, 10 - x, canWalk: false);

        var avatar = _room.Enter(AVATAR, 4, 5);

        var path = await _walks.WalkAsync(avatar, 5, 6);

        path.Should().OnlyContain(tile => tile.X + tile.Y < 10, "it never gets across");
    }

    [Fact]
    public async Task It_shuts_when_a_member_standing_in_it_leaves_the_room()
    {
        AddGate();
        var avatar = EnterAsMemberOf(GROUP);

        await _walks.WalkAsync(avatar, 5, 5, ticks: 3);
        StatesShown().Should().Equal("1");

        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(_room.ContextFor(avatar), PLAYER, Ct);
        await _walks.PassTimeAsync(GateStates.CLOSE_DELAY);

        StatesShown().Should().Equal("1", "0");
    }

    // What PlayerGuildGrain tells the room as the player joins or leaves a group.
    [Fact]
    public async Task Joining_or_leaving_the_group_in_the_room_counts_at_once()
    {
        AddGate();
        var avatar = EnterAsMemberOf();

        (await _walks.WalkAsync(avatar, 4, 5)).Should().NotContain((4, 5));

        await _room.Harness.Room.SetPlayerGuildMembershipsAsync(PLAYER, [GROUP], Ct);
        (await _walks.WalkAsync(avatar, 4, 5)).Should().EndWith((4, 5));

        await _room.Harness.Room.SetPlayerGuildMembershipsAsync(PLAYER, [], Ct);
        (await _walks.WalkAsync(avatar, 6, 5)).Should().NotContain((6, 5));
    }

    // The row keeps the group it was bought for; the open state and the group's look are not its.
    [Fact]
    public async Task Opening_it_stores_nothing()
    {
        AddGate();
        var stored = _room.FloorItem(GATE).ExtraData.GetJsonString();

        await _walks.WalkAsync(EnterAsMemberOf(GROUP), 5, 5, ticks: 3);

        StatesShown().Should().Equal("1");
        _room.FloorItem(GATE).ExtraData.GetJsonString().Should().Be(stored);
        _room.FloorItem(GATE).Logic.CanChangeState().Should().BeFalse();
    }

    private RoomPlayerAvatar EnterAsMemberOf(params int[] groupIds)
    {
        var avatar = _room.Enter(AVATAR, 6, 5);
        avatar.SetGuildMemberships(groupIds.Select(GuildId.Parse));

        return avatar;
    }

    // With walls either side of the gate, the one short way from 6,5 to 4,5 is through it.
    private void AddGate(
        string? extraData = """{"stuff":{"Data":["0","901","","",""]}}""",
        bool walls = true
    )
    {
        _room.AddFloorItem(
            GATE,
            5,
            5,
            GuildFurnitureLogicNames.GATE,
            createLogic: (stuff, ctx) => new FurnitureGuildGateLogic(stuff, ctx),
            extraData: extraData
        );

        if (!walls)
            return;

        for (var y = 0; y < 10; y++)
            if (y != 5)
                _room.AddFloorItem(100 + y, 5, y, canWalk: false);
    }

    private IEnumerable<string> StatesShown() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == GATE)
            .Select(x => ((StringStuffSnapshot)x.StuffData).Data[GuildFurnitureData.STATE_SLOT]);
}
