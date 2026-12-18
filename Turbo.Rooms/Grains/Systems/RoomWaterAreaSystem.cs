using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Systems;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Maintains the client's FurnitureWaterAreaVisualization neighbour masks as room items change.
/// Matching water definitions join at equal Z. Different water types retain their
/// transition artwork instead of exposing a hard edge between their base textures.
/// A side toward no floor (a wall, a hole in the model, the map's edge) joins too, a corner
/// only water (<see cref="JoinsAt"/>).
/// It is also what floating furni float on (<see cref="IsOnWater"/>): when water comes, moves or
/// goes, the floating furni on its tiles look again (<see cref="FurnitureFloatingLogic"/>).
/// </summary>
public sealed class RoomWaterAreaSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private readonly Dictionary<int, HashSet<IRoomFloorItem>> _itemsByTile = [];
    private readonly Dictionary<IRoomFloorItem, List<int>> _tilesByItem = [];
    private readonly Dictionary<RoomObjectId, IRoomFloorItem> _waterById = [];
    private readonly Dictionary<IRoomFloorItem, FloorFootprint> _footprintByItem = [];

    public async Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        switch (evt)
        {
            case RoomItemAttatchedEvent attachedEvent:
                if (TryGetWater(attachedEvent.ObjectId, out var attached))
                {
                    Index(attached);
                    // The room is shown the new water with this state (its add, or the room's
                    // furni list), so only the neighbours it changes are announced.
                    await RecomputeAsync(attached, announce: false, ct);
                    await RecomputeNeighborsAsync(attached, ct);
                    await SettleFloatingAsync(_tilesByItem[attached], ct);
                }
                break;
            case RoomItemDetachedEvent detachedEvent:
                if (TryGetTrackedWater(detachedEvent.ObjectId, out var detached))
                {
                    var oldTiles = new List<int>(GetAffectedTiles(detached));
                    var oldFootprint = _tilesByItem[detached];
                    Unindex(detached);
                    await RecomputeAtTilesAsync(oldTiles, ct);
                    await SettleFloatingAsync(oldFootprint, ct);
                }
                break;
            case RoomItemMovedEvent movedEvent:
                if (TryGetWater(movedEvent.ObjectId, out var movedWater))
                {
                    var oldTiles = new List<int>(GetAffectedTiles(movedWater));
                    var oldFootprint = _tilesByItem[movedWater];
                    Unindex(movedWater);
                    Index(movedWater);
                    await RecomputeAsync(movedWater, announce: true, ct);
                    await RecomputeAtTilesAsync(oldTiles, ct);
                    await RecomputeAtTilesAsync(GetAffectedTiles(movedWater), ct);
                    await SettleFloatingAsync([.. oldFootprint, .. _tilesByItem[movedWater]], ct);
                }
                break;
            case RoomItemStateChangedEvent stateEvent
                when TryGetWater(stateEvent.ObjectId, out var changed):
                await RecomputeAsync(changed, announce: true, ct);
                break;
        }
    }

    /// <summary>
    /// Whether a floor item stands on water: every tile under it holds a water area whose top is
    /// the item's altitude. One lifted off the water (on a block, or a lily) does not.
    /// </summary>
    public bool IsOnWater(IRoomFloorItem item)
    {
        foreach (var (x, y) in FloorFootprint.Of(item).Tiles())
        {
            if (
                !MapModule.InBounds(x, y)
                || !_itemsByTile.TryGetValue(MapModule.ToIdx(x, y), out var waters)
                || !waters.Any(water => water.Z + water.GetStackHeight() == item.Z)
            )
                return false;
        }

        return true;
    }

    /// <summary>
    /// Has the floating furni on these tiles look at the water under them again. The room is
    /// told once it has read its furni; while it reads them, water that comes in after a furni on
    /// it only sets the state the room will be shown.
    /// </summary>
    private async Task SettleFloatingAsync(IEnumerable<int> tileIds, CancellationToken ct)
    {
        var floating = new List<FurnitureFloatingLogic>();

        foreach (var idx in tileIds.Distinct())
        foreach (var item in FurniModule.GetFloorItemsOnTile(idx))
            if (item.Logic is FurnitureFloatingLogic logic && !floating.Contains(logic))
                floating.Add(logic);

        foreach (var logic in floating)
        {
            ct.ThrowIfCancellationRequested();

            await logic.SettleAsync(announce: State.IsFurniLoaded);
        }
    }

    private bool TryGetWater(RoomObjectId id, out IRoomFloorItem item)
    {
        if (
            State.ItemsById.TryGetValue(id, out var found)
            && found is IRoomFloorItem floor
            && floor.Logic is FurnitureWaterAreaLogic
        )
        {
            item = floor;
            return true;
        }

        item = null!;
        return false;
    }

    private bool TryGetTrackedWater(RoomObjectId id, out IRoomFloorItem item) =>
        _waterById.TryGetValue(id, out item!);

    private void Index(IRoomFloorItem item)
    {
        if (_tilesByItem.ContainsKey(item))
            return;

        var tiles = new List<int>();
        foreach (var (x, y) in FloorFootprint.Of(item).Tiles())
        {
            if (!MapModule.InBounds(x, y))
                continue;

            var idx = MapModule.ToIdx(x, y);
            tiles.Add(idx);
            (_itemsByTile.TryGetValue(idx, out var items) ? items : (_itemsByTile[idx] = [])).Add(
                item
            );
        }

        _tilesByItem[item] = tiles;
        _waterById[item.ObjectId] = item;
        _footprintByItem[item] = FloorFootprint.Of(item);
    }

    private void Unindex(IRoomFloorItem item)
    {
        if (!_tilesByItem.Remove(item, out var tiles))
            return;

        _waterById.Remove(item.ObjectId);
        _footprintByItem.Remove(item);

        foreach (var idx in tiles)
            if (
                _itemsByTile.TryGetValue(idx, out var items)
                && (items.Remove(item) && items.Count == 0)
            )
                _itemsByTile.Remove(idx);
    }

    private async Task RecomputeNeighborsAsync(IRoomFloorItem item, CancellationToken ct)
    {
        await RecomputeAtTilesAsync(GetAffectedTiles(item), ct);
    }

    private async Task RecomputeAtTilesAsync(IEnumerable<int> tileIds, CancellationToken ct)
    {
        var seen = new HashSet<IRoomFloorItem>();
        foreach (var idx in tileIds)
            if (_itemsByTile.TryGetValue(idx, out var items))
                foreach (var candidate in items)
                    if (seen.Add(candidate))
                        await RecomputeAsync(candidate, announce: true, ct);
    }

    private IEnumerable<int> GetRingTiles(IRoomFloorItem item)
    {
        return GetRingTiles(_footprintByItem[item]);
    }

    private IEnumerable<int> GetRingTiles(FloorFootprint footprint)
    {
        for (var x = footprint.X - 1; x <= footprint.X + footprint.Width; x++)
        {
            if (MapModule.InBounds(x, footprint.Y - 1))
                yield return MapModule.ToIdx(x, footprint.Y - 1);
            if (MapModule.InBounds(x, footprint.Y + footprint.Length))
                yield return MapModule.ToIdx(x, footprint.Y + footprint.Length);
        }

        for (var y = footprint.Y; y < footprint.Y + footprint.Length; y++)
        {
            if (MapModule.InBounds(footprint.X - 1, y))
                yield return MapModule.ToIdx(footprint.X - 1, y);
            if (MapModule.InBounds(footprint.X + footprint.Width, y))
                yield return MapModule.ToIdx(footprint.X + footprint.Width, y);
        }
    }

    private IEnumerable<int> GetAffectedTiles(IRoomFloorItem item)
    {
        foreach (var idx in _tilesByItem[item])
            yield return idx;

        foreach (var idx in GetRingTiles(_footprintByItem[item]))
            yield return idx;
    }

    private async Task RecomputeAsync(IRoomFloorItem item, bool announce, CancellationToken ct)
    {
        if (item.Logic is not FurnitureWaterAreaLogic water)
            return;

        var footprint = FloorFootprint.Of(item);
        var mask = WaterAreaMask.Build(footprint.Width, footprint.Length, (x, y) =>
            JoinsAt(
                item,
                x + footprint.X,
                y + footprint.Y,
                corner: (x < 0 || x >= footprint.Width) && (y < 0 || y >= footprint.Length)
            )
        );

        var old = water.GetState();
        water.SetDerivedState(mask);
        if (announce && old != mask && _roomGrain._roomOutbound is not null)
            await item.Logic.Context.RefreshStuffDataAsync();
    }

    /// <summary>
    /// Whether a water area's shore leaves out the side toward a tile: the same water is there at
    /// the same height, or no floor is (a wall, a hole in the model, or past the map's edge).
    /// The shore bitmap reaches past the tile, so drawn toward a wall it climbs it; Habbo draws
    /// water against a wall or the floor's edge with no shore.
    /// <para>
    /// A <paramref name="corner"/> (a tile only diagonal to the water) joins the same water only.
    /// It draws no shore of its own: it says how the shore beside it ends, cut square through the
    /// water's corner as if water went on round it, or cut along the side next to it. A wall
    /// there cut the shore of a pool's floor side square at the foot of the wall.
    /// </para>
    /// </summary>
    private bool JoinsAt(IRoomFloorItem source, int x, int y, bool corner)
    {
        if (!MapModule.InBounds(x, y))
            return !corner;

        var idx = MapModule.ToIdx(x, y);
        if (!corner && MapModule.IsTileDisabled(idx))
            return true;

        if (!_itemsByTile.TryGetValue(idx, out var items))
            return false;

        foreach (var item in items)
            if (
                !ReferenceEquals(item, source)
                && item.Logic is FurnitureWaterAreaLogic
                && item.Definition.Id == source.Definition.Id
                && item.Z == source.Z
            )
                return true;

        return false;
    }
}
