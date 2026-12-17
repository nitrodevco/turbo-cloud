using FluentAssertions;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Incoming.Preferences;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Protocol;

/// <summary>
/// The group invitation packets as client build 140 reads and writes them: the groups window's
/// page (<c>UnknownClass_633a4b</c>), the answer to an action (<c>UnknownClass_f92907</c>) and an
/// invitation that came or went (<c>UnknownClass_859a3d</c>), each with the group as
/// <c>UnknownClass_a739de</c> reads it, and the composers it sends.
/// </summary>
public sealed class GroupInvitationPacketTests
{
    private static readonly GuildOverviewSnapshot Group = new()
    {
        GuildId = GuildId.Parse(10),
        Name = "name",
        Description = "words",
        BadgeCode = "b05114",
        MemberCount = 42,
        Role = GuildOverviewRoleType.Admin,
        RoomId = 9,
    };

    [Theory]
    [InlineData(GuildOverviewCategoryType.All)]
    [InlineData(GuildOverviewCategoryType.Owned)]
    [InlineData(GuildOverviewCategoryType.Administrated)]
    [InlineData(GuildOverviewCategoryType.Invitations)]
    [InlineData(GuildOverviewCategoryType.Trending)]
    [InlineData(GuildOverviewCategoryType.New)]
    public void A_page_ends_each_group_with_what_its_list_is_about(
        GuildOverviewCategoryType category
    )
    {
        var entry = new GuildOverviewEntrySnapshot
        {
            Guild = Group,
            InvitationId = 7,
            InviterId = 3,
            InviterName = "inviter",
            Score = 5,
            CreatedAt = new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc),
        };
        var packet = PacketHarness.Encode(
            new GroupsOverviewMessageComposer
            {
                RequestId = 1,
                Result = GuildInvitationResultType.Success,
                Category = category,
                PageIndex = 2,
                PageSize = 100,
                Query = "q",
                TotalEntries = 202,
                Entries = [entry, entry],
            }
        );

        packet.Header.Should().Be(7760);
        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((1, 0, (int)category));
        (packet.PopInt(), packet.PopInt(), packet.PopString()).Should().Be((2, 100, "q"));
        (packet.PopInt(), packet.PopInt()).Should().Be((202, 2));

        for (var i = 0; i < 2; i++)
        {
            ReadGroup(packet);

            if (category == GuildOverviewCategoryType.Invitations)
                (packet.PopInt(), packet.PopInt(), packet.PopString())
                    .Should()
                    .Be((7, 3, "inviter"));
            else if (category == GuildOverviewCategoryType.Trending)
                packet.PopInt().Should().Be(5);
            else if (category == GuildOverviewCategoryType.New)
                packet.PopString().Should().NotBeEmpty();
        }

        packet.End.Should().BeTrue();
    }

    [Fact]
    public void An_invitation_that_came_carries_the_room_the_group_and_the_inviter()
    {
        var packet = PacketHarness.Encode(
            new GroupInvitationUpdateMessageComposer
            {
                ChangeType = GuildInvitationChangeType.Added,
                InvitationId = 7,
                GuildId = Group.GuildId,
                PendingCount = 2,
                RoomId = 77,
                Guild = Group,
                InviterId = 3,
                InviterName = "inviter",
            }
        );

        packet.Header.Should().Be(7762);
        (packet.PopInt(), packet.PopInt()).Should().Be((0, 7));
        (packet.PopInt(), packet.PopInt()).Should().Be((10, 2));
        packet.PopInt().Should().Be(77);
        ReadGroup(packet);
        (packet.PopInt(), packet.PopString()).Should().Be((3, "inviter"));
        packet.End.Should().BeTrue();
    }

    [Fact]
    public void An_invitation_that_went_ends_at_the_count()
    {
        var packet = PacketHarness.Encode(
            new GroupInvitationUpdateMessageComposer
            {
                ChangeType = GuildInvitationChangeType.Removed,
                InvitationId = 7,
                GuildId = Group.GuildId,
                PendingCount = 1,
            }
        );

        (packet.PopInt(), packet.PopInt()).Should().Be((1, 7));
        (packet.PopInt(), packet.PopInt()).Should().Be((10, 1));
        packet.End.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_action_result_says_whether_the_count_and_the_group_follow(bool withBoth)
    {
        var packet = PacketHarness.Encode(
            new GroupInvitationActionResultMessageComposer
            {
                InvitationId = 7,
                GuildId = Group.GuildId,
                Action = GuildInvitationActionType.Cancel,
                Result = GuildInvitationResultType.GroupFull,
                StillPending = true,
                PendingCount = withBoth ? 4 : null,
                Guild = withBoth ? Group : null,
            }
        );

        packet.Header.Should().Be(7761);
        (packet.PopInt(), packet.PopInt()).Should().Be((7, 10));
        (packet.PopInt(), packet.PopInt()).Should().Be((2, 4));
        packet.PopBoolean().Should().BeTrue();
        packet.PopBoolean().Should().Be(withBoth);

        if (withBoth)
            packet.PopInt().Should().Be(4);

        packet.PopBoolean().Should().Be(withBoth);

        if (withBoth)
            ReadGroup(packet);

        packet.End.Should().BeTrue();
    }

    [Fact]
    public void The_short_answers()
    {
        var count = PacketHarness.Encode(
            new GroupInvitationCountMessageComposer { PendingCount = 3 }
        );
        var mode = PacketHarness.Encode(
            new GroupInvitationModeMessageComposer
            {
                Result = GuildInvitationResultType.Success,
                Mode = GuildInvitationModeType.Nobody,
            }
        );
        var invited = PacketHarness.Encode(
            new GroupInviteResultMessageComposer
            {
                GuildId = Group.GuildId,
                PlayerId = 4,
                Result = GuildInvitationResultType.AlreadyInvited,
            }
        );

        (count.Header, count.PopInt(), count.End).Should().Be((7763, 3, true));
        (mode.Header, mode.PopInt(), mode.PopInt(), mode.End).Should().Be((7764, 0, 2, true));
        (invited.Header, invited.PopInt(), invited.PopInt(), invited.PopInt(), invited.End)
            .Should()
            .Be((7766, 10, 4, 12, true));
    }

    [Fact]
    public void Only_an_invited_row_of_the_members_window_ends_with_the_invitation()
    {
        ReadMember(GuildMemberRank.Member).End.Should().BeTrue();

        var invited = ReadMember(GuildMemberRank.Invited);
        invited.PopInt().Should().Be(7);
        invited.End.Should().BeTrue();
    }

    [Fact]
    public void What_the_client_sends()
    {
        Parse(7760, w => w.Int(1).Int(3).Int(2).Int(100).String("q"))
            .Should()
            .Be(
                new GetGroupsOverviewMessage
                {
                    RequestId = 1,
                    Category = GuildOverviewCategoryType.Invitations,
                    PageIndex = 2,
                    PageSize = 100,
                    Query = "q",
                }
            );
        Parse(7761, w => w.Int(7).Int(1))
            .Should()
            .Be(
                new RespondGroupInvitationMessage
                {
                    InvitationId = 7,
                    Response = GuildInvitationActionType.Reject,
                }
            );
        Parse(7762, w => w.Int(10).Int(7))
            .Should()
            .Be(
                new CancelGroupInvitationMessage { GuildId = Group.GuildId, InvitationId = 7 },
                "the group comes first"
            );
        Parse(7763, _ => { }).Should().Be(new RejectAllGroupInvitationsMessage());
        Parse(7764, _ => { }).Should().Be(new GetGroupInvitationModeMessage());
        Parse(7765, w => w.Int(1))
            .Should()
            .Be(
                new SetGroupInvitationModeMessage
                {
                    Mode = GuildInvitationModeType.RelationshipStatus,
                }
            );
        Parse(7766, w => w.Int(10).Int(4))
            .Should()
            .Be(new InviteFriendToGroupMessage { GuildId = Group.GuildId, PlayerId = 4 });
        Parse(7767, w => w.Int(4)).Should().Be(new InviteRoomUserToGroupMessage { PlayerId = 4 });
        Parse(7786, w => w.Int(2))
            .Should()
            .Be(new SetKeyboardLayoutMessage { Layout = KeyboardLayoutType.Qwertz });
    }

    private static object Parse(int header, Action<PayloadWriter> write) =>
        PacketHarness.Parse(header, PacketHarness.Payload(write));

    private static ClientPacket ReadMember(GuildMemberRank rank)
    {
        var packet = PacketHarness.Encode(
            new GuildMembershipUpdatedMessageComposer
            {
                GuildId = Group.GuildId,
                Member = new GuildMemberSnapshot
                {
                    Rank = rank,
                    PlayerId = 4,
                    PlayerName = "carol",
                    Figure = "hd-180-1",
                    MemberSince = DateTime.UtcNow,
                    InvitationId = 7,
                },
            }
        );

        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((10, (int)rank, 4));
        packet.PopString().Should().Be("carol");
        packet.PopString().Should().Be("hd-180-1");
        packet.PopString();

        return packet;
    }

    private static void ReadGroup(ClientPacket packet)
    {
        (packet.PopInt(), packet.PopString(), packet.PopString(), packet.PopString())
            .Should()
            .Be((10, "name", "words", "b05114"));
        (packet.PopInt(), packet.PopInt(), packet.PopInt())
            .Should()
            .Be((42, 2, 9), "members, then the viewer's role, then the homeroom");
    }
}
