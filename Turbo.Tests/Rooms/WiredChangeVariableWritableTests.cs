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
/// Change Variable writes only a variable whose value can be written: its editor's picker
/// offers no other (habbo-js <c>actiontypes/ObfDefaultActionType_d2J.js</c> filters
/// <c>canWriteValue</c>), and the variable menu's Set asks the same. Ours wrote a number into a
/// user variable made without a value. One stack on (0,0): a click on a furni, Give Variable and
/// Change Variable, on the user who clicked.
/// </summary>
public sealed class WiredChangeVariableWritableTests
{
    private const int USER = 5;
    private const int CLICK_ME = 23;
    private const int VARIABLE = 10;
    private const int TRIGGER = 1;
    private const int GIVE = 2;
    private const int CHANGE = 3;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    public WiredChangeVariableWritableTests()
    {
        _room.Enter(USER, 1, 1);
        _room.AddFloorItem(CLICK_ME, 7, 4);
    }

    [Fact]
    public async Task Change_variable_writes_no_number_into_a_variable_without_a_value()
    {
        var plain = _room.AddBox<WiredVariableUser>(VARIABLE, 4, 4, "wf_var_user");

        (
            await _room.SaveAsync<UpdateVariableMessage>(
                VARIABLE,
                intParams: [(int)WiredAvailabilityType.UserActive, 0],
                stringParam: "plain"
            )
        )
            .Should()
            .BeTrue();
        await plain.LoadWiredAsync(Ct);
        await StartAsync(4, 4);

        var id = plain.GetVarSnapshot().VariableId;

        _room.AddBox<WiredTriggerClickFurni>(TRIGGER, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionGiveVariable>(GIVE, 0, 0, "wf_act_give_var");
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
        await SaveEffectAsync(GIVE, [(int)WiredVariableTargetType.User, 0, 0, 0], id);
        await SaveEffectAsync(
            CHANGE,
            [
                (int)WiredVariableTargetType.User,
                (int)WiredVariableOperationType.Set,
                0,
                0,
                5,
                (int)WiredVariableTargetType.Global,
                0,
            ],
            id
        );
        await StartAsync(0, 0);

        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(
                ActionContext.CreateForPlayer((PlayerId)(100 + USER), (RoomId)1),
                0,
                Ct
            );
        await TickAsync(3);

        plain
            .TryGetValue(
                new WiredVariableKey(id, WiredVariableTargetType.User, USER),
                out var value
            )
            .Should()
            .BeTrue("Give Variable gave it");
        value.Value.Should().Be(0);
    }

    private async Task SaveEffectAsync(int box, int[] ints, WiredVariableId variable) =>
        (
            await _room.SaveAsync<UpdateActionMessage>(
                box,
                intParams: ints,
                definitionSpecifics: [0],
                variableIds: [variable.ToString()]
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
