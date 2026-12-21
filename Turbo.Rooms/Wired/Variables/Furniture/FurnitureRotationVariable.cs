using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.Furniture;

/// <summary><c>@rotation</c>: which way the furni faces, in quarter turns.</summary>
public sealed class FurnitureRotationVariable(RoomGrain roomGrain)
    : FurniturePlacementVariable(roomGrain)
{
    protected override string VariableName => "@rotation";
    protected override ushort Order => 20;

    protected override WiredVariableValue GetValueForItem(IRoomItem item) =>
        QuarterTurns(item.Rotation);

    /// <summary>A number that is not 0 to 3 leaves the furni as it stands.</summary>
    protected override Placement Apply(IRoomItem item, Placement current, int value) =>
        FromQuarterTurns(item, value) is { } rotation
            ? current with
            {
                Rotation = rotation,
            }
            : current;
}
