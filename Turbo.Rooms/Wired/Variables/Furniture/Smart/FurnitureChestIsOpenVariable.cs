using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;

namespace Turbo.Rooms.Wired.Variables.Furniture.Smart;

/// <summary>
/// <c>~chest.is_open</c>: held while the chest stands open. No value, read only. Its owner's
/// "everyone can open the chest" does not count: a closed chest with that on did not hold it
/// (official client capture 2026-12-25, qlab-ctx53).
/// </summary>
public sealed class FurnitureChestIsOpenVariable(RoomGrain roomGrain)
    : FurnitureSmartVariable<FurnitureWiredChestLogic>(roomGrain)
{
    protected override string VariableName => "~chest.is_open";

    protected override ushort Order => 0;

    protected override WiredVariableFlags Flags => WiredVariableFlags.None;

    protected override bool Holds(FurnitureWiredChestLogic logic) => logic.IsOpen;

    protected override WiredVariableValue GetValueForLogic(FurnitureWiredChestLogic logic) =>
        WiredVariableValue.Default;
}
