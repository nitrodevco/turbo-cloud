using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The wired monitor's error list is always the same errors, in Habbo's order and with its
/// ids and categories; an unused one has a count of 0 and -1 for its latest occurrence (official
/// client capture of WiredErrorLogs, WIN63-202610121624; 9 to 12 are build 140's, their names
/// inferred). The info popup reads
/// <c>wiredmenu.error_info.&lt;id&gt;</c> (AS3 WiredErrorInfoView), so the ids must be Habbo's. A
/// "write to logs" line belongs to the room's log, not to this list.
/// </summary>
public sealed class WiredMonitorErrorListTests
{
    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    [Fact]
    public void A_quiet_room_lists_every_error_unused()
    {
        var errors = Wired.GetErrorLogs(_now);

        errors
            .Select(x => (x.ErrorId, x.ErrorName, x.Category))
            .Should()
            .Equal(
                (0, "EXECUTION_CAP", "ERROR"),
                (1, "DELAYED_EVENTS_CAP", "ERROR"),
                (2, "EXECUTOR_OVERLOAD", "ERROR"),
                (3, "MARKED_AS_HEAVY", "WARNING"),
                (4, "KILLED", "ERROR"),
                (5, "RECURSION_TIMEOUT", "ERROR"),
                (6, "TOO_MANY_VARIABLES", "ERROR"),
                (7, "TRANSACTION_FAILURE", "ERROR"),
                (8, "PLACEMENT_FAILURE", "ERROR"),
                (8, "VARIABLE_FX_LIMIT", "ERROR"),
                (9, "GROUP_INVITATION_LIMIT", "ERROR"),
                (10, "CAMERA_NOT_CONTROLLED", "ERROR"),
                (11, "CINEMATIC_SPEECH_LIMIT", "ERROR"),
                (12, "TRAX_PACK_NOT_IN_ROOM", "ERROR")
            );
        errors.Should().OnlyContain(x => x.ThrowCount == 0 && x.MsSinceLastOccurrence == -1);
    }

    [Fact]
    public async Task A_cancelled_execution_counts_in_its_row_until_the_list_is_cleared()
    {
        // Any stack run takes this room past its usage cap, so each call is cancelled.
        _room.Harness.Room.UseWiredConfig(
            new WiredConfig
            {
                ExecutionCostCap = 0.5,
                ExecutionCostCapPerOwnerLevel = 0,
                ExecutionCostPerStack = 1,
            }
        );
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
            },
            Ct
        );
        await TickAsync();

        await CallAsync();
        await CallAsync();
        _now += 3_000;

        var errors = Wired.GetErrorLogs(_now);

        errors.Should().HaveCount(WiredErrors.All.Length);
        errors[0].ErrorName.Should().Be("EXECUTION_CAP");
        // Counted once per bubble, one per 20 s while over the cap (official client capture
        // 2026-10-20): the second cancellation right after the first is not counted again.
        errors[0].ThrowCount.Should().Be(1);
        errors[0].MsSinceLastOccurrence.Should().Be(4_000, "the counted one is the first");
        errors.Where((_, i) => i != 0).Should().OnlyContain(x => x.ThrowCount == 0);

        Wired.ClearErrorLogs();

        Wired
            .GetErrorLogs(_now)
            .Should()
            .HaveCount(WiredErrors.All.Length)
            .And.OnlyContain(x => x.ThrowCount == 0 && x.MsSinceLastOccurrence == -1);
    }

    private async Task CallAsync()
    {
        await Wired.OnRoomEventAsync(
            new WiredStackCalledEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
                FurniIds = [],
                AvatarIds = [],
                Depth = 1,
                IsNegative = false,
            },
            Ct
        );

        await TickAsync();
    }

    private async Task TickAsync()
    {
        _now += 1_000;
        await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
    }
}
