using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Change Variable reads its operand's two ints, the high word then the low, whole, as one
/// 64-bit number. The editor writes the high word as the low word's sign, but Habbo took other
/// high words and read them (official lab replay wlab8/0: Set with 2147483647 and -1 held
/// 2^63 - 1, and with -2147483648 and 0 held -2^63); ours read the low word alone. One stack on
/// (0,0): a click on a furni and Change Variable setting a room variable.
/// </summary>
public sealed class WiredChangeVariableOperandTests
{
    private const int USER = 5;
    private const int CLICK_ME = 23;
    private const int VARIABLE = 10;
    private const int TRIGGER = 1;
    private const int CHANGE = 3;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    public WiredChangeVariableOperandTests()
    {
        _room.Enter(USER, 1, 1);
        _room.AddFloorItem(CLICK_ME, 7, 4);
    }

    [Theory]
    [InlineData(2147483647, -1, long.MaxValue)]
    [InlineData(-2147483648, 0, long.MinValue)]
    [InlineData(1, 0, 4294967296L)]
    [InlineData(-1, -5, -5L)]
    [InlineData(0, 7, 7L)]
    public async Task Change_variable_sets_its_operand_as_one_64_bit_number(
        int high,
        int low,
        long held
    )
    {
        var room = _room.AddBox<WiredVariableRoom>(VARIABLE, 4, 4, "wf_var_room");

        (
            await _room.SaveAsync<UpdateVariableMessage>(
                VARIABLE,
                intParams: [(int)WiredAvailabilityType.RoomActive],
                stringParam: "counter"
            )
        )
            .Should()
            .BeTrue();
        await room.LoadWiredAsync(Ct);
        await StartAsync(4, 4);

        var id = room.GetVarSnapshot().VariableId;

        _room.AddBox<WiredTriggerClickFurni>(TRIGGER, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionChangeVariable>(CHANGE, 0, 0, "wf_act_change_var_val");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                TRIGGER,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                CHANGE,
                intParams:
                [
                    (int)WiredVariableTargetType.Global,
                    (int)WiredVariableOperationType.Set,
                    0,
                    high,
                    low,
                    (int)WiredVariableTargetType.Global,
                    0,
                ],
                definitionSpecifics: [0],
                variableIds: [id.ToString()]
            )
        )
            .Should()
            .BeTrue();
        await StartAsync(0, 0);

        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(
                ActionContext.CreateForPlayer((PlayerId)(100 + USER), (RoomId)1),
                0,
                Ct
            );
        await TickAsync(3);

        room.TryGetValue(new WiredVariableKey(id, WiredVariableTargetType.Global, 0), out var value)
            .Should()
            .BeTrue();
        value.Value.Should().Be(held);
    }

    /// <summary>
    /// The operand read on a variable that several furni hold is read on one of them, drawn anew
    /// each run. Habbo set a furni to the variable of five others holding 10 to 50 and read all
    /// five over 24 runs, two runs of one save reading different ones (official client capture
    /// 2026-12-21, WIRED TEST, stack lab ctx24); ours always read the first.
    /// </summary>
    [Fact]
    public async Task An_operand_on_several_holders_is_read_on_one_drawn_each_run()
    {
        const int SET = 40;
        int[] holders = [30, 31, 32, 33, 34];

        _room.AddFloorItem(SET, 6, 6);

        for (var i = 0; i < holders.Length; i++)
            _room.AddFloorItem(holders[i], 1 + i, 6);

        var score = _room.AddBox<WiredVariableFurni>(VARIABLE, 4, 4, "wf_var_furni");

        (
            await _room.SaveAsync<UpdateVariableMessage>(
                VARIABLE,
                intParams: [(int)WiredAvailabilityType.RoomActive, 1],
                stringParam: "score"
            )
        )
            .Should()
            .BeTrue();
        await score.LoadWiredAsync(Ct);
        await StartAsync(4, 4);

        var id = score.GetVarSnapshot().VariableId;

        foreach (var holder in holders.Append(SET))
            (
                await score.GiveValueAsync(
                    new WiredVariableKey(id, WiredVariableTargetType.Furni, holder),
                    holder == SET ? 0 : (holder - 29) * 10
                )
            )
                .Should()
                .BeTrue();

        _room.AddBox<WiredTriggerClickFurni>(TRIGGER, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionChangeVariable>(CHANGE, 0, 0, "wf_act_change_var_val");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                TRIGGER,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                CHANGE,
                intParams:
                [
                    (int)WiredVariableTargetType.Furni,
                    (int)WiredVariableOperationType.Set,
                    1,
                    0,
                    0,
                    (int)WiredVariableTargetType.Furni,
                    0,
                ],
                stuffIds: [SET],
                stuffIds2: holders,
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SecondaryItems],
                ],
                definitionSpecifics: [0],
                variableIds: [id.ToString(), id.ToString()]
            )
        )
            .Should()
            .BeTrue();
        await StartAsync(0, 0);

        var read = new HashSet<long>();

        for (var run = 0; run < 40 && read.Count < 2; run++)
        {
            await _room
                .FloorItem(CLICK_ME)
                .Logic.OnClickAsync(
                    ActionContext.CreateForPlayer((PlayerId)(100 + USER), (RoomId)1),
                    0,
                    Ct
                );
            await TickAsync(3);

            score
                .TryGetValue(
                    new WiredVariableKey(id, WiredVariableTargetType.Furni, SET),
                    out var value
                )
                .Should()
                .BeTrue();
            read.Add(value.Value);
        }

        read.Should().BeSubsetOf([10L, 20L, 30L, 40L, 50L]).And.HaveCountGreaterThan(1);
    }

    private async Task StartAsync(int x, int y)
    {
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(x, y)],
            },
            Ct
        );

        await TickAsync(1);
    }

    private async Task TickAsync(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
