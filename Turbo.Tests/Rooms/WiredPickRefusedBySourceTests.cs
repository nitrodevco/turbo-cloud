using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A box that takes one kind of furni refuses a wrong pick only when its source reads the picks
/// (official client capture 2026-12-14, WIRED TEST: Adjust Counter Time, Control Counter, Counter
/// Time Matches, Counter Reaches Set Time and User Clicks Tile, each saved with a chair picked.
/// Source "selector": saved, and the reopened editor lists the chair; source "picked furni":
/// <c>require_counter_furni</c> / <c>require_click_tiles</c>. Adjust Counter Time also saved with
/// the triggering furni and with a signal as source). They used to refuse the pick whatever the
/// source was. The boxes of wired windows do the same with <c>require_ui_furniture</c>, and all of
/// them refuse a pick that is not in the room as a wrong one (official client capture 2026-12-17;
/// the two window conditions and Counter Time Matches are inferred there). A save went through
/// without it.
/// </summary>
public sealed class WiredPickRefusedBySourceTests
{
    private const int BOX = 1;
    private const int CHAIR = 20;
    private const int FIRST_WINDOW = 30;
    private const int MISSING = 123456789;

    private static readonly string[] WINDOWS =
    [
        "wf_ui_notification",
        "wf_ui_warning",
        "wf_ui_confirmation",
        "wf_ui_keyboard",
        "wf_ui_cutscene_options",
    ];

    private readonly WiredRoom _room = new(8, 8);

    public static TheoryData<string, string> Boxes =>
        new()
        {
            { "wf_act_adjust_clock", WiredSaveErrors.REQUIRE_COUNTER_FURNI },
            { "wf_act_control_clock", WiredSaveErrors.REQUIRE_COUNTER_FURNI },
            { "wf_cnd_counter_time_matches", WiredSaveErrors.REQUIRE_COUNTER_FURNI },
            { "wf_trg_clock_counter", WiredSaveErrors.REQUIRE_COUNTER_FURNI },
            { "wf_trg_click_tile", WiredSaveErrors.REQUIRE_CLICK_TILES },
            { "wf_act_send_signal", WiredSaveErrors.REQUIRE_ANTENNA_FURNI },
            { "wf_trg_recv_signal", WiredSaveErrors.REQUIRE_ANTENNA_FURNI },
            { "wf_act_open_ui", WiredSaveErrors.REQUIRE_UI_FURNITURE },
            { "wf_act_close_ui", WiredSaveErrors.REQUIRE_UI_FURNITURE },
            { "wf_cnd_ui_is_open", WiredSaveErrors.REQUIRE_UI_FURNITURE },
            { "wf_cnd_ui_not_open", WiredSaveErrors.REQUIRE_UI_FURNITURE },
            { "wf_trg_ui_input", WiredSaveErrors.REQUIRE_UI_FURNITURE },
            { "wf_trg_ui_closed", WiredSaveErrors.REQUIRE_UI_FURNITURE },
        };

    public static TheoryData<string> WindowBoxes =>
        [
            "wf_act_open_ui",
            "wf_act_close_ui",
            "wf_cnd_ui_is_open",
            "wf_cnd_ui_not_open",
            "wf_trg_ui_input",
            "wf_trg_ui_closed",
        ];

    [Theory]
    [MemberData(nameof(Boxes))]
    public async Task A_wrong_pick_is_refused_when_the_source_is_the_picked_furni(
        string box,
        string errorKey
    )
    {
        AddBox(box);

        var result = await SaveAsync(box, WiredFurniSourceType.SelectedItems, CHAIR);

        result.IsSaved.Should().BeFalse();
        result.ErrorKey.Should().Be(errorKey);
    }

    [Theory]
    [MemberData(nameof(Boxes))]
    public async Task A_pick_that_is_not_in_the_room_is_refused_as_a_wrong_one(
        string box,
        string errorKey
    )
    {
        AddBox(box);

        var result = await SaveAsync(box, WiredFurniSourceType.SelectedItems, MISSING);

        result.IsSaved.Should().BeFalse();
        result.ErrorKey.Should().Be(errorKey);
    }

    [Theory]
    [MemberData(nameof(Boxes))]
    public async Task A_wrong_pick_is_saved_and_kept_when_the_source_is_a_selector(
        string box,
        string errorKey
    )
    {
        var logic = AddBox(box);

        var result = await SaveAsync(box, WiredFurniSourceType.SelectorItems, CHAIR, MISSING);

        result.IsSaved.Should().BeTrue("{0} is for the picked furni only", errorKey);
        logic.GetStuffIds().Should().Equal(CHAIR);
    }

    [Theory]
    [MemberData(nameof(WindowBoxes))]
    public async Task A_window_box_takes_every_kind_of_window_and_nothing_beside_them(string box)
    {
        var logic = AddBox(box);
        var windows = AddWindows();

        (await SaveAsync(box, WiredFurniSourceType.SelectedItems, windows))
            .IsSaved.Should()
            .BeTrue();
        logic.GetStuffIds().Should().Equal(windows);

        foreach (var other in new[] { CHAIR, MISSING, BOX })
        {
            (await SaveAsync(box, WiredFurniSourceType.SelectedItems, windows[0], other))
                .ErrorKey.Should()
                .Be(WiredSaveErrors.REQUIRE_UI_FURNITURE);
            logic.GetStuffIds().Should().Equal(windows, "a refused save changes nothing");
        }
    }

    /// <summary>Move and Rotate, saved with a chair and a furni that is not there: kept the chair.</summary>
    [Fact]
    public async Task A_box_that_takes_any_furni_is_saved_without_the_one_that_is_not_there()
    {
        var logic = _room.AddBox<WiredActionMoveRotateFurni>(BOX, 0, 0, "wf_act_move_rotate");
        var windows = AddWindows();

        _room.AddFloorItem(CHAIR, 5, 5);

        var result = await _room.SaveWithResultAsync<UpdateActionMessage>(
            BOX,
            intParams: [0, 0],
            stuffIds: [CHAIR, MISSING, windows[0]]
        );

        result.IsSaved.Should().BeTrue();
        logic.GetStuffIds().Should().Equal(CHAIR, windows[0]);
    }

    private int[] AddWindows() =>
        [
            .. WINDOWS.Select(
                (name, i) =>
                {
                    var id = FIRST_WINDOW + i;

                    _ = name switch
                    {
                        "wf_ui_notification" => Add<FurnitureWiredUiNotificationLogic>(),
                        "wf_ui_warning" => Add<FurnitureWiredUiWarningLogic>(),
                        "wf_ui_confirmation" => Add<FurnitureWiredUiConfirmationLogic>(),
                        "wf_ui_keyboard" => Add<FurnitureWiredUiKeyboardLogic>(),
                        _ => (FurnitureWiredUiLogic)Add<FurnitureWiredUiCutsceneLogic>(),
                    };

                    return id;

                    FurnitureWiredUiLogic Add<T>()
                        where T : FurnitureWiredUiLogic => _room.AddBox<T>(id, i, 3, name);
                }
            ),
        ];

    private FurnitureWiredLogic AddBox(string box)
    {
        _room.AddFloorItem(CHAIR, 5, 5);

        return box switch
        {
            "wf_act_adjust_clock" => _room.AddBox<WiredActionAdjustClock>(BOX, 0, 0, box),
            "wf_act_control_clock" => _room.AddBox<WiredActionControlClock>(BOX, 0, 0, box),
            "wf_act_send_signal" => _room.AddBox<WiredActionSendSignal>(BOX, 0, 0, box),
            "wf_act_open_ui" => _room.AddBox<WiredActionOpenUi>(BOX, 0, 0, box),
            "wf_act_close_ui" => _room.AddBox<WiredActionCloseUi>(BOX, 0, 0, box),
            "wf_cnd_counter_time_matches" => _room.AddBox<WiredConditionCounterTimeMatch>(
                BOX,
                0,
                0,
                box
            ),
            "wf_cnd_ui_is_open" or "wf_cnd_ui_not_open" => _room.AddBox<WiredConditionUiIsOpen>(
                BOX,
                0,
                0,
                box
            ),
            "wf_trg_clock_counter" => _room.AddBox<WiredTriggerCounterReachesTime>(BOX, 0, 0, box),
            "wf_trg_recv_signal" => _room.AddBox<WiredTriggerReceiveSignal>(BOX, 0, 0, box),
            "wf_trg_ui_input" => _room.AddBox<WiredTriggerUiInput>(BOX, 0, 0, box),
            "wf_trg_ui_closed" => _room.AddBox<WiredTriggerUiClosed>(BOX, 0, 0, box),
            _ => _room.AddBox<WiredTriggerClickTile>(BOX, 0, 0, box),
        };
    }

    private Task<WiredSaveResult> SaveAsync(
        string box,
        WiredFurniSourceType source,
        params int[] stuffIds
    )
    {
        int[] intParams = box switch
        {
            "wf_act_adjust_clock" or "wf_cnd_counter_time_matches" => [0, 0, 0, 0],
            "wf_trg_clock_counter" => [0, 0, 0],
            "wf_act_send_signal" => [0, 0],
            "wf_act_control_clock" => [0],
            "wf_act_open_ui" or "wf_act_close_ui" => [0],
            "wf_cnd_ui_is_open" or "wf_cnd_ui_not_open" => [0],
            _ => [],
        };

        return box[..6] switch
        {
            "wf_act" => SaveAsync<UpdateActionMessage>(),
            "wf_cnd" => SaveAsync<UpdateConditionMessage>(),
            _ => SaveAsync<UpdateTriggerMessage>(),
        };

        Task<WiredSaveResult> SaveAsync<T>()
            where T : UpdateWiredMessage =>
            _room.SaveWithResultAsync<T>(
                BOX,
                intParams: intParams,
                stuffIds: stuffIds,
                furniSources:
                [
                    [source],
                ]
            );
    }
}
