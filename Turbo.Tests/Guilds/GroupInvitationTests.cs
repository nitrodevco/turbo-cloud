using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Guilds;
using Turbo.Guilds.Configuration;
using Turbo.Guilds.Grains;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Users;
using Turbo.Players.Grains.Messenger;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Grains;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots.Messenger;
using Turbo.Primitives.Players.Snapshots.Settings;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Guilds;

/// <summary>
/// Group invitations (client build 140): the numbers are the client's own texts
/// (<c>groups.result.&lt;n&gt;</c>, <c>groups.invite_friends.result.&lt;n&gt;</c>), so each rule
/// is asserted by the answer it gives. Before, there were none and the packets went unanswered.
/// </summary>
public sealed class GroupInvitationTests : IDisposable
{
    private const int GROUP = 10;
    private const int OTHER_GROUP = 11;
    private const int HOMEROOM = 9;
    private const int OWNER = 1;
    private const int MEMBER = 2;
    private const int ADMIN = 3;
    private const int CAROL = 4;
    private const int DAVE = 5;

    private static readonly int[] Players = [OWNER, MEMBER, ADMIN, CAROL, DAVE];

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly ManualTimeProvider _clock = new();

    private GuildInvitationModeType _mode = GuildInvitationModeType.Friends;
    private bool _isFriend = true;
    private bool _hasRelationship;
    private GuildConfig _config = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GroupInvitationTests()
    {
        _fakes.Handlers["GetEditorDataAsync"] = _ =>
            Task.FromResult(
                new GuildEditorDataSnapshot
                {
                    BaseParts = [],
                    SymbolParts = [],
                    BadgeColors = [],
                    PrimaryColors = [],
                    SecondaryColors = [],
                }
            );
        _fakes.Handlers["GetPlayerNameAsync"] = _ => Task.FromResult("the inviter");
        _fakes.Handlers["GetProfileRelationAsync"] = _ =>
            Task.FromResult(
                new MessengerProfileRelationSnapshot
                {
                    FriendCount = 1,
                    IsFriend = _isFriend,
                    IsFriendRequestSent = false,
                    HasRelationshipStatus = _hasRelationship,
                }
            );
        _fakes.Handlers["GetSettingsAsync"] = _ =>
            Task.FromResult(
                (PlayerSettingsSnapshot)
                    RuntimeHelpers.GetUninitializedObject(typeof(PlayerSettingsSnapshot)) with
                {
                    GroupInvitationMode = _mode,
                }
            );
        _fakes.Handlers["GetMembershipsAsync"] = _ =>
            Task.FromResult(ImmutableArray<GuildInfoSnapshot>.Empty);
        _fakes.Handlers["GetSummaryAsync"] = _ =>
            Task.FromResult(
                new RoomSummarySnapshot
                {
                    RoomId = HOMEROOM,
                    Name = "homeroom",
                    Description = string.Empty,
                    OwnerId = OWNER,
                    OwnerName = "owner",
                    Population = 0,
                    LastUpdatedUtc = DateTime.UtcNow,
                }
            );

        foreach (var id in Players)
            _db.Insert(
                new PlayerEntity
                {
                    Id = id,
                    Name = $"player {id}",
                    Figure = "hd-180-1",
                    Gender = AvatarGenderType.Male,
                    PlayerStatus = PlayerStatusType.Offline,
                }
            );

        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );

        foreach (var (group, room) in new[] { (GROUP, HOMEROOM), (OTHER_GROUP, HOMEROOM + 1) })
        {
            _db.Insert(Room(room));
            _db.Insert(
                new GuildEntity
                {
                    Id = group,
                    Name = $"group {group}",
                    Description = "words",
                    BadgeCode = "b05114s19134",
                    PrimaryColorId = 1,
                    SecondaryColorId = 1,
                    GuildType = GuildType.Exclusive,
                    RightsLevel = GuildRightsLevel.Admins,
                    PlayerEntityId = OWNER,
                    RoomEntityId = room,
                }
            );
            _db.Insert(Membership(group * 10, group, OWNER, GuildMemberRank.Owner));
        }

        _db.Insert(Membership(1, GROUP, MEMBER, GuildMemberRank.Member));
        _db.Insert(Membership(2, GROUP, ADMIN, GuildMemberRank.Admin));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task An_invited_friend_is_told_of_the_group_and_who_invited_them()
    {
        var group = await GroupAsync();

        (await InviteAsync(group, OWNER, CAROL)).Should().Be(GuildInvitationResultType.Success);

        var row = Rows().Should().ContainSingle().Subject;
        (row.GuildEntityId, row.PlayerEntityId, row.InviterEntityId)
            .Should()
            .Be((GROUP, CAROL, OWNER));

        var told = _fakes
            .SentToPlayer<GroupInvitationUpdateMessageComposer>(CAROL)
            .Should()
            .ContainSingle()
            .Subject;
        told.ChangeType.Should().Be(GuildInvitationChangeType.Added);
        told.InvitationId.Should().Be(row.Id);
        told.PendingCount.Should().Be(1);
        told.RoomId.Value.Should().Be(0, "it does not come from a room");
        told.InviterId.Value.Should().Be(OWNER);
        told.InviterName.Should().Be("the inviter");
        told.Guild!.MemberCount.Should().Be(3);
        told.Guild.Role.Should().Be(GuildOverviewRoleType.None);
    }

    [Theory]
    [InlineData(MEMBER, GuildType.Regular, GuildInvitationResultType.NotAllowed)]
    [InlineData(DAVE, GuildType.Regular, GuildInvitationResultType.NotAllowed)]
    [InlineData(ADMIN, GuildType.Regular, GuildInvitationResultType.Success)]
    [InlineData(ADMIN, GuildType.Private, GuildInvitationResultType.OwnerOnly)]
    [InlineData(OWNER, GuildType.Private, GuildInvitationResultType.Success)]
    public async Task Who_may_invite(int actor, GuildType type, GuildInvitationResultType expected)
    {
        await SetTypeAsync(type);

        (await InviteAsync(await GroupAsync(), actor, CAROL)).Should().Be(expected);
        Rows().Should().HaveCount(expected == GuildInvitationResultType.Success ? 1 : 0);
    }

    [Fact]
    public async Task Nobody_is_invited_twice_or_to_a_group_they_are_in_or_by_themselves()
    {
        var group = await GroupAsync();

        await InviteAsync(group, OWNER, CAROL);

        (await InviteAsync(group, ADMIN, CAROL))
            .Should()
            .Be(GuildInvitationResultType.AlreadyInvited);
        (await InviteAsync(group, OWNER, MEMBER))
            .Should()
            .Be(GuildInvitationResultType.AlreadyMember);
        (await InviteAsync(group, OWNER, OWNER))
            .Should()
            .Be(GuildInvitationResultType.InvalidRequest);
        Rows().Should().ContainSingle();
    }

    // "You can always be invited to a group room you're currently in, or by Wired systems"
    // (groups.settings.exception).
    [Theory]
    [InlineData(GuildInvitationModeType.Friends, true, false, GuildInvitationResultType.Success)]
    [InlineData(
        GuildInvitationModeType.Friends,
        false,
        false,
        GuildInvitationResultType.NotAFriend
    )]
    [InlineData(
        GuildInvitationModeType.RelationshipStatus,
        true,
        false,
        GuildInvitationResultType.RefusedBySettings
    )]
    [InlineData(
        GuildInvitationModeType.RelationshipStatus,
        true,
        true,
        GuildInvitationResultType.Success
    )]
    [InlineData(
        GuildInvitationModeType.Nobody,
        true,
        true,
        GuildInvitationResultType.RefusedBySettings
    )]
    public async Task The_settings_decide_from_the_friends_window_but_not_in_the_homeroom(
        GuildInvitationModeType mode,
        bool isFriend,
        bool hasRelationship,
        GuildInvitationResultType fromFriends
    )
    {
        (_mode, _isFriend, _hasRelationship) = (mode, isFriend, hasRelationship);
        var group = await GroupAsync();

        (await InviteAsync(group, OWNER, CAROL)).Should().Be(fromFriends);
        (await InviteAsync(group, OWNER, DAVE, GuildInvitationSourceType.Homeroom))
            .Should()
            .Be(GuildInvitationResultType.Success);
        _fakes
            .SentToPlayer<GroupInvitationUpdateMessageComposer>(DAVE)
            .Should()
            .ContainSingle()
            .Which.RoomId.Value.Should()
            .Be(HOMEROOM, "the popup can be silenced by room");
    }

    [Theory]
    [InlineData(OWNER)]
    [InlineData(CAROL)]
    public async Task A_block_either_way_refuses_the_invitation_in_the_homeroom_too(int blocker)
    {
        _fakes.Handlers["IsBlockingAsync"] = call =>
            Task.FromResult(Convert.ToInt32(call.Key) == blocker);
        var group = await GroupAsync();

        (await InviteAsync(group, OWNER, CAROL))
            .Should()
            .Be(GuildInvitationResultType.BlockedByUser);
        (await InviteAsync(group, OWNER, CAROL, GuildInvitationSourceType.Homeroom))
            .Should()
            .Be(GuildInvitationResultType.BlockedByUser);
    }

    [Fact]
    public async Task A_full_group_invites_nobody_and_keeps_the_invitations_it_sent()
    {
        await SetTypeAsync(GuildType.Regular);
        await InviteAsync(await GroupAsync(), OWNER, CAROL);

        _config = new GuildConfig { RegularGuildMembersMax = 3 };
        var full = await GroupAsync();

        (await InviteAsync(full, OWNER, DAVE)).Should().Be(GuildInvitationResultType.GroupFull);

        var accepted = await full.AcceptInvitationAsync(CAROL, Rows().Single().Id, Ct);

        accepted.Result.Should().Be(GuildInvitationResultType.GroupFull);
        accepted.StillPending.Should().BeTrue("they can try accepting it later");
        Rows().Should().ContainSingle();
    }

    [Theory]
    [InlineData(false, GuildInvitationResultType.MembershipAllowanceReached)]
    [InlineData(true, GuildInvitationResultType.MembershipLimitReached)]
    public async Task A_player_in_as_many_groups_as_they_may_be_is_not_invited(
        bool hasClub,
        GuildInvitationResultType expected
    )
    {
        _fakes.Handlers["GetMembershipCountAsync"] = _ => Task.FromResult(400);
        _fakes.Handlers["HasActiveAsync"] = _ => Task.FromResult(hasClub);

        (await InviteAsync(await GroupAsync(), OWNER, CAROL)).Should().Be(expected);
    }

    [Fact]
    public async Task Too_many_invitations_in_the_window_are_refused_until_it_passes()
    {
        _config = new GuildConfig { InvitationsMaxPerWindow = 1 };
        var group = await GroupAsync();

        (await InviteAsync(group, OWNER, CAROL)).Should().Be(GuildInvitationResultType.Success);
        (await InviteAsync(group, OWNER, DAVE))
            .Should()
            .Be(GuildInvitationResultType.TooManyInvitations);

        _clock.AdvanceMs(_config.InvitationSendWindowMs);

        (await InviteAsync(group, OWNER, DAVE)).Should().Be(GuildInvitationResultType.Success);
    }

    [Fact]
    public async Task A_player_with_too_many_open_invitations_gets_no_more()
    {
        _config = new GuildConfig { OpenInvitationsMax = 1 };

        await InviteAsync(await GroupAsync(OTHER_GROUP), OWNER, CAROL);

        (await InviteAsync(await GroupAsync(), OWNER, CAROL))
            .Should()
            .Be(GuildInvitationResultType.TooManyInvitations);
    }

    [Theory]
    [InlineData(GuildType.Exclusive)]
    [InlineData(GuildType.Private)]
    public async Task Accepting_makes_a_member_whatever_the_groups_type(GuildType type)
    {
        await SetTypeAsync(type);
        await InviteAsync(await GroupAsync(), OWNER, CAROL);

        await AnswerAsync(CAROL, Rows().Single().Id, GuildInvitationActionType.Accept);

        RankOf(GROUP, CAROL).Should().Be(GuildMemberRank.Member);
        Rows().Should().BeEmpty();

        var answer = _fakes
            .Sent<GroupInvitationActionResultMessageComposer>(SendRoute.Session)
            .Should()
            .ContainSingle()
            .Subject;
        answer.Result.Should().Be(GuildInvitationResultType.Success);
        answer.StillPending.Should().BeFalse();
        answer.PendingCount.Should().Be(0);
        answer.Guild!.Role.Should().Be(GuildOverviewRoleType.Member);
        answer.Guild.MemberCount.Should().Be(4);
        _fakes.Sent<GuildMembershipsMessageComposer>(SendRoute.Session).Should().ContainSingle();
    }

    [Fact]
    public async Task Somebody_elses_invitation_cannot_be_answered()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        var id = Rows().Single().Id;

        await AnswerAsync(DAVE, id, GuildInvitationActionType.Accept);
        await AnswerAsync(DAVE, id, GuildInvitationActionType.Reject);

        _fakes
            .Sent<GroupInvitationActionResultMessageComposer>(SendRoute.Session)
            .Should()
            .HaveCount(2)
            .And.OnlyContain(x => x.Result == GuildInvitationResultType.Unavailable);
        (await group.AcceptInvitationAsync(DAVE, id, Ct))
            .Result.Should()
            .Be(GuildInvitationResultType.Unavailable);
        RankOf(GROUP, DAVE).Should().BeNull();
        Rows().Should().ContainSingle();
    }

    [Fact]
    public async Task An_answer_the_client_never_sends_changes_nothing()
    {
        await InviteAsync(await GroupAsync(), OWNER, CAROL);

        await AnswerAsync(CAROL, Rows().Single().Id, GuildInvitationActionType.Cancel);

        _fakes
            .Sent<GroupInvitationActionResultMessageComposer>(SendRoute.Session)
            .Single()
            .Result.Should()
            .Be(GuildInvitationResultType.InvalidRequest);
        Rows().Should().ContainSingle();
    }

    [Fact]
    public async Task Rejecting_drops_the_invitation_and_makes_nobody_a_member()
    {
        await InviteAsync(await GroupAsync(), OWNER, CAROL);

        await AnswerAsync(CAROL, Rows().Single().Id, GuildInvitationActionType.Reject);

        Rows().Should().BeEmpty();
        RankOf(GROUP, CAROL).Should().BeNull();
    }

    [Fact]
    public async Task Rejecting_all_drops_the_players_own_and_nobody_elses()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        await InviteAsync(group, OWNER, DAVE);
        await InviteAsync(await GroupAsync(OTHER_GROUP), OWNER, CAROL);

        await new RejectAllGroupInvitationsMessageHandler(
            _fakes.Create<IGrainFactory>()
        ).HandleAsync(new(), Context(CAROL), Ct);

        Rows().Should().ContainSingle().Which.PlayerEntityId.Should().Be(DAVE);
        var answer = _fakes
            .Sent<GroupInvitationActionResultMessageComposer>(SendRoute.Session)
            .Single();
        answer.Action.Should().Be(GuildInvitationActionType.RejectAll);
        answer.PendingCount.Should().Be(0);
    }

    [Fact]
    public async Task The_owner_and_admins_cancel_and_the_invited_player_is_told()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        var id = Rows().Single().Id;

        (await group.CancelInvitationAsync(MEMBER, id, Ct))
            .Result.Should()
            .Be(GuildInvitationResultType.NotAllowed);
        (await (await GroupAsync(OTHER_GROUP)).CancelInvitationAsync(OWNER, id, Ct))
            .Result.Should()
            .Be(GuildInvitationResultType.Unavailable, "it is another group's");
        Rows().Should().ContainSingle();

        (await group.CancelInvitationAsync(ADMIN, id, Ct))
            .Result.Should()
            .Be(GuildInvitationResultType.Success);
        Rows().Should().BeEmpty();
        Removed(CAROL).Should().Equal((id, 0));
    }

    [Fact]
    public async Task Getting_in_another_way_leaves_no_invitation()
    {
        await SetTypeAsync(GuildType.Regular);
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        var id = Rows().Single().Id;

        await group.JoinAsync(CAROL, Ct);

        Rows().Should().BeEmpty();
        Removed(CAROL).Should().Equal((id, 0));
    }

    [Fact]
    public async Task Approving_every_request_leaves_those_players_no_invitation()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        await group.JoinAsync(CAROL, Ct);
        Rows().Should().ContainSingle("asking to join is not being in the group");

        await group.ApproveAllRequestsAsync(OWNER, Ct);

        RankOf(GROUP, CAROL).Should().Be(GuildMemberRank.Member);
        Rows().Should().BeEmpty();
    }

    [Fact]
    public async Task A_requester_blocked_from_the_group_loses_the_invitation()
    {
        _config = new GuildConfig { BlockingEnabled = true };
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        await group.JoinAsync(CAROL, Ct);

        await group.KickAsync(OWNER, CAROL, true, Ct);

        Rows().Should().BeEmpty();
        (await InviteAsync(group, OWNER, CAROL)).Should().Be(GuildInvitationResultType.Unavailable);
    }

    [Fact]
    public async Task Deleting_the_group_takes_its_invitations_and_tells_the_invited()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);
        await InviteAsync(await GroupAsync(OTHER_GROUP), OWNER, CAROL);
        var id = Rows().Single(x => x.GuildEntityId == GROUP).Id;

        (await group.StaffDeleteAsync(OWNER, Ct)).Should().BeTrue();

        Rows().Should().ContainSingle().Which.GuildEntityId.Should().Be(OTHER_GROUP);
        Removed(CAROL).Should().Equal((id, 1));
    }

    [Fact]
    public async Task A_block_between_the_two_drops_what_that_player_sent()
    {
        await InviteAsync(await GroupAsync(), ADMIN, CAROL);
        await InviteAsync(await GroupAsync(OTHER_GROUP), OWNER, CAROL);

        await Invitations(CAROL).RemoveFromInviterAsync(ADMIN, Ct);

        Rows().Should().ContainSingle().Which.InviterEntityId.Should().Be(OWNER);
    }

    [Fact]
    public async Task Blocking_somebody_in_the_messenger_drops_the_invitations_between_the_two()
    {
        await InviteAsync(await GroupAsync(), OWNER, CAROL);
        await InviteAsync(await GroupAsync(OTHER_GROUP), OWNER, DAVE);

        // The inviter blocks one of the two they invited.
        await GrainHarness
            .Create<PlayerMessengerGrain>(_fakes, _db, OWNER)
            .BlockPlayerAsync(CAROL, Ct);

        Rows().Should().ContainSingle().Which.PlayerEntityId.Should().Be(DAVE);
    }

    [Fact]
    public async Task Wired_invites_whatever_the_settings_say_and_names_nobody()
    {
        _mode = GuildInvitationModeType.Nobody;
        await GroupAsync();
        var wired = new GuildInvitationWiredGateway(_fakes.Create<IGrainFactory>());
        var group = GuildId.Parse(GROUP);

        (await wired.InviteByWiredAsync(group, CAROL, 77, Ct)).Should().BeTrue();
        (await wired.InviteByWiredAsync(group, CAROL, 77, Ct)).Should().BeFalse("invited already");
        (await wired.InviteByWiredAsync(group, MEMBER, 77, Ct)).Should().BeFalse("a member");

        Rows().Should().ContainSingle().Which.InviterEntityId.Should().BeNull();
        var told = _fakes.SentToPlayer<GroupInvitationUpdateMessageComposer>(CAROL).Single();
        (told.InviterId.Value, told.InviterName, told.RoomId.Value)
            .Should()
            .Be((0, string.Empty, 77));
    }

    [Fact]
    public async Task Wired_invites_one_player_only_so_often_a_minute()
    {
        _config = new GuildConfig { WiredInvitationsMaxPerMinute = 1 };
        var group = await GroupAsync();

        (await group.InviteByWiredAsync(CAROL, HOMEROOM, Ct)).Should().BeTrue();
        await Invitations(CAROL).RemoveAllAsync(Ct);
        (await group.InviteByWiredAsync(CAROL, HOMEROOM, Ct)).Should().BeFalse();

        _clock.AdvanceMs(60_000);

        (await group.InviteByWiredAsync(CAROL, HOMEROOM, Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task Wired_takes_a_member_out_but_never_the_owner()
    {
        await GroupAsync();
        var wired = new GuildInvitationWiredGateway(_fakes.Create<IGrainFactory>());
        var group = GuildId.Parse(GROUP);

        (await wired.RemoveByWiredAsync(group, MEMBER, false, Ct)).Should().BeTrue();
        (await wired.RemoveByWiredAsync(group, OWNER, true, Ct)).Should().BeFalse();

        RankOf(GROUP, MEMBER).Should().BeNull();
        RankOf(GROUP, OWNER).Should().Be(GuildMemberRank.Owner);
    }

    [Fact]
    public async Task Wired_cancels_an_open_invitation_only_when_asked_to()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);

        (await group.RemoveByWiredAsync(CAROL, false, Ct)).Should().BeFalse();
        Rows().Should().ContainSingle();

        (await group.RemoveByWiredAsync(CAROL, true, Ct)).Should().BeTrue();
        Rows().Should().BeEmpty();
    }

    [Fact]
    public async Task The_invited_list_is_for_those_who_manage_the_group()
    {
        var group = await GroupAsync();
        await InviteAsync(group, OWNER, CAROL);

        var managed = await InvitedPageAsync(group, ADMIN);
        var asMember = await InvitedPageAsync(group, MEMBER);

        managed.TotalEntries.Should().Be(1);
        var row = managed.Members.Should().ContainSingle().Subject;
        (row.Rank, row.PlayerId.Value, row.InvitationId)
            .Should()
            .Be((GuildMemberRank.Invited, CAROL, Rows().Single().Id));
        asMember.SearchType.Should().Be(GuildMemberSearchType.All);
        asMember.Members.Should().NotContain(x => x.Rank == GuildMemberRank.Invited);
    }

    [Theory]
    [InlineData(true, HOMEROOM, GuildInvitationResultType.Success)]
    [InlineData(true, 500, GuildInvitationResultType.Unavailable)]
    [InlineData(false, HOMEROOM, GuildInvitationResultType.UnavailableInRoom)]
    public async Task The_info_stand_invites_somebody_in_the_same_homeroom(
        bool isHomeroom,
        int carolsRoom,
        GuildInvitationResultType expected
    )
    {
        var guild = (await (await GroupAsync()).GetSnapshotAsync(Ct))!;
        _fakes.Handlers["GetGuildOfRoomAsync"] = _ =>
            Task.FromResult<GuildSummarySnapshot?>(isHomeroom ? guild : null);
        _fakes.Handlers["GetActiveRoomAsync"] = _ =>
            Task.FromResult(
                new RoomPointerSnapshot { RoomId = carolsRoom, ActiveSinceUtc = DateTime.UtcNow }
            );

        await new InviteRoomUserToGroupMessageHandler(_fakes.Create<IGrainFactory>()).HandleAsync(
            new() { PlayerId = CAROL },
            Context(OWNER, HOMEROOM),
            Ct
        );

        var answer = _fakes.Sent<GroupInviteResultMessageComposer>(SendRoute.Session).Single();
        (answer.PlayerId.Value, answer.Result).Should().Be((CAROL, expected));
    }

    [Fact]
    public async Task The_groups_window_lists_invitations_memberships_and_new_groups()
    {
        await InviteAsync(await GroupAsync(), OWNER, CAROL);
        await SetTypeAsync(GuildType.Private, OTHER_GROUP);

        var invitation = (await OverviewAsync(CAROL, GuildOverviewCategoryType.Invitations))!
            .Entries.Should()
            .ContainSingle()
            .Subject;
        (invitation.InvitationId, invitation.InviterId.Value, invitation.InviterName)
            .Should()
            .Be((Rows().Single().Id, OWNER, "player 1"));

        (await OverviewAsync(OWNER, GuildOverviewCategoryType.Owned))!.TotalEntries.Should().Be(2);
        (await OverviewAsync(OWNER, GuildOverviewCategoryType.All, " 11 "))!
            .Entries.Should()
            .ContainSingle()
            .Which.Guild.GuildId.Value.Should()
            .Be(OTHER_GROUP);
        (await OverviewAsync(ADMIN, GuildOverviewCategoryType.Administrated))!
            .Entries.Single()
            .Guild.Role.Should()
            .Be(GuildOverviewRoleType.Admin);
        (await OverviewAsync(CAROL, GuildOverviewCategoryType.New))!
            .Entries.Select(x => x.Guild.GuildId.Value)
            .Should()
            .Equal([GROUP], "nobody can join a private group");
    }

    [Fact]
    public async Task A_page_of_the_groups_window_the_hotel_does_not_answer_is_none()
    {
        (await OverviewAsync(CAROL, GuildOverviewCategoryType.All, size: 101)).Should().BeNull();
        (await OverviewAsync(CAROL, GuildOverviewCategoryType.All, size: 0)).Should().BeNull();
        (await OverviewAsync(CAROL, GuildOverviewCategoryType.All, page: -1)).Should().BeNull();
        (await OverviewAsync(CAROL, (GuildOverviewCategoryType)6)).Should().BeNull();
    }

    private Task<GuildOverviewPageSnapshot?> OverviewAsync(
        int player,
        GuildOverviewCategoryType category,
        string query = "",
        int page = 0,
        int size = 100
    ) =>
        new GuildOverviewService(
            _db,
            Options.Create(_config),
            _fakes.Create<IGrainFactory>()
        ).GetPageAsync(player, category, page, size, query, Ct);

    private static async Task<GuildMemberPageSnapshot> InvitedPageAsync(
        IGuildGrain group,
        int viewer
    ) =>
        (
            await group.GetMembersPageAsync(
                viewer,
                0,
                string.Empty,
                GuildMemberSearchType.Invited,
                Ct
            )
        )!;

    private static Task<GuildInvitationResultType> InviteAsync(
        IGuildGrain group,
        int actor,
        int target,
        GuildInvitationSourceType source = GuildInvitationSourceType.FriendsWindow
    ) => group.InviteAsync(actor, target, source, Ct);

    private async Task AnswerAsync(int player, int id, GuildInvitationActionType response) =>
        await new RespondGroupInvitationMessageHandler(_fakes.Create<IGrainFactory>()).HandleAsync(
            new() { InvitationId = id, Response = response },
            Context(player),
            Ct
        );

    private MessageContext Context(int player, int room = -1) =>
        new(_fakes.Create<ISessionContext>(), player, room);

    private List<GuildInvitationEntity> Rows()
    {
        using var dbCtx = _db.CreateDbContext();

        return [.. dbCtx.GuildInvitations.OrderBy(x => x.Id)];
    }

    private GuildMemberRank? RankOf(int group, int player)
    {
        using var dbCtx = _db.CreateDbContext();

        return dbCtx
            .GuildMembers.SingleOrDefault(x =>
                x.GuildEntityId == group && x.PlayerEntityId == player
            )
            ?.Rank;
    }

    private IEnumerable<(int InvitationId, int PendingCount)> Removed(int player) =>
        _fakes
            .SentToPlayer<GroupInvitationUpdateMessageComposer>(player)
            .Where(x => x.ChangeType == GuildInvitationChangeType.Removed)
            .Select(x => (x.InvitationId, x.PendingCount));

    private async Task SetTypeAsync(GuildType type, int group = GROUP)
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        dbCtx.Guilds.Single(x => x.Id == group).GuildType = type;
        await dbCtx.SaveChangesAsync(Ct);
    }

    /// <summary>The group's grain as it loads now, beside every player's own invitations.</summary>
    private async Task<IGuildGrain> GroupAsync(int group = GROUP)
    {
        foreach (var player in Players)
            Invitations(player);

        var grain = GrainHarness.Create<GuildGrain>(_fakes, _db);
        GrainHarness.Replace(grain, new GuildLiveState { GuildId = new GuildId(group) });
        GrainHarness.Replace(grain, _config);
        await ((Grain)grain).OnActivateAsync(Ct);
        _fakes.Instances[(typeof(IGuildGrain), (long)group)] = grain;

        return grain;
    }

    private IPlayerGuildInvitationGrain Invitations(int player) =>
        (IPlayerGuildInvitationGrain)
            _fakes.Instances.GetOrAdd((typeof(IPlayerGuildInvitationGrain), (long)player), _ =>
            {
                var grain = GrainHarness.Create<PlayerGuildInvitationGrain>(_fakes, _db, player);
                GrainHarness.Replace(grain, _config);
                GrainHarness.Replace<TimeProvider>(grain, _clock);

                return grain;
            });

    private static GuildMemberEntity Membership(
        int id,
        int group,
        int player,
        GuildMemberRank rank
    ) =>
        new()
        {
            Id = id,
            GuildEntityId = group,
            PlayerEntityId = player,
            Rank = rank,
            IsFavourite = false,
        };

    private static RoomEntity Room(int id) =>
        new()
        {
            Id = id,
            Name = $"room {id}",
            PlayerEntityId = OWNER,
            RoomModelEntityId = 1,
            DoorMode = RoomDoorModeType.Open,
            UsersNow = 0,
            PlayersMax = 25,
            WallHeight = -1,
            HideWalls = false,
            ThicknessWall = RoomThicknessType.Normal,
            ThicknessFloor = RoomThicknessType.Normal,
            AllowBlocking = false,
            AllowPets = true,
            AllowPetsEat = true,
            TradeType = RoomTradeModeType.Disabled,
            MuteType = ModSettingType.Owner,
            KickType = ModSettingType.Owner,
            BanType = ModSettingType.Owner,
            ChatFloodType = ChatFloodSensitivityType.Minimal,
            PlayerEntity = null!,
            RoomModelEntity = null!,
        };
}
