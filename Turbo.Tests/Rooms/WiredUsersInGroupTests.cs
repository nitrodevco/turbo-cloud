using System.Runtime.CompilerServices;
using FluentAssertions;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Users in group" saved with no group is the editor's "Current group" (<c>grouptype.0</c>): the
/// room's own group. One user is in group 77 and wears group 88's badge, another is in 88 only; the room's
/// group is 77. Being in the group is what counts (official client capture 2026-12-23).
/// </summary>
public sealed class WiredUsersInGroupTests
{
    private readonly WiredRoom _room = new(8, 8);

    [Fact]
    public async Task Current_group_picks_only_the_rooms_group()
    {
        var ours = _room.Enter(5, 1, 1);
        ours.SetGuildMemberships([new GuildId(77), new GuildId(88)]);
        ours.SetFavouriteGuild(88, WornGuildStatus.Member, "Theirs");
        _room.Enter(6, 2, 2).SetGuildMemberships([new GuildId(88)]);

        var guild = (GuildSummarySnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(GuildSummarySnapshot)) with
        {
            GuildId = new GuildId(77),
        };
        var info = (RoomSnapshot)RuntimeHelpers.GetUninitializedObject(typeof(RoomSnapshot)) with
        {
            RoomId = (RoomId)1,
            OwnerId = (PlayerId)1,
            Guild = guild,
        };
        _room.Harness.State.RoomSnapshot = info;

        var selector = _room.AddBox<WiredSelectorEntitiesInGroup>(2, 0, 0, "wf_slc_users_group");
        (await _room.SaveAsync<UpdateSelectorMessage>(2, definitionSpecifics: [false, false]))
            .Should()
            .BeTrue();

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
        };

        var selected = await selector.SelectAsync(ctx, TestContext.Current.CancellationToken);

        selected.SelectedAvatarIds.Select(x => x.Value).Should().BeEquivalentTo([5]);
    }
}
