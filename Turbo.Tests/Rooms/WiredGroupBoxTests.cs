using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The group boxes keep what Habbo's keep of a save, and wired invites as Habbo's does (official
/// client capture 2026-12-23, WIN63-202612211259: each save below was made on Habbo and the box
/// opened again).
/// </summary>
public sealed class WiredGroupBoxTests
{
    private const int USER = 5;
    private const int BOX = 1;
    private const int GROUP = 297739;

    private readonly WiredStacks _stacks = new();

    private WiredRoom Room => _stacks.Room;

    public WiredGroupBoxTests()
    {
        Room.Enter(USER, 1, 1);
        Room.Harness.State.PlayerIdsWithRights.Add(100 + USER);
        Room.Harness.State.RoomSnapshot = Room.Harness.State.RoomSnapshot with
        {
            WiredModifyPermissionMask = WiredPermissionFlags.Rights,
        };
        Room.Harness.Fakes.Handlers["GetMembershipsAsync"] = _ =>
            Task.FromResult<ImmutableArray<GuildInfoSnapshot>>([
                new GuildInfoSnapshot
                {
                    GroupId = GuildId.Parse(GROUP),
                    GroupName = "My Group",
                    BadgeCode = "b01014",
                    PrimaryColor = "ffffff",
                    SecondaryColor = "ffffff",
                    Favourite = false,
                    OwnerId = 100 + USER,
                    HasForum = false,
                },
            ]);
    }

    /// <summary>The text is a 64-bit number, kept as written plainly, or nothing.</summary>
    public static TheoryData<string, string> GroupTexts =>
        new()
        {
            { "", "" },
            { "297739", "297739" },
            { "007", "7" },
            { "+5", "5" },
            { "-5", "-5" },
            { "99999999999", "99999999999" },
            { "9223372036854775807", "9223372036854775807" },
            { "9223372036854775808", "" },
            { "abc", "" },
            { "12abc", "" },
            { " 297739 ", "" },
            { "1.5", "" },
        };

    [Theory]
    [MemberData(nameof(GroupTexts))]
    public async Task Every_box_that_names_a_group_stores_its_id_as_Habbo_does(
        string sent,
        string stored
    )
    {
        FurnitureWiredLogic trigger = Room.AddBox<WiredTriggerGroupMembership>(
            1,
            1,
            0,
            "wf_trg_group_membership"
        );
        FurnitureWiredLogic condition = Room.AddBox<WiredConditionGroupMember>(
            2,
            2,
            0,
            "wf_cnd_actor_in_group"
        );
        FurnitureWiredLogic selector = Room.AddBox<WiredSelectorEntitiesInGroup>(
            3,
            3,
            0,
            "wf_slc_users_group"
        );

        (await Room.SaveAsync<UpdateTriggerMessage>(1, [0], stringParam: sent)).Should().BeTrue();
        (
            await Room.SaveAsync<UpdateConditionMessage>(
                2,
                definitionSpecifics: [0],
                stringParam: sent
            )
        )
            .Should()
            .BeTrue();
        (
            await Room.SaveAsync<UpdateSelectorMessage>(
                3,
                definitionSpecifics: [false, false],
                stringParam: sent
            )
        )
            .Should()
            .BeTrue();

        new[] { trigger, condition, selector }
            .Select(x => x.GetSnapshot().StringParam)
            .Should()
            .AllBe(stored);
    }

    [Theory]
    [InlineData(new[] { 1 }, 1)]
    [InlineData(new[] { 2 }, 1)]
    [InlineData(new[] { -1 }, 0)]
    [InlineData(new int[0], 0)]
    [InlineData(new[] { 1, 1 }, 1)]
    public async Task The_trigger_pulls_its_side_into_range(int[] sent, int stored)
    {
        var box = Room.AddBox<WiredTriggerGroupMembership>(BOX, 0, 0, "wf_trg_group_membership");

        (await Room.SaveAsync<UpdateTriggerMessage>(BOX, sent)).Should().BeTrue();

        box.GetSnapshot().IntParams.Should().Equal(stored);
    }

    [Theory]
    [InlineData(new[] { GROUP, 0 }, 0)]
    [InlineData(new[] { GROUP, 1 }, 1)]
    [InlineData(new[] { GROUP, 2 }, 1)]
    [InlineData(new[] { GROUP, -1 }, 1)]
    [InlineData(new[] { GROUP }, 0)]
    [InlineData(new[] { GROUP, 1, 5 }, 1)]
    public async Task Remove_from_group_cancels_an_invitation_for_any_value_but_0(
        int[] sent,
        int stored
    )
    {
        var box = Room.AddBox<WiredActionRemoveFromGroup>(BOX, 0, 0, "wf_act_remove_group");

        (await SaveErrorAsync(sent)).Should().BeNull();

        box.GetSnapshot().IntParams.Should().Equal(GROUP, stored);
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 0 })]
    [InlineData(new[] { -1 })]
    [InlineData(new[] { 312808 })]
    public async Task An_invitation_to_a_group_the_saver_does_not_own_is_refused(int[] sent)
    {
        Room.AddBox<WiredActionInviteToGroup>(BOX, 0, 0, "wf_act_invite_group");

        (await SaveErrorAsync(sent)).Should().Be("wiredfurni.error.group_not_owned");
    }

    // Thirteen in 25 seconds to the group's owner sent nothing and left the monitor's count at 0.
    // The three past the limit count once: an error counts once per 20 s (measured on others,
    // WiredMonitorErrorListTests).
    [Theory]
    [InlineData(true, 0, 0)]
    [InlineData(false, 10, 1)]
    public async Task A_member_is_not_invited_and_does_not_count_towards_the_limit(
        bool isMember,
        int invitations,
        int counted
    )
    {
        var fakes = Room.Harness.Fakes;
        fakes.Handlers["InviteByWiredAsync"] = _ => Task.FromResult(true);
        RoomHarness.SetField(
            Room.Harness.Room,
            "_groupInvitations",
            fakes.Create<IGroupInvitationWiredGateway>()
        );
        Room.Avatars[USER].SetGuildMemberships(isMember ? [GuildId.Parse(GROUP)] : []);

        await _stacks.AddTriggerAsync(0, 0);
        Room.AddBox<WiredActionInviteToGroup>(BOX, 0, 0, "wf_act_invite_group");
        (await SaveErrorAsync([GROUP])).Should().BeNull();

        for (var i = 0; i < 13; i++)
            await _stacks.FireAsync(USER);

        fakes.Log.Of("InviteByWiredAsync").Should().HaveCount(invitations);
        _stacks.ErrorCount("GROUP_INVITATION_LIMIT").Should().Be(counted);
    }

    private async Task<string?> SaveErrorAsync(int[] ints)
    {
        var result = await Room.SaveWithResultAsync<UpdateActionMessage>(
            BOX,
            ints,
            definitionSpecifics: [0],
            actor: Room.ContextFor(USER)
        );

        await _stacks.BuildAsync(0, 0);

        return result.IsSaved ? null : result.ErrorKey ?? "refused without an error";
    }
}
