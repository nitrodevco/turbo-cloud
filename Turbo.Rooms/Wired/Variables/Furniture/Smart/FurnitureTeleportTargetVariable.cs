using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Rooms.Wired.Variables.Furniture.Smart;

/// <summary>
/// <c>~teleport.target_id</c> of a teleport or room linker: the item it leads to. Writing it
/// points it at another of its kind standing in this room, as the relink dialog does, which the
/// Wired Faculty uses to relink room linkers to others of the same room by their <c>@id</c>; only
/// that half changes. Any other id is refused.
/// </summary>
public sealed class FurnitureTeleportTargetVariable(RoomGrain roomGrain)
    : FurnitureSmartVariable<FurnitureTeleportLogic>(roomGrain)
{
    protected override string VariableName => "~teleport.target_id";

    protected override ushort Order => 9;

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue | WiredVariableFlags.CanWriteValue;

    protected override WiredVariableValue GetValueForLogic(FurnitureTeleportLogic logic) =>
        logic.PartnerItemId;

    public override Task<bool> SetValueAsync(
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableValue value
    )
    {
        // An item id is an int: a larger number names no item, and its low 32 bits would name
        // another one.
        if (!TryGetLogicForKey(key, out var logic) || value.Value is <= 0 or > int.MaxValue)
            return Task.FromResult(false);

        return Task.FromResult(logic.TryLinkToHalfHere((int)value.Value));
    }
}
