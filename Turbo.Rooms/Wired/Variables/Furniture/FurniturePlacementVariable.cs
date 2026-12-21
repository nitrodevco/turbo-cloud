using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.Furniture;

/// <summary>
/// A variable that is one component of where a furni stands (x, y, altitude, rotation).
/// Writing it moves the furni: the new placement is validated like a player's move and goes
/// out through the wired movement packet. A subclass only says which component it is.
/// </summary>
public abstract class FurniturePlacementVariable(RoomGrain roomGrain)
    : FurnitureValueVariable<IRoomItem>(roomGrain)
{
    protected readonly record struct Placement(int X, int Y, Altitude Z, Rotation Rotation);

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Position;
    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue
        | WiredVariableFlags.CanWriteValue
        | WiredVariableFlags.AlwaysAvailable;

    /// <summary>The item's placement with this variable's component replaced by the value.</summary>
    protected abstract Placement Apply(IRoomItem item, Placement current, int value);

    /// <summary>
    /// A furni's rotation as <c>@rotation</c> and <c>@occupation</c> count it: quarter turns, 0 to
    /// 3 where the room's directions are 0, 2, 4 and 6 (a chair facing 2, 4 and 6 read 1, 2 and 3,
    /// lab recording qlab-ctx21; QX notes of 2026-10-14). A wall item faces 4 or 6 and reads 2 or 3.
    /// </summary>
    protected static int QuarterTurns(Rotation rotation) => (int)rotation / 2;

    /// <summary>
    /// The direction a number of quarter turns gives the item, or null for a number that is not 0
    /// to 3 (Habbo ignored a room direction, 4, written to <c>@rotation</c>) or a direction the
    /// furni cannot face (a desk took 0 to 3, a table 0 and 1, a colour tile only 0, and any
    /// other was refused: QX notes of 2026-10-14). A wall item faces one of two ways: 2 is the
    /// left wall and any other turn the right.
    /// </summary>
    protected static Rotation? FromQuarterTurns(IRoomItem item, int turns)
    {
        if (turns is < 0 or > 3)
            return null;

        if (item is IRoomWallItem)
            return turns == 2 ? Rotation.South : Rotation.West;

        var rotation = (Rotation)(turns * 2);

        return item.Definition.CanFace(rotation) ? rotation : null;
    }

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
        )
            return false;

        var target = Apply(
            item,
            new Placement(item.X, item.Y, item.Z, item.Rotation),
            value.ClampToInt()
        );

        switch (item)
        {
            case IRoomFloorItem floorItem:
                return await ctx.TryMoveFloorItemAsync(
                    floorItem,
                    target.X,
                    target.Y,
                    target.Z,
                    target.Rotation
                );
            case IRoomWallItem wallItem:
                if (
                    !await FurniModule.ValidateWallItemPlacementAsync(
                        ctx.AsActionContext(),
                        wallItem.ObjectId,
                        target.X,
                        target.Y,
                        target.Z,
                        wallItem.WallOffset,
                        target.Rotation
                    )
                )
                    return false;

                await ctx.ProcessWallItemMovementAsync(
                    wallItem,
                    target.X,
                    target.Y,
                    target.Z,
                    target.Rotation,
                    wallItem.WallOffset
                );

                return true;
            default:
                return false;
        }
    }
}
