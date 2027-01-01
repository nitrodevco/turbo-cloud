using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.Furniture;

public sealed class FurnitureStateVariable(RoomGrain roomGrain)
    : FurnitureValueVariable<IRoomItem>(roomGrain)
{
    protected override string VariableName => "@state";
    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Base;
    protected override ushort Order => 10;
    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue
        | WiredVariableFlags.CanWriteValue
        | WiredVariableFlags.AlwaysAvailable;

    // A counter's state is where its clock is (0 Initial, 1 Running, 2 Paused, as the official
    // client's inspection shows a Wired Game Counter); its digits show the time.
    protected override WiredVariableValue GetValueForItem(IRoomItem item) =>
        item.Logic is Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.IWiredClock clock
            ? (int)clock.ClockState
            : item.Logic.StuffData.GetState();

    /// <summary>
    /// Puts the furni in one of its own states: a number past the last or below 0 puts it at 0, and
    /// the state it is in changes nothing. An antenna keeps its state, as it does under Toggle Furni
    /// State (official client capture 2026-12-25, qlab-ctx48: a lamp, an ice star, a colour tile and
    /// a number tile with 2, 3, 7 and 10 states, twenty numbers from -1000 to 1000).
    /// </summary>
    public override async Task<bool> SetValueAsync(
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableValue value
    )
    {
        var snapshot = GetVarSnapshot();

        if (
            !snapshot.Flags.Has(WiredVariableFlags.CanWriteValue)
            || !CanBind(key)
            || !TryGetItemForKey(key, out var item)
            || !item.Logic.CanChangeState()
            || WiredConfig.IsListedAntenna(item)
        )
            return false;

        var state = value.ClampToInt();

        if (state < 0 || state >= item.Definition.TotalStates)
            state = 0;

        if (item.Logic.GetState() != state)
            await item.Logic.SetStateAsync(state);

        return true;
    }
}
