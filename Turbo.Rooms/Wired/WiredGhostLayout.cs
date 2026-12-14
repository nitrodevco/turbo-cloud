using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

namespace Turbo.Rooms.Wired;

/// <summary>
/// The room as it will be once the furni moves planned so far are made, so a stack's moves can be
/// checked before any of them happens. A furni moved twice starts its second move where the first
/// left it. Tiles no planned move touched are read straight from the room, and the tiles a move
/// did touch are stacked by the map's own rules (<see cref="RoomMapModule.EvaluateTile"/>).
/// Avatars are not moved here: a user the "carry users" addon would drag along still counts
/// where it stands. With nothing planned it is the room as it stands, which is how a move made
/// at once is checked.
/// </summary>
internal sealed class WiredGhostLayout(RoomMapModule map, RoomFurniModule furni) : IRoomTileView
{
    private readonly Dictionary<RoomObjectId, WiredFurniPlacement> _placements = [];
    private readonly Dictionary<int, List<IRoomFloorItem>> _stacks = [];

    public WiredFurniPlacement Where(IRoomFloorItem item) =>
        _placements.TryGetValue(item.ObjectId, out var placement)
            ? placement
            : WiredFurniPlacement.Of(item);

    public RoomTileState GetTile(int tileIdx) =>
        _stacks.TryGetValue(tileIdx, out var stack)
            ? map.EvaluateTile(tileIdx, stack, item => Where(item).Z)
            : map.GetTile(tileIdx);

    /// <summary>
    /// Whether the stack's move physics let a furni move to a tile and rotation here: "blocked by
    /// furni" first, then the placement every mover asks, with "move through furni" letting it
    /// onto what it names. A game's tile goes onto the bare floor only
    /// (<see cref="LandsOnFurniAsGameTile"/>).
    /// </summary>
    public bool CanMove(
        IRoomFloorItem item,
        int x,
        int y,
        Rotation rotation,
        IWiredPolicy policy
    ) =>
        !IsBlockedByFurni(item, x, y, rotation, policy)
        && furni.CanPlaceFloorItem(
            item,
            x,
            y,
            rotation,
            policy.MovePhysics.HasFlag(WiredMovePhysicsFlags.MoveThroughFurni)
                ? top => policy.MoveThroughFurniIds?.Contains(top.ObjectId.Value) ?? true
                : null,
            this
        )
        && !LandsOnFurniAsGameTile(item, x, y);

    /// <summary>
    /// Whether a Battle Banzai or Freeze tile would land on another furni. Habbo's wired never
    /// moves one there: sent by Furni To Furni or stepped by Move And Rotate onto a tile of
    /// either game, a floor switch, a chair, a lamp or a stack of boxes, it stayed where it was,
    /// while a lamp, a chair and a floor switch landed on those tiles and on the boxes (seen on
    /// Habbo 2026-12-14, qlab-ctx13 d6, qlab-ctx15 b2 and t1, qlab-ctx16 k and t, qlab-ctx17).
    /// </summary>
    private bool LandsOnFurniAsGameTile(IRoomFloorItem item, int x, int y) =>
        item.Logic is FurnitureBattleBanzaiTileLogic or FurnitureFreezeTileLogic
        && GetTile(map.ToIdx(x, y)).Highest is { } top
        && !ReferenceEquals(top, item);

    /// <summary>
    /// Puts a furni where the move would: on the top of the target tile, measured without the
    /// furni itself, unless an altitude is given (<see cref="RoomMapModule.MoveFloorItem"/>).
    /// A furni turned in place rises onto the highest tile its new footprint covers and never
    /// sinks: a 2x1 sofa turned onto a stackable block rose to the block's top, and kept that
    /// height over every later turn off the block (official client capture 2026-10-25T05-33-12 /
    /// 05-33-38, wired matrix action.4.B1b 1/1, action.4.B9b 4/4).
    /// </summary>
    public void Move(IRoomFloorItem item, int x, int y, Altitude? z, Rotation rotation)
    {
        var from = Where(item);

        SetFootprint(item, from, add: false);

        Altitude landing =
            from.X == x && from.Y == y && from.Rotation == rotation ? from.Z
            : from.X == x && from.Y == y ? TurnedInPlaceZ(item, from, rotation)
            : GetTile(map.ToIdx(x, y)).Height;
        var to = new WiredFurniPlacement(x, y, z ?? landing, rotation);

        _placements[item.ObjectId] = to;

        SetFootprint(item, to, add: true);
    }

    /// <summary>
    /// "Blocked by furni": any furni the movement physics addon's second source names standing on
    /// the tiles blocks the move, stackable or not. Furni the source leaves out stack as they
    /// always do (official client capture, 2026-10-14).
    /// </summary>
    private bool IsBlockedByFurni(
        IRoomFloorItem item,
        int x,
        int y,
        Rotation rotation,
        IWiredPolicy policy
    )
    {
        if (
            !policy.MovePhysics.HasFlag(WiredMovePhysicsFlags.BlockedByFurni)
            || !map.GetTileIdForSize(
                x,
                y,
                rotation,
                item.Definition.Width,
                item.Definition.Length,
                out var tileIds
            )
        )
            return false;

        var blocking = policy.BlockedByFurniIds;

        return tileIds.Any(idx =>
            GetFloorItemsOnTile(idx)
                .Any(other =>
                    !ReferenceEquals(other, item)
                    && (blocking?.Contains(other.ObjectId.Value) ?? true)
                )
        );
    }

    /// <summary>
    /// Where a furni turned in place stands: its own altitude, or the top of the highest tile its
    /// new footprint covers when that is higher. Called with the furni off its own tiles.
    /// </summary>
    public Altitude TurnedInPlaceZ(IRoomFloorItem item, WiredFurniPlacement from, Rotation rotation)
    {
        var z = from.Z;

        if (
            map.GetTileIdForSize(
                from.X,
                from.Y,
                rotation,
                item.Definition.Width,
                item.Definition.Length,
                out var tileIds
            )
        )
        {
            foreach (var idx in tileIds)
            {
                var height = GetTile(idx).Height;

                if (height > z)
                    z = height;
            }
        }

        return z;
    }

    private IEnumerable<IRoomFloorItem> GetFloorItemsOnTile(int tileIdx) =>
        _stacks.TryGetValue(tileIdx, out var stack) ? stack : furni.GetFloorItemsOnTile(tileIdx);

    private void SetFootprint(IRoomFloorItem item, WiredFurniPlacement placement, bool add)
    {
        if (
            !map.GetTileIdForSize(
                placement.X,
                placement.Y,
                placement.Rotation,
                item.Definition.Width,
                item.Definition.Length,
                out var tileIds
            )
        )
            return;

        foreach (var idx in tileIds)
        {
            if (!_stacks.TryGetValue(idx, out var stack))
                _stacks[idx] = stack = [.. furni.GetFloorItemsOnTile(idx)];

            if (add)
                stack.Add(item);
            else
                stack.Remove(item);
        }
    }
}
