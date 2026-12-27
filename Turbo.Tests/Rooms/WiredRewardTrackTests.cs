using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Quests.Grains;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The Progress Reward Track (Flash <c>ActionTypeCodes.PROGRESS_REWARD_TRACK</c> 58) and Reset
/// Reward Track (<c>RESET_REWARD_TRACK</c> 59) effects, whose editors are in the client but which
/// did nothing on the server.
/// </summary>
public sealed class WiredRewardTrackTests
{
    private const int USER = 5;
    private const int PLAYER = 100 + USER;
    private const int TRIGGER = 2;
    private const int EFFECT = 3;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    [Theory]
    [InlineData(1, 5, true)]
    [InlineData(0, 3, false)]
    public async Task Progress_reward_track_progresses_the_triggering_users_task(
        int add,
        int score,
        bool adds
    )
    {
        _room.AddBox<WiredActionProgressRewardTrack>(EFFECT, 0, 0, "wf_act_progress_reward_track");
        (
            await _room.SaveAsync<UpdateActionMessage>(
                EFFECT,
                intParams: [add, 0, score, 1],
                stringParam: "introduction\tvisit_rooms"
            )
        )
            .Should()
            .BeTrue();

        await ClickAsync();

        var call = _room
            .Harness.Fakes.Log.Of(nameof(IPlayerRewardTrackGrain.ProgressTaskAsync))
            .Should()
            .ContainSingle()
            .Subject;
        call.Key.Should().Be((long)PLAYER);
        call.Args.Take(4).Should().Equal("introduction", "visit_rooms", score, adds);
    }

    [Fact]
    public async Task Reset_reward_track_resets_the_triggering_users_track()
    {
        _room.AddBox<WiredActionResetRewardTrack>(EFFECT, 0, 0, "wf_act_reset_reward_track");
        (await _room.SaveAsync<UpdateActionMessage>(EFFECT, stringParam: "introduction"))
            .Should()
            .BeTrue();

        await ClickAsync();

        var call = _room
            .Harness.Fakes.Log.Of(nameof(IPlayerRewardTrackGrain.ResetTrackAsync))
            .Should()
            .ContainSingle()
            .Subject;
        call.Key.Should().Be((long)PLAYER);
        call.Args[0].Should().Be("introduction");
    }

    // The two together claim a track's prizes over and over, so building wired is not enough.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_staff_save_the_reward_track_boxes(bool isStaff)
    {
        const int OWNER = 1;
        const int RESET = 4;
        var registry = new PermissionRegistry([new CorePermissionNodeSource()]);

        _room.Harness.Fakes.Handlers["get_Current"] = call =>
            call.Interface == typeof(IPermissionRegistryProvider) ? registry : Fakes.NotHandled;
        _room
            .Enter(1, 1, 1, playerId: OWNER)
            .SetPermissions(
                ResolvedPermissionsSnapshot.EMPTY with
                {
                    Granted = isStaff ? [PermissionNodes.Room.CONTROL_ANY] : [],
                }
            );
        _room.AddBox<WiredActionProgressRewardTrack>(EFFECT, 0, 0, "wf_act_progress_reward_track");
        _room.AddBox<WiredActionResetRewardTrack>(RESET, 0, 0, "wf_act_reset_reward_track");

        foreach (var id in new[] { EFFECT, RESET })
            await ((FurnitureWiredLogic)_room.FloorItem(id).Logic).LoadWiredAsync(Ct);

        await SaveAsOwnerAsync(EFFECT, "introduction\tvisit_rooms", [1, 0, 5, 1]);
        await SaveAsOwnerAsync(RESET, "introduction", []);

        TextOf(EFFECT).Should().Be(isStaff ? "introduction\tvisit_rooms" : string.Empty);
        TextOf(RESET).Should().Be(isStaff ? "introduction" : string.Empty);

        async Task SaveAsOwnerAsync(int id, string text, int[] intParams)
        {
            var result = await _room.SaveWithResultAsync<UpdateActionMessage>(
                id,
                intParams: intParams,
                stringParam: text,
                actor: ActionContext.CreateForPlayer((PlayerId)OWNER, (RoomId)1)
            );

            result.IsSaved.Should().Be(isStaff);
        }

        string TextOf(int id) =>
            ((FurnitureWiredLogic)_room.FloorItem(id).Logic).GetSnapshot().StringParam;
    }

    private async Task ClickAsync()
    {
        _room.Enter(USER, 1, 1);
        _room.Enter(6, 3, 3);
        _room.AddBox<WiredTriggerClickUser>(TRIGGER, 0, 0, "wf_trg_click_user");
        (await _room.SaveAsync<UpdateTriggerMessage>(TRIGGER, intParams: [0, 0])).Should().BeTrue();
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
            },
            Ct
        );
        _now += 1_000;
        await Wired.ProcessWiredAsync(_now, dormant: false, Ct);

        await _room.Harness.Room.WiredClickAvatarAsync(
            ActionContext.CreateForPlayer((PlayerId)PLAYER, (RoomId)1),
            6,
            Ct
        );

        for (var i = 0; i < 3; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
