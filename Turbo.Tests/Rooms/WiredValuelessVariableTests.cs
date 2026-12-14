using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A variable whose box has "has value" unticked is only held or not, and is given to a furni or
/// user like any other. A holder that never held anything has no room-active store until
/// something is given to it (a read no longer makes one), so these follow a value-less variable
/// from a holder with no store: nothing held, given by Give Variable or the inspection tool, seen
/// by the holder list and the inspection tab, taken away, and given again.
/// </summary>
public sealed class WiredValuelessVariableTests
{
    private const int USER = 5;
    private const int LAMP = 30;
    private const int CHAIR = 31;
    private const int MARK = 20;
    private const int GIVE = 2;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    [Fact]
    public async Task Give_Variable_makes_a_furni_hold_a_value_less_variable_and_taking_it_leaves_none()
    {
        _room.AddFloorItem(LAMP, 5, 5);
        _room.AddFloorItem(CHAIR, 6, 6);

        var mark = _room.AddBox<WiredVariableFurni>(MARK, 2, 1, "wf_var_furni");

        (
            await _room.SaveAsync<UpdateVariableMessage>(
                MARK,
                intParams: [0, (int)WiredAvailabilityType.RoomActive],
                stringParam: "lit"
            )
        )
            .Should()
            .BeTrue();
        await TickAsync();

        var id = mark.GetVarSnapshot().VariableId;

        mark.GetVarSnapshot().Flags.Has(WiredVariableFlags.HasValue).Should().BeFalse();
        Holds(mark, WiredVariableTargetType.Furni, LAMP).Should().BeFalse();
        HolderIds(id).Should().BeEmpty();

        var give = _room.AddBox<WiredActionGiveVariable>(GIVE, 0, 0, "wf_act_give_var");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                GIVE,
                intParams: [(int)WiredVariableTargetType.Furni, 0, 0, 0],
                definitionSpecifics: [0],
                variableIds: [id.ToString()]
            )
        )
            .Should()
            .BeTrue();

        (await GiveToAsync(give, LAMP)).Should().BeTrue();

        Holds(mark, WiredVariableTargetType.Furni, LAMP).Should().BeTrue();
        Holds(mark, WiredVariableTargetType.Furni, CHAIR).Should().BeFalse();
        HolderIds(id).Should().Equal(LAMP);
        (await HeldOnAsync(WiredVariableTargetType.Furni, LAMP)).Should().Contain(id);

        (
            await MenuAsync(
                WiredVariableTargetType.Furni,
                LAMP,
                id,
                WiredVariableMenuOperationType.Delete
            )
        )
            .Should()
            .BeTrue();

        Holds(mark, WiredVariableTargetType.Furni, LAMP).Should().BeFalse();
        HolderIds(id).Should().BeEmpty();
        (await HeldOnAsync(WiredVariableTargetType.Furni, LAMP)).Should().NotContain(id);

        // Taken away, it can be given again.
        (await GiveToAsync(give, LAMP)).Should().BeTrue();
        HolderIds(id).Should().Equal(LAMP);
    }

    [Fact]
    public async Task The_inspection_tool_gives_a_user_a_value_less_variable_without_its_number()
    {
        _room.Enter(USER, 1, 1);

        var mark = _room.AddBox<WiredVariableUser>(MARK, 6, 6, "wf_var_user");

        (
            await _room.SaveAsync<UpdateVariableMessage>(
                MARK,
                intParams: [(int)WiredAvailabilityType.UserActive, 0],
                stringParam: "vip"
            )
        )
            .Should()
            .BeTrue();
        await TickAsync();

        var id = mark.GetVarSnapshot().VariableId;

        mark.GetVarSnapshot().Flags.Has(WiredVariableFlags.HasValue).Should().BeFalse();
        Holds(mark, WiredVariableTargetType.User, USER).Should().BeFalse();

        (
            await MenuAsync(
                WiredVariableTargetType.User,
                USER,
                id,
                WiredVariableMenuOperationType.Create,
                42
            )
        )
            .Should()
            .BeTrue();

        // Held, at -1 as a flag is, and the number that came along is not kept: it has no value
        // to keep (Habbo's reads -1, official lab replay wlab6/1, wlab6/4).
        mark.TryGetValue(Key(id, WiredVariableTargetType.User, USER), out var held)
            .Should()
            .BeTrue();
        held.Should().Be(WiredVariableValue.HeldFlag);
        HolderIds(id).Should().Equal(USER);
        (await HeldOnAsync(WiredVariableTargetType.User, USER)).Should().Contain(id);

        // Given already, it is not given twice.
        (
            await MenuAsync(
                WiredVariableTargetType.User,
                USER,
                id,
                WiredVariableMenuOperationType.Create
            )
        )
            .Should()
            .BeFalse();

        (
            await MenuAsync(
                WiredVariableTargetType.User,
                USER,
                id,
                WiredVariableMenuOperationType.Delete
            )
        )
            .Should()
            .BeTrue();

        Holds(mark, WiredVariableTargetType.User, USER).Should().BeFalse();
        HolderIds(id).Should().BeEmpty();
    }

    private static WiredVariableKey Key(
        WiredVariableId id,
        WiredVariableTargetType targetType,
        int targetId
    ) => new(id, targetType, targetId);

    private static bool Holds(
        FurnitureWiredVariableLogic variable,
        WiredVariableTargetType targetType,
        int targetId
    ) =>
        variable.TryGetValue(
            Key(variable.GetVarSnapshot().VariableId, targetType, targetId),
            out _
        );

    /// <summary>Who the wired menu lists as holding the variable.</summary>
    private IEnumerable<int> HolderIds(WiredVariableId id) =>
        Wired.GetVariableHolders(id)!.Holders.Select(x => x.objectId);

    /// <summary>The variables the inspection tab lists on one furni or user.</summary>
    private async Task<IEnumerable<WiredVariableId>> HeldOnAsync(
        WiredVariableTargetType targetType,
        int targetId
    ) =>
        (
            await Wired.GetAllVariablesForBindingAsync(
                new WiredVariableBinding(targetType, targetId),
                Ct
            )
        ).Select(x => x.id);

    private Task<bool> MenuAsync(
        WiredVariableTargetType targetType,
        int targetId,
        WiredVariableId id,
        WiredVariableMenuOperationType operation,
        long value = 0
    ) =>
        Wired.ApplyVariableMenuOperationAsync(
            new WiredVariableBinding(targetType, targetId),
            id,
            operation,
            new WiredVariableValue(value),
            Ct
        );

    private async Task<bool> GiveToAsync(WiredActionGiveVariable give, int furniId)
    {
        var ctx = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };

        ctx.Selected.SelectedFurniIds.Add(furniId);

        return await give.ExecuteAsync(ctx, Ct);
    }

    private async Task TickAsync()
    {
        _room.Clock.AdvanceMs(50);
        await Wired.ProcessWiredAsync(_room.Harness.NowMs(), dormant: false, Ct);
    }
}
