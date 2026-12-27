using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Rooms.Grains.Modules;

public sealed partial class RoomFurniModule
{
    /// <summary>
    /// The one way a new floor item comes into the room, whoever brings it: a player from their
    /// inventory, a Builders Club borrow, a temporary furni, a present's contents. It checks the
    /// spot (<see cref="CanPlaceFloorItem(IRoomFloorItem, int, int, Rotation, Func{IRoomFloorItem, bool}, IRoomTileView)"/>) and the room's
    /// placement limits here, so no caller can forget either. A spot that does not take the item
    /// is false; a limit that refuses throws, as <see cref="IRoomPlacementLimit"/> says.
    /// </summary>
    public async Task<bool> PlaceFloorItemAsync(
        ActionContext ctx,
        IRoomFloorItem item,
        int x,
        int y,
        Rotation rot,
        CancellationToken ct,
        Altitude? z = null,
        PlayerId? toldFirst = null
    )
    {
        // The spot and the limits tell what kind of furni a new item is by its logic (no roller
        // goes on a roller, one controller to a room), which it does not have yet. Asked before
        // it had one, the spot took a roller from the inventory onto a roller.
        ObjectModule.EnsureLogic(item);

        if (!CanPlaceFloorItem(item, x, y, rot))
            return false;

        EnsureWithinPlacementLimits(item);

        // The item stands where it goes before it is attached, so its logic and the map see
        // it there from the start rather than at the origin tile it was created on.
        item.SetPosition(x, y);
        item.SetPositionZ(z ?? MapModule.GetTileHeight(MapModule.ToIdx(x, y)));
        item.SetRotation(rot);

        if (!await ObjectModule.AttatchObjectAsync(item, ct))
            return false;

        await item.Logic.OnPlaceAsync(ctx, ct);

        item.MarkDirty();

        // The furni, then the heights it changed, as Habbo sends them (official client captures,
        // 3 of 3 placements: ObjectAdd, HeightMapUpdate, FurniListRemove). Placed in a hidden
        // area it is there, and out of sight like the rest of the area.
        ImmutableArray<IComposer> composers =
        [
            .. IsHidden(item) ? [] : new[] { item.GetAddComposer() },
            .. _roomGrain.TakeHeightMapUpdates(),
        ];

        // The player whose inventory it left is told directly, so the removal their inventory
        // sends next comes after; through the room it would reach them later than that.
        if (toldFirst is { } playerId && playerId > 0)
        {
            await _roomGrain.SendComposersToRoomExceptAsync(composers, [playerId], ct);

            foreach (var composer in composers)
                await GrainFactory.SendComposerToPlayerAsync(playerId, composer, ct);
        }
        else
        {
            await _roomGrain.SendComposersToRoomAsync(composers, ct);
        }

        return true;
    }

    public async Task<bool> MoveFloorItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int x,
        int y,
        Altitude? z,
        Rotation? rot,
        CancellationToken ct
    )
    {
        if (!State.ItemsById.TryGetValue(itemId, out var item) || item is not IRoomFloorItem floor)
            throw new TurboException(TurboErrorCodeEnum.FloorItemNotFound);

        return await MoveFloorItemAsync(
            ctx,
            floor,
            MapModule.ToIdx(x, y),
            z,
            rot,
            announce: true,
            ct
        );
    }

    /// <summary>
    /// The one way a floor item changes tile, whoever moves it: the map is updated and the
    /// item's logic hears of it (a roller re-registers its tile, a wired box its stack). A
    /// caller that tells the room itself passes <paramref name="announce"/> false; wired does,
    /// because it sends all the moves of one action as a single animated packet.
    /// </summary>
    public async Task<bool> MoveFloorItemAsync(
        ActionContext ctx,
        IRoomFloorItem item,
        int tileIdx,
        Altitude? z,
        Rotation? rot,
        bool announce,
        CancellationToken ct
    )
    {
        var prevIdx = MapModule.ToIdx(item.X, item.Y);
        var wasHidden = announce && IsHidden(item);

        if (!MapModule.MoveFloorItem(item, tileIdx, z, rot))
            return false;

        if (announce)
            foreach (var moved in GetFloorMoveComposers(item, wasHidden))
                await _roomGrain.SendComposerToRoomAsync(moved, ct);

        await item.Logic.OnMoveAsync(ctx, prevIdx, ct);

        return true;
    }

    /// <summary>
    /// Whether an item already in the room may stand at a tile and rotation; false for an item
    /// that is not. Pure room state, so synchronous callers (wired conditions) use it directly.
    /// </summary>
    public bool CanPlaceFloorItem(RoomObjectId itemId, int x, int y, Rotation rot) =>
        TryGetFloorItem(itemId, out var item) && CanPlaceFloorItem(item, x, y, rot);

    /// <summary>
    /// Whether a floor item, new or already in the room, may stand at a tile and rotation. The
    /// one occupancy check: moving, placing and every wired mover ask here. Bounds-safe: a
    /// footprint that leaves the map is simply a no, so callers do not check bounds first.
    /// <paramref name="canStackOnAnyway"/> names furni the item may land on top of even though
    /// nothing may be stacked on them (wired movement physics, "move through furni"); a furni
    /// that stands on the floor only lands on none (<see cref="IFurnitureFloorLogic.StandsOnFloorOnly"/>).
    /// <paramref name="tiles"/> reads the tiles from moves not made yet; the room as it stands
    /// without one.
    /// </summary>
    public bool CanPlaceFloorItem(
        IRoomFloorItem item,
        int x,
        int y,
        Rotation rot,
        Func<IRoomFloorItem, bool>? canStackOnAnyway = null,
        IRoomTileView? tiles = null
    )
    {
        tiles ??= MapModule;

        if (
            !MapModule.InBounds(x, y)
            || !MapModule.GetTileIdForSize(
                x,
                y,
                rot,
                item.Definition.Width,
                item.Definition.Length,
                out var tileIds
            )
        )
            return false;

        var stackHeight = item.GetStackHeight();

        foreach (var idx in tileIds)
        {
            var (tileHeight, tileFlags, top) = tiles.GetTile(idx);

            // An item already standing here is moved or turned in place: it is not in its own way.
            var isSelf = ReferenceEquals(top, item);

            if (isSelf)
                tileHeight -= stackHeight;

            if (
                tileFlags.Has(RoomTileFlags.Disabled)
                || tileHeight + stackHeight > RoomConfig.MaxStackHeight
                || (
                    tileFlags.Has(RoomTileFlags.StackBlocked)
                    && !isSelf
                    && !(top is not null && canStackOnAnyway?.Invoke(top) == true)
                )
            )
                return false;

            if (tileFlags.Has(RoomTileFlags.AvatarOccupied))
            {
                // Turning an item in place never lands it on anyone new.
                var turningInPlace = isSelf && item.Rotation != rot;

                if (!RoomConfig.PlaceItemsOnAvatars && !turningInPlace)
                    return false;

                // The avatars there end up on the item being placed, so it is that item which
                // has to hold them, not whatever they stand on now. The move check used to ask
                // the tile and the new-item check the item, so the same spot could be refused
                // for one and allowed for the other. An item turning in place holds them
                // already: a one-way gate with someone waiting in it can still be turned, though
                // nobody else may walk into it.
                if (!turningInPlace && !CanHoldAvatar(item))
                    return false;
            }

            if (
                !isSelf
                && top is not null
                && (item.Logic.StandsOnFloorOnly() || !top.Logic.CanStackItem(item))
            )
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether an avatar can stay on top of this item. One whose definition names no logic has
    /// none; its definition says as much then.
    /// </summary>
    private static bool CanHoldAvatar(IRoomFloorItem item) =>
        item.Logic is { } logic
            ? logic.CanWalk() || logic.CanSit() || logic.CanLay()
            : item.Definition.CanWalk || item.Definition.CanSit || item.Definition.CanLay;

    public ImmutableArray<RoomFloorItemSnapshot> GetFloorItemSnapshots() =>
        [.. Items.OfType<IRoomFloorItem>().Select(x => x.GetSnapshot())];

    public bool GetTileIdForFloorItem(IRoomFloorItem item, out List<int> tileIds) =>
        MapModule.GetTileIdForSize(
            item.X,
            item.Y,
            item.Rotation,
            item.Definition.Width,
            item.Definition.Length,
            out tileIds
        );
}
