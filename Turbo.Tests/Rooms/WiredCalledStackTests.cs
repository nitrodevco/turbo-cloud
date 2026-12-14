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
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// When a stack run by Execute Stacks runs, and which context variables it reads (seen on Habbo
/// 2026-12-14, qlab-ctx19 and qlab-ctx20). A stack added 1 to a global variable, called a stack
/// and added 10 more: with Execute In Order the called stack read 1, without it 11. A stack that
/// gave a context variable 7 and called another had it read nothing, while a stack started by a
/// signal whose sender gave the 7 called one that read 7.
/// </summary>
public sealed class WiredCalledStackTests
{
    private const int CLICK_ME = 23;
    private const int ANTENNA = 21;
    private const int NOT_CLICKED = 24;
    private const int CALLEE_TRIGGER = 10;

    private readonly WiredRoom _room = new(10, 10);
    private long _now = 10_000;
    private WiredVariableRoom _count = null!;
    private WiredVariableRoom _seen = null!;
    private string _countId = null!;
    private string _seenId = null!;
    private string _numberId = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 11)]
    public async Task A_called_stack_runs_where_the_call_stands_only_with_Execute_In_Order(
        bool inOrder,
        int seenByTheCalled
    )
    {
        await BuildVariablesAsync();
        await BuildCalleeAsync(_countId, WiredVariableTargetType.Global);

        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");

        if (inOrder)
            _room.AddBox<WiredAddonExecuteInOrder>(40, 0, 0, "wf_xtra_exec_in_order");

        _room.AddBox<WiredActionChangeVariable>(2, 0, 0, "wf_act_change_var_val");
        _room.AddBox<WiredActionCallStacks>(3, 0, 0, "wf_act_call_stacks");
        _room.AddBox<WiredActionChangeVariable>(4, 0, 0, "wf_act_change_var_val");
        await ClickedAsync(1);
        await AddToCountAsync(2, 1);
        await CallAsync(3);
        await AddToCountAsync(4, 10);
        await StartAsync(0, 0);

        await ClickAsync();

        Read(_seen).Should().Be(seenByTheCalled);
        Read(_count).Should().Be(11);
    }

    [Fact]
    public async Task A_called_stack_does_not_read_the_context_variable_its_caller_gave()
    {
        await BuildVariablesAsync();
        await BuildCalleeAsync(_numberId, WiredVariableTargetType.Context);

        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredAddonExecuteInOrder>(40, 0, 0, "wf_xtra_exec_in_order");
        _room.AddBox<WiredActionGiveVariable>(2, 0, 0, "wf_act_give_var");
        _room.AddBox<WiredActionCallStacks>(3, 0, 0, "wf_act_call_stacks");
        await ClickedAsync(1);
        await GiveNumberAsync(2);
        await CallAsync(3);
        await StartAsync(0, 0);

        await ClickAsync();

        Read(_seen).Should().NotBe(7);
    }

    [Fact]
    public async Task A_called_stack_reads_the_context_variable_its_caller_was_signalled_with()
    {
        await BuildVariablesAsync();
        await BuildCalleeAsync(_numberId, WiredVariableTargetType.Context);
        _room.AddFloorItem(ANTENNA, 8, 1, "wf_antenna1");

        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredAddonExecuteInOrder>(40, 0, 0, "wf_xtra_exec_in_order");
        _room.AddBox<WiredActionGiveVariable>(2, 0, 0, "wf_act_give_var");
        _room.AddBox<WiredActionSendSignal>(5, 0, 0, "wf_act_send_signal");
        await ClickedAsync(1);
        await GiveNumberAsync(2);
        (
            await _room.SaveAsync<UpdateActionMessage>(
                5,
                intParams: [0, 0],
                stuffIds: [ANTENNA],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SelectedItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        _room.AddBox<WiredTriggerReceiveSignal>(6, 0, 4, "wf_trg_recv_signal");
        _room.AddBox<WiredActionCallStacks>(3, 0, 4, "wf_act_call_stacks");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                6,
                stuffIds: [ANTENNA],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        await CallAsync(3);
        await StartAsync(0, 0);
        await StartAsync(0, 4);

        await ClickAsync();

        Read(_seen).Should().Be(7);
    }

    private long Read(WiredVariableRoom variable) =>
        variable.TryGetValue(
            new WiredVariableKey(
                variable.GetVarSnapshot().VariableId,
                WiredVariableTargetType.Global,
                0
            ),
            out var value
        )
            ? value.Value
            : 0;

    private async Task ClickAsync()
    {
        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);
        await TickAsync(4);
    }

    private async Task BuildVariablesAsync()
    {
        _room.Enter(5, 1, 1);
        _room.AddFloorItem(CLICK_ME, 9, 9);

        _count = _room.AddBox<WiredVariableRoom>(30, 5, 5, "wf_var_room");
        _seen = _room.AddBox<WiredVariableRoom>(31, 5, 6, "wf_var_room");
        var number = _room.AddBox<WiredVariableContext>(32, 5, 7, "wf_var_context");

        await SaveVariableAsync(30, (int)WiredAvailabilityType.RoomActive, "count");
        await SaveVariableAsync(31, (int)WiredAvailabilityType.RoomActive, "seen");
        await SaveVariableAsync(32, 1, "number");
        await _count.LoadWiredAsync(Ct);
        await _seen.LoadWiredAsync(Ct);
        await number.LoadWiredAsync(Ct);
        await StartAsync(5, 5);
        await StartAsync(5, 6);
        await StartAsync(5, 7);

        _countId = _count.GetVarSnapshot().VariableId.ToString();
        _seenId = _seen.GetVarSnapshot().VariableId.ToString();
        _numberId = number.GetVarSnapshot().VariableId.ToString();
    }

    private async Task SaveVariableAsync(int boxId, int param, string name) =>
        (await _room.SaveAsync<UpdateVariableMessage>(boxId, intParams: [param], stringParam: name))
            .Should()
            .BeTrue();

    /// <summary>The called stack: "seen" becomes what the given variable holds.</summary>
    private async Task BuildCalleeAsync(string readId, WiredVariableTargetType readOn)
    {
        _room.AddBox<WiredTriggerClickFurni>(CALLEE_TRIGGER, 0, 7, "wf_trg_click_furni");

        // Its own trigger hears another furni, so only the call runs it.
        _room.AddFloorItem(NOT_CLICKED, 9, 8);
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                CALLEE_TRIGGER,
                stuffIds: [NOT_CLICKED],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        _room.AddBox<WiredActionChangeVariable>(11, 0, 7, "wf_act_change_var_val");
        (
            await _room.SaveAsync<UpdateActionMessage>(
                11,
                intParams:
                [
                    (int)WiredVariableTargetType.Global,
                    (int)WiredVariableOperationType.Set,
                    1,
                    0,
                    0,
                    (int)readOn,
                ],
                definitionSpecifics: [0],
                variableIds: [_seenId, readId]
            )
        )
            .Should()
            .BeTrue();
        await StartAsync(0, 7);
    }

    private async Task ClickedAsync(int boxId) =>
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                boxId,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

    private async Task AddToCountAsync(int boxId, int amount) =>
        (
            await _room.SaveAsync<UpdateActionMessage>(
                boxId,
                intParams:
                [
                    (int)WiredVariableTargetType.Global,
                    (int)WiredVariableOperationType.Add,
                    0,
                    0,
                    amount,
                    (int)WiredVariableTargetType.Global,
                ],
                definitionSpecifics: [0],
                variableIds: [_countId]
            )
        )
            .Should()
            .BeTrue();

    private async Task GiveNumberAsync(int boxId) =>
        (
            await _room.SaveAsync<UpdateActionMessage>(
                boxId,
                intParams: [(int)WiredVariableTargetType.Context, 0, 7, 1],
                definitionSpecifics: [0],
                variableIds: [_numberId]
            )
        )
            .Should()
            .BeTrue();

    private async Task CallAsync(int boxId) =>
        (
            await _room.SaveAsync<UpdateActionMessage>(
                boxId,
                stuffIds: [CALLEE_TRIGGER],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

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
