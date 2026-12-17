using FluentAssertions;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What a player is to the group whose homeroom they stand in, which client build 140 keeps from
/// the integer after a user's status: "Invite to group" in the info stand is offered for who is
/// in no such group. It was always 0.
/// </summary>
public sealed class HomeroomStandingTests
{
    private const int OBJECT = 5;
    private static readonly PlayerId Player = 100 + OBJECT;

    private readonly WiredRoom _room = new(8, 8);
    private readonly IRoomPlayer _avatar;

    private GuildMemberRank? _rank;
    private GuildSummarySnapshot? _guild = new()
    {
        GuildId = GuildId.Parse(901),
        Name = "group",
        BadgeCode = "b01014",
        RoomId = 1,
        OwnerId = 1,
        PrimaryColorId = 1,
        SecondaryColorId = 1,
        PrimaryColor = "ffffff",
        SecondaryColor = "ffffff",
        Type = GuildType.Regular,
        HasForum = false,
        RightsLevel = GuildRightsLevel.Admins,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HomeroomStandingTests()
    {
        var registry = new PermissionRegistry([new CorePermissionNodeSource()]);
        var fakes = _room.Harness.Fakes;

        fakes.Handlers["get_Current"] = call =>
            call.Interface == typeof(IPermissionRegistryProvider) ? registry : Fakes.NotHandled;
        fakes.Handlers["GetGuildOfRoomAsync"] = _ => Task.FromResult(_guild);
        fakes.Handlers["GetMemberRankAsync"] = _ => Task.FromResult(_rank);

        _avatar = _room.Enter(OBJECT, 2, 2);
        _avatar.SetPermissions(ResolvedPermissionsSnapshot.EMPTY);
    }

    [Theory]
    [InlineData(GuildMemberRank.Owner, RoomGuildStandingType.Owner)]
    [InlineData(GuildMemberRank.Admin, RoomGuildStandingType.Admin)]
    [InlineData(GuildMemberRank.Member, RoomGuildStandingType.Member)]
    [InlineData(GuildMemberRank.Requested, RoomGuildStandingType.None)]
    [InlineData(GuildMemberRank.Blocked, RoomGuildStandingType.None)]
    public async Task A_rank_the_group_changed_is_their_standing(
        GuildMemberRank rank,
        RoomGuildStandingType standing
    )
    {
        _rank = rank;

        await _room.Harness.Room.RefreshGuildMemberAsync(Player, Ct);

        _avatar.HomeroomStanding.Should().Be(standing);
    }

    [Fact]
    public async Task Leaving_the_group_or_the_group_leaving_the_room_ends_it()
    {
        _rank = GuildMemberRank.Member;
        await _room.Harness.Room.RefreshGuildMemberAsync(Player, Ct);

        _rank = null;
        await _room.Harness.Room.RefreshGuildMemberAsync(Player, Ct);
        _avatar.HomeroomStanding.Should().Be(RoomGuildStandingType.None);

        _rank = GuildMemberRank.Member;
        await _room.Harness.Room.RefreshGuildMemberAsync(Player, Ct);
        _avatar.HomeroomStanding.Should().Be(RoomGuildStandingType.Member);

        _guild = null;
        await _room.Harness.Room.OnGuildDeletedAsync(Ct);
        _avatar.HomeroomStanding.Should().Be(RoomGuildStandingType.None);
    }
}
