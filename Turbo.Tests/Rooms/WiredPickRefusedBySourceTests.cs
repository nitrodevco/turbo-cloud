using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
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
/// source was.
/// </summary>
public sealed class WiredPickRefusedBySourceTests
{
    private const int BOX = 1;
    private const int CHAIR = 20;

    private readonly WiredRoom _room = new(8, 8);

    [Theory]
    [InlineData("wf_act_adjust_clock", WiredSaveErrors.REQUIRE_COUNTER_FURNI)]
    [InlineData("wf_act_control_clock", WiredSaveErrors.REQUIRE_COUNTER_FURNI)]
    [InlineData("wf_cnd_counter_time_matches", WiredSaveErrors.REQUIRE_COUNTER_FURNI)]
    [InlineData("wf_trg_clock_counter", WiredSaveErrors.REQUIRE_COUNTER_FURNI)]
    [InlineData("wf_trg_click_tile", WiredSaveErrors.REQUIRE_CLICK_TILES)]
    public async Task A_wrong_pick_is_refused_when_the_source_is_the_picked_furni(
        string box,
        string errorKey
    )
    {
        AddBox(box);

        var result = await SaveAsync(box, WiredFurniSourceType.SelectedItems);

        result.IsSaved.Should().BeFalse();
        result.ErrorKey.Should().Be(errorKey);
    }

    [Theory]
    [InlineData("wf_act_adjust_clock")]
    [InlineData("wf_act_control_clock")]
    [InlineData("wf_cnd_counter_time_matches")]
    [InlineData("wf_trg_clock_counter")]
    [InlineData("wf_trg_click_tile")]
    public async Task A_wrong_pick_is_saved_and_kept_when_the_source_is_a_selector(string box)
    {
        var logic = AddBox(box);

        var result = await SaveAsync(box, WiredFurniSourceType.SelectorItems);

        result.IsSaved.Should().BeTrue();
        logic.GetStuffIds().Should().Equal(CHAIR);
    }

    private FurnitureWiredLogic AddBox(string box)
    {
        _room.AddFloorItem(CHAIR, 5, 5);

        return box switch
        {
            "wf_act_adjust_clock" => _room.AddBox<WiredActionAdjustClock>(BOX, 0, 0, box),
            "wf_act_control_clock" => _room.AddBox<WiredActionControlClock>(BOX, 0, 0, box),
            "wf_cnd_counter_time_matches" => _room.AddBox<WiredConditionCounterTimeMatch>(
                BOX,
                0,
                0,
                box
            ),
            "wf_trg_clock_counter" => _room.AddBox<WiredTriggerCounterReachesTime>(BOX, 0, 0, box),
            _ => _room.AddBox<WiredTriggerClickTile>(BOX, 0, 0, box),
        };
    }

    private Task<WiredSaveResult> SaveAsync(string box, WiredFurniSourceType source)
    {
        int[] stuffIds = [CHAIR];
        WiredFurniSourceType[][] sources =
        [
            [source],
        ];

        return box switch
        {
            "wf_act_adjust_clock" => _room.SaveWithResultAsync<UpdateActionMessage>(
                BOX,
                intParams: [0, 0, 0, 0],
                stuffIds: stuffIds,
                furniSources: sources
            ),
            "wf_act_control_clock" => _room.SaveWithResultAsync<UpdateActionMessage>(
                BOX,
                intParams: [0],
                stuffIds: stuffIds,
                furniSources: sources
            ),
            "wf_cnd_counter_time_matches" => _room.SaveWithResultAsync<UpdateConditionMessage>(
                BOX,
                intParams: [0, 0, 0, 0],
                stuffIds: stuffIds,
                furniSources: sources
            ),
            "wf_trg_clock_counter" => _room.SaveWithResultAsync<UpdateTriggerMessage>(
                BOX,
                intParams: [0, 0, 0],
                stuffIds: stuffIds,
                furniSources: sources
            ),
            _ => _room.SaveWithResultAsync<UpdateTriggerMessage>(
                BOX,
                stuffIds: stuffIds,
                furniSources: sources
            ),
        };
    }
}
