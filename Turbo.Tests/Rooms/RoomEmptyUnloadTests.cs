using System.Reflection;
using FluentAssertions;
using Orleans.Runtime;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// An empty room unloads itself about 35 s after the last user left, as Habbo's does (official
/// client capture 2026-10-24, WIN63-202610201032, wired matrix trigger.3.R4: still loaded 5/5
/// after 12-34 s away, unloaded 4/5 after 36-40 s and 3/3 after 42-49 s), rather than at the
/// room directory's next check, up to five minutes later.
/// </summary>
public sealed class RoomEmptyUnloadTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // trigger.3.R4: never unloaded within 34 s, unloaded after 36.1 s.
    [Fact]
    public async Task An_empty_room_unloads_itself_after_35_seconds()
    {
        var room = new WiredRoom();
        var entered = room.Enter(1, 2, 2);

        await TickForAsync(room, 60_000);
        Deactivations(room).Should().Be(0, "someone is in the room");

        room.Harness.State.AvatarsByObjectId.Remove(entered.ObjectId);
        room.Harness.State.AvatarsByPlayerId.Clear();

        await TickForAsync(room, 34_000);
        Deactivations(room).Should().Be(0, "34 s after the last user left it is still loaded");

        await TickForAsync(room, 2_000);
        Deactivations(room).Should().Be(1, "36 s after the last user left it unloads, once");
    }

    // A counter a Trigger Periodically of a second raised read 10 as its room's last user left and
    // 34 as they came back 24 seconds later (official client capture 2026-12-25, testing123).
    [Fact]
    public async Task A_periodic_trigger_begins_with_the_first_user_and_goes_on_after_the_last_until_the_room_unloads()
    {
        const int PERIODIC = 30;
        const int TOGGLE = 31;
        const int LAMP = 32;

        var room = new WiredRoom(8, 8);
        var flips = 0;

        room.AddBox<WiredTriggerPeriodically>(PERIODIC, 5, 5, "wf_trg_periodically");
        room.AddBox<WiredActionToggleItemState>(TOGGLE, 5, 5, "wf_act_toggle_state");
        room.AddFloorItem(LAMP, 6, 6, totalStates: 2);
        (await room.SaveAsync<UpdateTriggerMessage>(PERIODIC, intParams: [2])).Should().BeTrue();
        (
            await room.SaveAsync<UpdateActionMessage>(
                TOGGLE,
                intParams: [0],
                stuffIds: [LAMP],
                definitionSpecifics: [0],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        await CountAsync(5_000);
        flips.Should().Be(0, "nobody has been in the room yet");

        var entered = room.Enter(1, 2, 2);
        await CountAsync(10_000);
        flips.Should().BeInRange(9, 11);

        room.Harness.State.AvatarsByObjectId.Remove(entered.ObjectId);
        room.Harness.State.AvatarsByPlayerId.Clear();
        flips = 0;
        await CountAsync(24_000);
        flips.Should().Be(24, "it goes on in the empty room");

        async Task CountAsync(int forMs)
        {
            for (var elapsed = 0; elapsed < forMs; elapsed += 500)
            {
                var before = room.FloorItem(LAMP).Logic.GetState();

                await TickForAsync(room, 500);

                if (room.FloorItem(LAMP).Logic.GetState() != before)
                    flips++;
            }
        }
    }

    private static int Deactivations(WiredRoom room) =>
        room.Harness.Fakes.Log.Calls.Count(x =>
            x.Interface == typeof(IGrainRuntime)
            && x.Method == nameof(IGrainRuntime.DeactivateOnIdle)
        );

    // The room's own tick, every avatar tick, which is the pace of a dormant room.
    private static async Task TickForAsync(WiredRoom room, int forMs)
    {
        var tick = typeof(RoomGrain).GetMethod(
            "ProcessRoomTickAsync",
            BindingFlags.Instance | BindingFlags.NonPublic
        )!;

        for (var elapsed = 0; elapsed < forMs; elapsed += 500)
        {
            room.Harness.Clock.AdvanceMs(500);
            await (Task)tick.Invoke(room.Harness.Room, [Ct])!;
        }
    }
}
