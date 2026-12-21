using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.Furniture;

/// <summary>
/// <c>@rotation</c>: which way the furni faces, as its place among the directions it can face.
/// </summary>
public sealed class FurnitureRotationVariable(RoomGrain roomGrain)
    : FurniturePlacementVariable(roomGrain)
{
    protected override string VariableName => "@rotation";
    protected override ushort Order => 20;

    protected override WiredVariableValue GetValueForItem(IRoomItem item) => RotationIndex(item);

    /// <summary>A number the furni has no direction at leaves it as it stands.</summary>
    protected override Placement Apply(IRoomItem item, Placement current, int value) =>
        FromRotationIndex(item, value) is { } rotation
            ? current with
            {
                Rotation = rotation,
            }
            : current;
}
