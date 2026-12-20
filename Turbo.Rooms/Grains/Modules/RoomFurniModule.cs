using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Rooms.Grains.Modules;

public sealed partial class RoomFurniModule(RoomGrain roomGrain) : RoomGrainComponent(roomGrain)
{
    private readonly List<IRoomPlacementLimit> _placementLimits = [];

    /// <summary>A system that caps its own kind of furni registers here; see <see cref="IRoomPlacementLimit"/>.</summary>
    public void RegisterPlacementLimit(IRoomPlacementLimit limit) => _placementLimits.Add(limit);

    private readonly List<IRoomPickupLimit> _pickupLimits = [];

    /// <summary>A system that keeps its own kind of furni from some players registers here; see <see cref="IRoomPickupLimit"/>.</summary>
    public void RegisterPickupLimit(IRoomPickupLimit limit) => _pickupLimits.Add(limit);

    // Read access for the systems that are not this module (wired above all). They ask here
    // instead of reading the room state, so how furni is indexed can change in one place.

    /// <summary>Every floor and wall item in the room.</summary>
    public IReadOnlyCollection<IRoomItem> Items => State.ItemsById.Values;

    public int ItemCount => State.ItemsById.Count;

    /// <inheritdoc cref="RoomItemIndex.LogicsOf{T}"/>
    public ImmutableArray<T> LogicsOf<T>()
        where T : class => State.ItemsById.LogicsOf<T>();

    /// <summary>
    /// <see cref="LogicsOf{T}"/> and the ones that stand off the map
    /// (<see cref="RoomOffMapItems"/>) after them. For whoever looks a logic up by what it is
    /// rather than where it stands, as wired does its variables and add-ons.
    /// </summary>
    public ImmutableArray<T> LogicsOfAll<T>()
        where T : class =>
        State.OffMapItems.LogicsOf<T>() is { IsEmpty: false } offMap
            ? LogicsOf<T>().AddRange(offMap)
            : LogicsOf<T>();

    public bool HasItem(RoomObjectId itemId) => State.ItemsById.ContainsKey(itemId);

    /// <summary><see cref="HasItem"/>, or an item that stands off the map.</summary>
    public bool HasItemAnywhere(RoomObjectId itemId) =>
        HasItem(itemId) || State.OffMapItems.ContainsKey(itemId);

    /// <inheritdoc cref="RoomLiveState.ItemsVersion"/>
    public long ItemsVersion => State.ItemsVersion;

    /// <summary>One of <see cref="Items"/> by id. An item off the map is not found here.</summary>
    public bool TryGetItem(RoomObjectId itemId, [NotNullWhen(true)] out IRoomItem? item) =>
        State.ItemsById.TryGetValue(itemId, out item);

    /// <summary>
    /// An item of the room by id: one of <see cref="Items"/>, or one that stands off the map
    /// (<see cref="RoomOffMapItems"/>). Only for a caller that can do without the item having a
    /// tile, a client or a row: whatever moves, sends, picks up or saves an item asks
    /// <see cref="TryGetItem"/>, which is why that is the short name.
    /// </summary>
    public bool TryGetItemAnywhere(RoomObjectId itemId, [NotNullWhen(true)] out IRoomItem? item)
    {
        if (State.ItemsById.TryGetValue(itemId, out item))
            return true;

        if (State.OffMapItems.TryGetValue(itemId, out var offMap))
        {
            item = offMap;

            return true;
        }

        return false;
    }

    public bool TryGetFloorItem(RoomObjectId itemId, [NotNullWhen(true)] out IRoomFloorItem? item)
    {
        item = null;

        if (!TryGetItem(itemId, out var found) || found is not IRoomFloorItem floorItem)
            return false;

        item = floorItem;

        return true;
    }

    /// <inheritdoc cref="TryGetItemAnywhere"/>
    public bool TryGetFloorItemAnywhere(
        RoomObjectId itemId,
        [NotNullWhen(true)] out IRoomFloorItem? item
    )
    {
        item = null;

        if (!TryGetItemAnywhere(itemId, out var found) || found is not IRoomFloorItem floorItem)
            return false;

        item = floorItem;

        return true;
    }

    /// <summary>
    /// The stack a floor item stands on, as <see cref="GetFloorItemsOnTile"/> takes it: its
    /// tile, or its off-map stack.
    /// </summary>
    public int StackIdOf(IRoomFloorItem item) =>
        State.OffMapItems.StackOf(item.ObjectId) ?? MapModule.ToIdx(item.X, item.Y);

    /// <summary>
    /// The floor items stacked on a tile, or standing on an off-map stack when
    /// <paramref name="tileIdx"/> names one; none for a tile outside the room.
    /// </summary>
    public IEnumerable<IRoomFloorItem> GetFloorItemsOnTile(int tileIdx)
    {
        if (RoomOffMapItems.IsStackId(tileIdx))
        {
            foreach (var offMap in State.OffMapItems.OnStack(tileIdx))
                yield return offMap;

            yield break;
        }

        if (!MapModule.InBounds(tileIdx))
            yield break;

        foreach (var itemId in State.TileFloorStacks[tileIdx])
        {
            if (TryGetFloorItem(itemId, out var item))
                yield return item;
        }
    }

    /// <summary>Whether this item is the top of the stack on a tile, the one an avatar there stands on.</summary>
    public bool IsHighestOnTile(IRoomFloorItem item, int tileIdx) =>
        MapModule.InBounds(tileIdx) && State.TileHighestFloorItems[tileIdx] == item.ObjectId;

    /// <summary>
    /// Whether some furni in the room lets this player build where a floor item of this size
    /// would stand (see <see cref="IRoomBuildArea"/>). Only asked once room rights said no.
    /// </summary>
    public bool HasBuildAreaRights(
        PlayerId playerId,
        IRoomFloorItem item,
        int x,
        int y,
        Rotation rot
    )
    {
        if (
            !MapModule.GetTileIdForSize(
                x,
                y,
                rot,
                item.Definition.Width,
                item.Definition.Length,
                out var tileIds
            )
        )
            return false;

        return LogicsOf<IRoomBuildArea>().Any(area => area.GrantsBuildRights(playerId, tileIds));
    }

    /// <summary>
    /// Asks every registered limit before a new item is placed; a refusal throws. Only the two
    /// placement entry points call it (<see cref="PlaceFloorItemAsync"/>,
    /// <see cref="PlaceWallItemAsync"/>), once the item has its logic, which is how a limit
    /// recognises its own kind. Asked before that, as it used to be, it recognised nothing.
    /// </summary>
    private void EnsureWithinPlacementLimits(IRoomItem item)
    {
        foreach (var limit in _placementLimits)
            limit.EnsureCanPlace(item);
    }

    /// <summary>
    /// The first registered limit's refusal of this player picking this item up, the message they
    /// are shown; null when every limit lets them. Picking one furni up and ejecting everybody's
    /// both ask here.
    /// </summary>
    public async Task<string?> GetPickUpRefusalAsync(ActionContext ctx, IRoomItem item)
    {
        foreach (var limit in _pickupLimits)
            if (await limit.GetPickUpRefusalAsync(ctx, item) is { } refusal)
                return refusal;

        return null;
    }

    public ImmutableDictionary<PlayerId, string> GetOwnerNames() =>
        State.OwnerNamesById.ToImmutableDictionary();

    public Task<int> GetItemCountByOwnerAsync(PlayerId ownerId, CancellationToken ct) =>
        Task.FromResult(Items.Count(item => item.OwnerId == ownerId));

    /// <summary>
    /// The room an item stands in right now, this room or any other; null while it sits in an
    /// inventory. Paired furni (teleporters) use it to find where their pair leads.
    /// </summary>
    public async Task<RoomId?> GetRoomIdOfItemAsync(int itemId, CancellationToken ct)
    {
        if (State.ItemsById.ContainsKey(itemId))
            return _roomGrain.RoomId;

        await using var dbCtx = await _roomGrain._dbCtxFactory.CreateDbContextAsync(ct);

        var roomId = await dbCtx
            .Furnitures.AsNoTracking()
            .Where(x => x.Id == itemId)
            .Select(x => x.RoomEntityId)
            .FirstOrDefaultAsync(ct);

        return roomId is > 0 ? RoomId.Parse(roomId.Value) : null;
    }

    /// <summary>
    /// Where an item that does not stand in this room is kept: another room, its owner's
    /// inventory (no room), or inside another furni (a wired chest, a present), which is in
    /// neither. Null when it stands here or no longer exists. A paired furni asks before it has
    /// its other half let go: that half's data is its room's or its inventory's, and this room
    /// asks them rather than change it.
    /// </summary>
    internal async Task<(RoomId? RoomId, PlayerId OwnerId, bool IsHeld)?> FindOutsideRoomAsync(
        int itemId,
        CancellationToken ct
    )
    {
        if (State.ItemsById.ContainsKey(itemId))
            return null;

        await using var dbCtx = await _roomGrain._dbCtxFactory.CreateDbContextAsync(ct);

        var row = await dbCtx
            .Furnitures.AsNoTracking()
            .Where(x => x.Id == itemId)
            .Select(x => new
            {
                x.RoomEntityId,
                x.PlayerEntityId,
                x.ChestItemEntityId,
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
            return null;

        return (
            row.RoomEntityId is > 0 ? RoomId.Parse(row.RoomEntityId.Value) : null,
            row.PlayerEntityId,
            row.ChestItemEntityId is not null
        );
    }

    /// <summary>
    /// Creates a brand-new wall item directly in the room, for furniture the room produces
    /// itself (a note pinned to a post-it wall), through the furniture custody under
    /// <paramref name="cause"/>. The row is written first so the object id is the database id;
    /// the persistence grain keeps it updated from then on like any other item.
    /// </summary>
    public async Task<bool> CreateWallItemAsync(
        ActionContext ctx,
        FurnitureDefinitionSnapshot definition,
        PlayerId ownerId,
        WallPosition position,
        string extraDataJson,
        StuffDataSnapshot stuffData,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var created = (
            await _roomGrain._custody.CreateInRoomAsync(
                _roomGrain.RoomId,
                ownerId,
                [
                    new FurniToPlace(
                        new FurniToMake(definition.Id, extraDataJson),
                        new RoomPosition(
                            position.X,
                            position.Y,
                            position.Z,
                            position.Rotation,
                            position.WallOffset
                        )
                    ),
                ],
                cause,
                ct
            )
        )[0];

        // No owner name: the room fills it in from its own table as the item attaches.
        var snapshot = new FurnitureItemSnapshot
        {
            ItemId = created.Id,
            SpriteId = definition.SpriteId,
            OwnerId = ownerId,
            OwnerName = string.Empty,
            Definition = definition,
            StuffData = stuffData,
            ExtraData = created.ExtraDataJson ?? string.Empty,
            SecondsToExpiration = -1,
            HasRentPeriodStarted = false,
            RoomId = _roomGrain.RoomId,
        };

        var made = _roomGrain._itemsLoader.CreateFromFurnitureItemSnapshot(snapshot);
        var placed = false;

        try
        {
            if (made is not IRoomWallItem item)
                return false;

            placed = await PlaceWallItemAsync(
                ctx,
                item,
                position.X,
                position.Y,
                position.Z,
                position.WallOffset,
                position.Rotation,
                ct
            );

            return placed;
        }
        finally
        {
            // The row already says the item is in this room, so an item the room refused (a
            // placement limit, a bad spot) would appear on the next load. It goes again, under
            // the same cause after its creation.
            if (!placed)
                await _roomGrain
                    ._grainFactory.GetRoomPersistenceGrain(_roomGrain.RoomId)
                    .WriteUseAsync(
                        _roomGrain.RoomId,
                        new UsedUpItem(made.GetSnapshot(), cause.StartingAt(cause.FirstSeq + 1)),
                        [],
                        ct
                    );
        }
    }

    internal async Task EnsureFurniLoadedAsync(CancellationToken ct)
    {
        if (State.IsFurniLoaded)
            return;

        var (floorItems, wallItems, ownerNames) = await _roomGrain._itemsLoader.LoadByRoomIdAsync(
            _roomGrain.RoomId,
            ct
        );

        foreach (var (id, name) in ownerNames)
            State.OwnerNamesById.TryAdd(id, name);

        State.LeftOutItemIds.Clear();
        State.IsTileComputationPaused = true;

        try
        {
            foreach (var item in floorItems)
                await AttachLoadedItemAsync(item, ct);
        }
        finally
        {
            State.IsTileComputationPaused = false;
        }

        MapModule.ComputeAllTiles();
        State.DirtyHeightTileIds.Clear();
        State.DirtyHeightSentValues.Clear();

        foreach (var item in wallItems)
            await AttachLoadedItemAsync(item, ct);

        CaptureLoadedItems();

        State.IsFurniLoaded = true;
    }

    /// <summary>
    /// Takes a furni the room read from the database into it. One that cannot be is logged and
    /// left out, its row as it was, and the room loads without it; the next load tries it again.
    /// </summary>
    private async Task AttachLoadedItemAsync(IRoomItem item, CancellationToken ct)
    {
        // A load cut short (whoever was on the way in gave up) is taken up where it stopped.
        if (HasItem(item.ObjectId))
            return;

        try
        {
            if (await ObjectModule.AttatchObjectAsync(item, ct))
                return;

            Logger.LogError(
                "Item {ItemId} ({DefinitionName}) names no logic and is left out of room {RoomId}",
                item.ObjectId,
                item.Definition.Name,
                _roomGrain.RoomId
            );
        }
        catch (Exception ex)
            when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Logger.LogError(
                ex,
                "Item {ItemId} ({DefinitionName}, logic {LogicType}) failed to load and is left out of room {RoomId}",
                item.ObjectId,
                item.Definition.Name,
                item.Definition.LogicName,
                _roomGrain.RoomId
            );
        }

        State.LeftOutItemIds.Add(item.ObjectId);
    }

    /// <summary>
    /// Remembers every furni as it was loaded, for a wired menu rollback. A temporary furni has
    /// no row to put back.
    /// </summary>
    internal void CaptureLoadedItems()
    {
        var snapshots = State.LoadedItemSnapshots;

        snapshots.Clear();

        foreach (var item in State.ItemsById.Values)
        {
            if (!item.IsTemporary)
                snapshots[item.ObjectId] = item.GetSnapshot();
        }
    }

    public Task<RoomItemSnapshot?> GetItemSnapshotByIdAsync(
        RoomObjectId objectId,
        CancellationToken ct
    ) =>
        Task.FromResult(
            State.ItemsById.TryGetValue(objectId, out var item) ? item.GetSnapshot() : null
        );
}
