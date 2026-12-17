using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A player walks into a room wearing their favourite group: Habbo's Users message on entry
/// already names it (official client capture, 2026-10-13: <c>groupId 402778</c>,
/// <c>groupName "[HIA] Agent ID V"</c>). Turbo loaded the group only after the avatar had been
/// sent, so everybody - the player included - saw no group badge until it was changed in the room.
/// </summary>
public sealed class FavouriteGroupOnEntryTests
{
    private const int PLAYER = 42;
    private const int GROUP = 901;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_avatar_goes_out_wearing_its_favourite_group_with_the_badge_ahead_of_it()
    {
        var fakes = _room.Harness.Fakes;

        fakes.Handlers["GetFavouriteGuildIdAsync"] = _ =>
            Task.FromResult<GuildId?>(GuildId.Parse(GROUP));
        fakes.Handlers["GetFavouriteGuildStatusAsync"] = _ =>
            Task.FromResult(WornGuildStatus.Admin);
        fakes.Handlers["GetSummaryAsync"] = _ =>
            Task.FromResult<GuildSummarySnapshot?>(
                new GuildSummarySnapshot
                {
                    GuildId = GuildId.Parse(GROUP),
                    Name = "grp e2e",
                    BadgeCode = "b01014",
                    RoomId = 1,
                    OwnerId = PLAYER,
                    PrimaryColorId = 1,
                    SecondaryColorId = 1,
                    PrimaryColor = "ffffff",
                    SecondaryColor = "ffffff",
                    Type = GuildType.Regular,
                    HasForum = false,
                    RightsLevel = GuildRightsLevel.Admins,
                }
            );

        await EnterAsync();

        var sent = _room.Harness.Fakes.SentToRoom<IComposer>().ToList();
        var users = sent.OfType<UsersMessageComposer>().First();
        var avatar = users.Avatars.OfType<RoomPlayerAvatarSnapshot>().Single();

        avatar.GroupId.Should().Be(GROUP);
        avatar.GroupName.Should().Be("grp e2e");
        avatar.GroupStatus.Should().Be(WornGuildStatus.Admin);
        sent.FindIndex(x => x is HabboGroupBadgesMessageComposer)
            .Should()
            .BeInRange(0, sent.IndexOf(users) - 1);
    }

    // What a group gate asks: every group they are in, worn or not.
    [Fact]
    public async Task The_avatar_knows_every_group_its_player_is_a_member_of()
    {
        _room.Harness.Fakes.Handlers["GetMembershipsAsync"] = _ =>
            Task.FromResult<ImmutableArray<GuildInfoSnapshot>>([Member(GROUP), Member(GROUP + 1)]);

        var player = (IRoomPlayer)await EnterAsync();

        player.GuildId.Should().Be(-1, "they wear none");
        player
            .GuildMemberships.Should()
            .BeEquivalentTo([GuildId.Parse(GROUP), GuildId.Parse(GROUP + 1)]);
    }

    private static GuildInfoSnapshot Member(int groupId) =>
        new()
        {
            GroupId = GuildId.Parse(groupId),
            GroupName = "group",
            BadgeCode = "b01014",
            PrimaryColor = "ffffff",
            SecondaryColor = "ffffff",
            Favourite = false,
            OwnerId = 1,
            HasForum = false,
        };

    private Task<IRoomAvatar> EnterAsync()
    {
        var fakes = _room.Harness.Fakes;

        fakes.Handlers["GetResolvedAsync"] = _ =>
            Task.FromResult(ResolvedPermissionsSnapshot.EMPTY);
        fakes.Handlers["CreateAvatarFromPlayerSnapshot"] = call => new RoomPlayerAvatar
        {
            ObjectId = (RoomObjectId)call.Args[0]!,
            PlayerId = ((PlayerSummarySnapshot)call.Args[1]!).PlayerId,
        };

        return _room
            .Harness.Module<RoomAvatarModule>()
            .CreateAvatarFromPlayerAsync(
                ActionContext.CreateForPlayer((PlayerId)PLAYER, (RoomId)1),
                new PlayerSummarySnapshot
                {
                    PlayerId = (PlayerId)PLAYER,
                    Name = "member",
                    Motto = string.Empty,
                    Figure = string.Empty,
                    Gender = default,
                    AchievementScore = 0,
                    BadgesRank = 0,
                    IsOnline = true,
                    CreatedAt = DateTime.UtcNow,
                    LastUpdated = DateTime.UtcNow,
                    RespectPoints = 0,
                    RespectsLeft = 0,
                    PetRespectsLeft = 0,
                    RespectReplenishesLeft = 0,
                },
                new RoomEntrySnapshot { Method = RoomEntryMethodType.Default, TeleportId = 0 },
                Ct
            );
    }
}
