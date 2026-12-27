using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Enums.Wired;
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
/// client capture of WiredErrorLogs, WIN63-202610121624; 9 to 12
/// WIN63-202612211259). The info popup reads
/// <c>wiredmenu.error_info.&lt;id&gt;</c> (AS3 WiredErrorInfoView), so the ids must be Habbo's. A
/// "write to logs" line belongs to the room's log, not to this list.
/// </summary>
public sealed class WiredMonitorErrorListTests
{
    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();
    private RoomWiredMonitorSystem Monitor => _room.Harness.Module<RoomWiredMonitorSystem>();

    [Fact]
    public void A_quiet_room_lists_every_error_unused()
    {
        var errors = Monitor.GetErrorLogs(_now);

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
                (9, "GROUP_INVITATION_LIMIT", "WARNING"),
                (10, "CAMERA_NOT_CONTROLLED", "WARNING"),
                (11, "CINEMATIC_SPEECH_LIMIT", "WARNING"),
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

        var errors = Monitor.GetErrorLogs(_now);

        errors.Should().HaveCount(WiredErrors.All.Length);
        errors[0].ErrorName.Should().Be("EXECUTION_CAP");
        // Counted once per bubble, one per 20 s while over the cap (official client capture
        // 2026-10-20): the second cancellation right after the first is not counted again.
        errors[0].ThrowCount.Should().Be(1);
        errors[0].MsSinceLastOccurrence.Should().Be(4_000, "the counted one is the first");
        errors.Where((_, i) => i != 0).Should().OnlyContain(x => x.ThrowCount == 0);

        Monitor.ClearErrorLogs();

        Monitor
            .GetErrorLogs(_now)
            .Should()
            .HaveCount(WiredErrors.All.Length)
            .And.OnlyContain(x => x.ThrowCount == 0 && x.MsSinceLastOccurrence == -1);
    }

    // Habbo's room log had "Wired error: TRANSACTION_FAILURE. (usage=0, users=1)" as an error and
    // "Wired warning: CAMERA_NOT_CONTROLLED. (usage=0, users=1)" as a warning, both under
    // "System", as often as the monitor counted them (official client capture 2026-12-25, 17 of
    // 17). Ours wrote no line.
    [Theory]
    [InlineData(
        WiredErrorKind.TransactionFailure,
        WiredLogLevelType.Error,
        "Wired error: TRANSACTION_FAILURE. (usage=0, users=1)"
    )]
    [InlineData(
        WiredErrorKind.CameraNotControlled,
        WiredLogLevelType.Warning,
        "Wired warning: CAMERA_NOT_CONTROLLED. (usage=0, users=1)"
    )]
    public void A_counted_error_writes_a_system_line_in_the_room_log(
        WiredErrorKind kind,
        WiredLogLevelType level,
        string message
    )
    {
        _room.Enter(1, 1, 1);

        Monitor.RecordError(kind, _now);
        Monitor.RecordError(kind, _now + 19_999);
        Lines().Should().Equal((message, (int)level, RoomWiredMonitorSystem.LOG_SOURCE_SYSTEM));

        Monitor.RecordError(kind, _now + 20_000);
        Lines().Should().HaveCount(2);
        Monitor.GetErrorLogs(_now + 20_000)[(int)kind].ThrowCount.Should().Be(2);
    }

    private IEnumerable<(string, int, int)> Lines() =>
        Monitor
            .GetRoomLogPage(1, 20, -1, -1, string.Empty)
            .Entries.Select(x => (x.Message, x.Level, x.Source));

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
