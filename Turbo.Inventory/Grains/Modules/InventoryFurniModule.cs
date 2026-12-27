using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Extensions;
using Turbo.Furniture.Custody;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Inventory.Factories;
using Turbo.Primitives.Inventory.Furniture;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Inventory.Grains.Modules;

/// <summary>
/// The furniture a player keeps in the inventory (rows in no room). Same rules as the pet and
/// bot modules: the section loads on first use, the row is written before the list changes,
/// and the presence is told once per change, not once per item. The furniture custody writes
/// every row, under the cause the caller gives, a post-it pad's sheet count included.
/// </summary>
internal sealed partial class InventoryFurniModule(
    InventoryGrain inventoryGrain,
    InventoryLiveState liveState,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IFurnitureCustody custody,
    IInventoryFurnitureLoader furnitureLoader,
    IFurnitureDefinitionProvider definitionProvider,
    ILogger logger
) : InventoryGrainComponent(inventoryGrain)
{
    private readonly InventoryLiveState _state = liveState;
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;
    private readonly IFurnitureCustody _custody = custody;
    private readonly IInventoryFurnitureLoader _furnitureLoader = furnitureLoader;
    private readonly IFurnitureDefinitionProvider _definitionProvider = definitionProvider;
    private readonly ILogger _logger = logger;

    public async Task EnsureReadyAsync(CancellationToken ct)
    {
        await ReconcileTradesAsync(ct);
        if (_state.IsFurnitureReady)
            return;

        await LoadFurnitureAsync(ct);
    }

    private async Task LoadFurnitureAsync(CancellationToken ct)
    {
        var receivesBefore = _state.FurnitureReceiveCount;
        var items = await _furnitureLoader.LoadByPlayerIdAsync(
            PlayerId,
            await GetOwnerNameAsync(ct),
            ct
        );

        _state.FurnitureById.Clear();

        foreach (var item in items)
            _state.FurnitureById[item.ItemId] = item;

        // A receive landed while the rows were read, and they may not include it: serve this
        // call from what was read and load again next time.
        _state.IsFurnitureReady = receivesBefore == _state.FurnitureReceiveCount;
    }

    public async Task<ImmutableArray<FurnitureItemSnapshot>> GetAllAsync(CancellationToken ct)
    {
        await EnsureReadyAsync(ct);

        return [.. _state.FurnitureById.Values.Select(x => x.GetSnapshot())];
    }

    public async Task<FurnitureItemSnapshot?> GetAsync(RoomObjectId itemId, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);

        return _state.FurnitureById.TryGetValue(itemId, out var item) ? item.GetSnapshot() : null;
    }

    /// <summary>The items of these ids held here; ids not held are left out.</summary>
    public async Task<ImmutableArray<FurnitureItemSnapshot>> GetManyAsync(
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    )
    {
        await EnsureReadyAsync(ct);

        var found = ImmutableArray.CreateBuilder<FurnitureItemSnapshot>(itemIds.Length);

        foreach (var itemId in itemIds)
        {
            if (_state.FurnitureById.TryGetValue(itemId, out var item))
                found.Add(item.GetSnapshot());
        }

        return found.ToImmutable();
    }

    /// <summary>
    /// How many furni the player owns, wherever each is. Counted from the rows: this section's
    /// list holds only the furni in no room, and it is not loaded for this.
    /// </summary>
    public async Task<int> CountOwnedAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        return await dbCtx
            .Furnitures.AsNoTracking()
            .CountAsync(x => x.PlayerEntityId == PlayerId.Value, ct);
    }

    /// <summary>
    /// The rooms where the player's own furni stand, with how many stand in each, most first and
    /// at most <c>FurniByRoomMaxRooms</c> (the By Room tab). Counted from the rows, which placing
    /// and picking up write at once; borrowed and temporary furni have none. The rooms come from
    /// the navigator, which leaves out a room that no longer exists.
    /// </summary>
    public async Task<ImmutableArray<FurnitureRoomSnapshot>> GetRoomsAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var counts = await dbCtx
            .Furnitures.AsNoTracking()
            .Where(x => x.PlayerEntityId == PlayerId.Value && x.RoomEntityId != null)
            .GroupBy(x => x.RoomEntityId!.Value)
            .Select(x => new { RoomId = x.Key, Count = x.Count() })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.RoomId)
            .Take(Config.FurniByRoomMaxRooms)
            .ToListAsync(ct);

        if (counts.Count == 0)
            return [];

        var rooms = await Navigator.GetRoomsByIdsAsync(
            [.. counts.Select(x => RoomId.Parse(x.RoomId))],
            ct
        );

        return
        [
            .. counts
                .Where(x => rooms.ContainsKey(RoomId.Parse(x.RoomId)))
                .Select(x =>
                {
                    var room = rooms[RoomId.Parse(x.RoomId)];

                    return new FurnitureRoomSnapshot
                    {
                        RoomId = room.RoomId,
                        RoomName = room.Name,
                        OwnerName =
                            room.HideOwner && room.OwnerId != PlayerId
                                ? string.Empty
                                : room.OwnerName,
                        DoorMode = room.ListedDoorMode,
                        FurnitureCount = x.Count,
                    };
                }),
        ];
    }

    /// <summary>
    /// How many of the player's own furni stand in <paramref name="roomId"/>, from the rows: a
    /// cheap check before a room is asked (and loaded) to send them back.
    /// </summary>
    public async Task<int> CountInRoomAsync(RoomId roomId, CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        return await dbCtx
            .Furnitures.AsNoTracking()
            .CountAsync(
                x => x.PlayerEntityId == PlayerId.Value && x.RoomEntityId == roomId.Value,
                ct
            );
    }

    /// <summary>
    /// Items picked up from a room; the room has already released the rows. Items owned by
    /// someone else are refused. Returns how many were listed.
    /// </summary>
    public async Task<int> AddFromRoomItemsAsync(
        ImmutableArray<RoomItemSnapshot> snapshots,
        CancellationToken ct
    )
    {
        if (snapshots.IsDefaultOrEmpty)
            return 0;

        await EnsureReadyAsync(ct);

        var items = new List<IFurnitureItem>(snapshots.Length);

        foreach (var snapshot in snapshots)
        {
            if (snapshot.OwnerId != PlayerId)
            {
                _logger.LogWarning(
                    "Item {ItemId} of player {OwnerId} was handed to the inventory of player {PlayerId}; refused",
                    snapshot.ObjectId,
                    snapshot.OwnerId,
                    PlayerId
                );

                continue;
            }

            items.Add(_furnitureLoader.CreateFromRoomItemSnapshot(snapshot));
        }

        return await AddAsync(items, ct);
    }

    public async Task ReleaseAsync(ImmutableArray<RoomObjectId> itemIds, CancellationToken ct)
    {
        if (itemIds.IsDefaultOrEmpty)
            return;

        await EnsureReadyAsync(ct);

        ImmutableArray<RoomObjectId> released =
        [
            .. itemIds.Where(itemId => _state.FurnitureById.Remove(itemId)),
        ];

        if (released.IsEmpty)
            return;

        await SendRemovedAsync(released, ct);
    }

    public async Task<bool> RemoveAsync(RoomObjectId itemId, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);

        if (!_state.FurnitureById.Remove(itemId))
            return false;

        await SendRemovedAsync([itemId], ct);

        return true;
    }

    /// <summary>
    /// Uses an item up (a room paper applied to a room): its row is deleted, then it leaves the
    /// list. Only an item held here, in no room and no chest, is deleted; null otherwise.
    /// </summary>
    public async Task<FurnitureItemSnapshot?> ConsumeAsync(
        RoomObjectId itemId,
        MovementCause cause,
        CancellationToken ct
    )
    {
        await EnsureReadyAsync(ct);

        if (!_state.FurnitureById.TryGetValue(itemId, out var item))
            return null;

        var snapshot = item.GetSnapshot();

        if (!await _custody.DestroyInInventoryAsync(PlayerId, snapshot, cause, ct))
        {
            _logger.LogWarning(
                "Furniture {ItemId} is listed in the inventory of player {PlayerId} but has no row there; not used up",
                itemId,
                PlayerId
            );

            return null;
        }

        _state.FurnitureById.Remove(itemId);

        await SendRemovedAsync([itemId], ct);

        return snapshot;
    }

    /// <summary>
    /// All of the items used up in one transaction, or none: a craft whose ingredients went one
    /// at a time lost the ones before an ingredient that had gone, and made nothing.
    /// </summary>
    public async Task<ImmutableArray<FurnitureItemSnapshot>> ConsumeAllAsync(
        ImmutableArray<RoomObjectId> itemIds,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var taken = await HeldAsync(itemIds, ct);

        if (taken.IsEmpty)
            return [];

        if (!await _custody.DestroyInInventoryAsync(PlayerId, taken, cause, ct))
        {
            _logger.LogWarning(
                "Furniture {ItemIds} of player {PlayerId} is not all in the inventory's rows; none used up",
                itemIds,
                PlayerId
            );

            return [];
        }

        foreach (var itemId in itemIds)
            _state.FurnitureById.Remove(itemId);

        await SendRemovedAsync([.. itemIds], ct);

        return taken;
    }

    /// <summary>
    /// Uses up all of these items and makes a prize in their place, loose or in
    /// <paramref name="box"/>, in one transaction that also closes the charge: all of it or none.
    /// Null, with nothing changed, unless every id is held here.
    /// </summary>
    public async Task<FurnitureItemSnapshot?> RecycleAsync(
        ImmutableArray<RoomObjectId> itemIds,
        FurnitureDefinitionSnapshot prize,
        (FurnitureDefinitionSnapshot Definition, string ExtraDataJson)? box,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var used = await HeldAsync(itemIds, ct);

        if (used.IsEmpty)
            return null;

        var content = new FurniToMake(prize.Id, null);
        var prizeCause = cause.StartingAt(cause.FirstSeq + used.Length);

        var made = await _dbCtxFactory.InTransactionAsync(
            async dbCtx =>
            {
                if (!await _custody.DestroyInInventoryAsync(dbCtx, PlayerId, used, cause, ct))
                    return UnitOfWork.Rollback<CustodyFurni?>(null);

                var row = box is { } wrapping
                    ? await _custody.CreatePresentInInventoryAsync(
                        dbCtx,
                        PlayerId,
                        new FurniToMake(wrapping.Definition.Id, wrapping.ExtraDataJson),
                        content,
                        prizeCause,
                        ct
                    )
                    : (
                        await _custody.CreateInInventoryAsync(
                            dbCtx,
                            PlayerId,
                            [content],
                            prizeCause,
                            ct
                        )
                    )[0];

                dbCtx.HandOverPaid(cause);

                return UnitOfWork.Commit<CustodyFurni?>(row);
            },
            ct
        );

        if (made is null)
        {
            _logger.LogWarning(
                "Furniture {ItemIds} of player {PlayerId} is not all in the inventory's rows; none recycled",
                itemIds,
                PlayerId
            );

            return null;
        }

        foreach (var itemId in itemIds)
            _state.FurnitureById.Remove(itemId);

        await SendRemovedAsync([.. itemIds], ct);

        return (await ListGrantedAsync([made], [box?.Definition ?? prize], ct))[0];
    }

    /// <summary>All of these items as they are held here, or none when one is not or is named twice.</summary>
    private async Task<ImmutableArray<FurnitureItemSnapshot>> HeldAsync(
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    )
    {
        await EnsureReadyAsync(ct);

        if (itemIds.IsEmpty || itemIds.Distinct().Count() != itemIds.Length)
            return [];

        var held = ImmutableArray.CreateBuilder<FurnitureItemSnapshot>(itemIds.Length);

        foreach (var itemId in itemIds)
        {
            if (!_state.FurnitureById.TryGetValue(itemId, out var item))
                return [];

            held.Add(item.GetSnapshot());
        }

        return held.MoveToImmutable();
    }

    /// <summary>
    /// One sheet off a post-it pad held here. A pad of several sheets keeps one fewer: its row
    /// first, then its item, and the client sets the count it is told (Flash
    /// <c>IncomingMessages.onPostItPlaced</c> -> <c>FurniModel.updatePostItCount</c>), which it
    /// applies itself, so no list update goes with it. The last sheet is the pad itself, used up
    /// as a room paper is (<see cref="ConsumeAsync"/>). Null when no pad of that id is held here.
    /// </summary>
    public async Task<PostItSheetTakenSnapshot?> TakePostItSheetAsync(
        RoomObjectId padId,
        MovementCause cause,
        CancellationToken ct
    )
    {
        await EnsureReadyAsync(ct);

        if (
            !_state.FurnitureById.TryGetValue(padId, out var item)
            || !PostItPads.IsPad(item.Definition)
        )
        {
            _logger.LogWarning(
                "Player {PlayerId} holds no post-it pad {ItemId}; no sheet taken",
                PlayerId,
                padId
            );

            return null;
        }

        var pad = item.GetSnapshot();
        var sheets = PostItPads.SheetsOf(pad.StuffData);

        if (sheets <= 1)
            return await ConsumeAsync(padId, cause, ct) is null
                ? null
                : new PostItSheetTakenSnapshot { Pad = pad, SheetsLeft = 0 };

        return await SetPostItSheetsAsync(item, sheets - 1, ct)
            ? new PostItSheetTakenSnapshot { Pad = pad, SheetsLeft = sheets - 1 }
            : null;
    }

    /// <summary>
    /// A sheet <see cref="TakePostItSheetAsync"/> took, given back: the pad counts it again while it
    /// is still here, and otherwise (it went with its last sheet, or was traded or placed since) a
    /// pad of one sheet of its kind is made in its place.
    /// </summary>
    public async Task ReturnPostItSheetAsync(
        PostItSheetTakenSnapshot taken,
        MovementCause cause,
        CancellationToken ct
    )
    {
        await EnsureReadyAsync(ct);

        if (
            !taken.UsedUpPad
            && _state.FurnitureById.TryGetValue(taken.Pad.ItemId, out var item)
            && PostItPads.IsPad(item.Definition)
            && await SetPostItSheetsAsync(
                item,
                PostItPads.SheetsOf(item.GetSnapshot().StuffData) + 1,
                ct
            )
        )
            return;

        await GrantAsync([(taken.Pad.Definition, PostItPads.ExtraData(1))], cause, ct);
    }

    /// <summary>
    /// A pad now has <paramref name="sheets"/> left: written to its row, then to its item, then
    /// told to the client. False when the row is no longer this inventory's.
    /// </summary>
    private async Task<bool> SetPostItSheetsAsync(
        IFurnitureItem item,
        int sheets,
        CancellationToken ct
    )
    {
        var extraDataJson = PostItPads.ExtraData(sheets);

        if (!await _custody.SetExtraDataInInventoryAsync(PlayerId, item.ItemId, extraDataJson, ct))
        {
            _logger.LogWarning(
                "Post-it pad {ItemId} is listed in the inventory of player {PlayerId} but has no row there; its sheets were not counted",
                item.ItemId,
                PlayerId
            );

            return false;
        }

        _state.FurnitureById[item.ItemId] = _furnitureLoader.Create(
            item.ItemId,
            PlayerId,
            item.OwnerName,
            item.Definition,
            extraDataJson,
            item.GetSnapshot().CreatedAtUtc
        );

        await Presence.SendComposerAsync(
            new PostItPlacedEventMessageComposer { ItemId = item.ItemId, ItemsLeft = sheets },
            ct
        );

        return true;
    }

    /// <summary>
    /// A teleporter held here lets go of the half it names, which a relink paired with another:
    /// its link becomes no item, written to its row first and then to its item, as a pad's
    /// sheets are. The client is told nothing, as it is shown no link. False when no such
    /// teleporter is held here, or it names another item by now and is left as it is.
    /// </summary>
    public async Task<bool> ReleaseTeleportLinkAsync(
        RoomObjectId itemId,
        RoomObjectId formerPartnerId,
        CancellationToken ct
    )
    {
        await EnsureReadyAsync(ct);

        if (
            !_state.FurnitureById.TryGetValue(itemId, out var item)
            || !TeleportFurniture.IsTeleport(item.Definition.LogicName)
        )
        {
            _logger.LogInformation(
                "Player {PlayerId} holds no teleporter {ItemId}; its link to {FormerPartnerId} is not theirs to release",
                PlayerId,
                itemId,
                formerPartnerId
            );

            return false;
        }

        var link = FurnitureExtraDataSections.Read<RoomLinkerData>(
            item.ExtraData,
            item.Definition.ExtraData,
            RoomLinkerData.SECTION,
            _logger
        );

        // Pointed elsewhere since, or at nothing: not the pair that was broken.
        if (link is null || link.ItemId != formerPartnerId.Value)
            return false;

        // The row first: the released copy replaces the held one only once it is written.
        var released = _furnitureLoader.Create(
            item.ItemId,
            PlayerId,
            item.OwnerName,
            item.Definition,
            item.ExtraData.GetJsonString(),
            item.GetSnapshot().CreatedAtUtc
        );

        released.ExtraData.UpdateSection(RoomLinkerData.SECTION, link with { ItemId = 0 });

        if (
            !await _custody.SetExtraDataInInventoryAsync(
                PlayerId,
                item.ItemId,
                released.ExtraData.GetJsonString(),
                ct
            )
        )
        {
            _logger.LogWarning(
                "Teleporter {ItemId} is listed in the inventory of player {PlayerId} but has no row there; its link to {FormerPartnerId} was not released",
                item.ItemId,
                PlayerId,
                formerPartnerId
            );

            return false;
        }

        _state.FurnitureById[item.ItemId] = released;

        return true;
    }

    /// <summary>
    /// Creates one row per definition and lists the items. One insert and one presence call,
    /// however many items a purchase grants. A section that is not loaded is not loaded for
    /// this: the rows are written, a client holding the list is sent the items, and the next
    /// read loads them with everything else.
    /// </summary>
    public async Task<ImmutableArray<FurnitureItemSnapshot>> GrantAsync(
        IReadOnlyList<(FurnitureDefinitionSnapshot Definition, string? ExtraDataJson)> grants,
        MovementCause cause,
        CancellationToken ct
    )
    {
        if (grants.Count == 0)
            return [];

        var rows = await _custody.CreateInInventoryAsync(
            PlayerId,
            [.. grants.Select(grant => new FurniToMake(grant.Definition.Id, grant.ExtraDataJson))],
            cause,
            ct
        );

        return await ListGrantedAsync(rows, [.. grants.Select(grant => grant.Definition)], ct);
    }

    /// <summary>
    /// The rows of a bought offer's furni, in the caller's unit of work: the plain ones first, then
    /// the teleporters, each unit a linked pair. Once committed, <see cref="ListGrantedAsync"/>
    /// lists them with the definitions answered beside them.
    /// </summary>
    public async Task<BoughtFurni> InsertBoughtAsync(
        TurboDbContext dbCtx,
        IReadOnlyList<(FurnitureDefinitionSnapshot Definition, string? ExtraDataJson)> furni,
        IReadOnlyList<FurnitureDefinitionSnapshot> teleportPairs,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var rows = await _custody.CreateInInventoryAsync(
            dbCtx,
            PlayerId,
            [.. furni.Select(x => new FurniToMake(x.Definition.Id, x.ExtraDataJson))],
            cause,
            ct
        );
        var pairs = await _custody.CreateTeleportPairsInInventoryAsync(
            dbCtx,
            PlayerId,
            [.. teleportPairs.Select(definition => definition.Id)],
            cause.StartingAt(cause.FirstSeq + rows.Count),
            ct
        );

        return new BoughtFurni(
            [.. rows, .. pairs],
            [
                .. furni.Select(x => x.Definition),
                .. teleportPairs.SelectMany(definition => new[] { definition, definition }),
            ]
        );
    }

    /// <summary>
    /// Lists furni another service made for this player in a transaction of its own (a marketplace
    /// sale, a limited edition's serial). Ids no longer in this inventory are left out.
    /// </summary>
    public async Task<ImmutableArray<FurnitureItemSnapshot>> ListMadeAsync(
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    )
    {
        var ids = itemIds.Select(x => x.Value).ToList();

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var rows = await dbCtx
            .Furnitures.AsNoTracking()
            .Where(x =>
                ids.Contains(x.Id)
                && x.PlayerEntityId == PlayerId.Value
                && x.RoomEntityId == null
                && x.ChestItemEntityId == null
            )
            .OrderBy(x => x.Id)
            .Select(x => new CustodyFurni(
                x.Id,
                x.FurnitureDefinitionEntityId,
                x.ExtraData,
                x.CreatedAt
            ))
            .ToListAsync(ct);

        return rows.Count == 0
            ? []
            : await ListGrantedAsync(
                rows,
                [.. rows.Select(row => GetDefinitionOrThrow(row.DefinitionId))],
                ct
            );
    }

    /// <summary>
    /// A present and the item it holds, both or neither: the item is never left loose in the
    /// inventory, nor the present empty. Only the present is listed; the held row stays out of
    /// every inventory query until <see cref="UnwrapPresentAsync"/>.
    /// </summary>
    public async Task<FurnitureItemSnapshot> GrantPresentAsync(
        FurnitureDefinitionSnapshot present,
        string presentExtraDataJson,
        FurnitureDefinitionSnapshot content,
        string? contentExtraDataJson,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var presentRow = await _custody.CreatePresentInInventoryAsync(
            PlayerId,
            new FurniToMake(present.Id, presentExtraDataJson),
            new FurniToMake(content.Id, contentExtraDataJson),
            cause,
            ct
        );

        var granted = await ListGrantedAsync([presentRow], [present], ct);

        return granted[0];
    }

    /// <summary>
    /// Releases what a present holds into this inventory. The row is re-owned to this player as
    /// it is released: a present can change hands in a trade, and its contents go to whoever
    /// opens it.
    /// </summary>
    public async Task<FurnitureItemSnapshot?> UnwrapPresentAsync(
        RoomObjectId presentId,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var row = await _custody.TakeOutOfPresentAsync(PlayerId, presentId, cause, ct);

        if (row is null)
            return null;

        var definition = GetDefinitionOrThrow(row.DefinitionId);
        var listed = await ListGrantedAsync([row], [definition], ct);

        return listed[0];
    }

    /// <summary>
    /// Builds the items for rows just written and tells the owner. A section that is not
    /// loaded is not loaded for this: a client holding the list is sent the items, and the next
    /// read loads the rows with everything else.
    /// </summary>
    public async Task<ImmutableArray<FurnitureItemSnapshot>> ListGrantedAsync(
        IReadOnlyList<CustodyFurni> rows,
        IReadOnlyList<FurnitureDefinitionSnapshot> definitions,
        CancellationToken ct
    )
    {
        var ownerName = await GetOwnerNameAsync(ct);
        var items = new List<IFurnitureItem>(rows.Count);

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];

            items.Add(
                _furnitureLoader.Create(
                    row.Id,
                    PlayerId,
                    ownerName,
                    definitions[i],
                    row.ExtraDataJson,
                    row.CreatedAt
                )
            );
        }

        var snapshots = items.Select(x => x.GetSnapshot()).ToImmutableArray();

        // Only a loaded section is kept in step; an unloaded one reads these rows when it loads.
        if (_state.IsFurnitureReady)
            await AddAsync(items, ct);
        else
            await SendAddedOrUpdatedAsync(snapshots, ct);

        MarkUnseen(snapshots);

        return snapshots;
    }

    /// <summary>
    /// The whole list, in fragments, to the session that asked; from then on that session is
    /// kept in step item by item. A receive that lands while the rows are read may be missing
    /// from what was read: that list is sent as it is, then called stale, and the client asks
    /// again rather than being kept in step with a list that lacks an item.
    /// </summary>
    public async Task SendListAsync(SessionKey sessionKey, CancellationToken ct)
    {
        var items = await GetAllAsync(ct);
        var composers = ComposerFragments.Build(
            items,
            Config.FurnitureInventoryFragmentSize,
            (total, current, fragment) =>
                new FurniListEventMessageComposer
                {
                    TotalFragments = total,
                    CurrentFragment = current,
                    Items = fragment,
                }
        );

        // EnsureReadyAsync leaves the section unready only when a receive raced the read.
        if (_state.IsFurnitureReady)
        {
            _state.FurnitureListSessionKey = sessionKey;
        }
        else
        {
            _state.FurnitureListSessionKey = SessionKey.Invalid;
            composers.Add(new FurniListInvalidateEventMessageComposer());
        }

        _state.IsFurnitureListHolderKnown = true;

        await Presence.SendComposerAsync(composers, ct);
    }

    /// <summary>
    /// Items joined the section or changed in it. Only a client holding the list is told, with
    /// the items themselves; one that has not asked for it yet gets the rows with the rest when
    /// it does. The session that asked having gone, no later one is told until it asks itself.
    /// An activation that does not know whether a client holds the list (the one before it was
    /// collected while the player stayed online) calls the list stale once instead, so a client
    /// holding it asks again when the inventory next shows it (Flash <c>onFurniListInvalidate</c>).
    /// </summary>
    private async Task SendAddedOrUpdatedAsync(
        ImmutableArray<FurnitureItemSnapshot> items,
        CancellationToken ct
    )
    {
        var sessionKey = _state.FurnitureListSessionKey;

        if (items.IsDefaultOrEmpty)
            return;

        if (sessionKey == SessionKey.Invalid)
        {
            if (_state.IsFurnitureListHolderKnown)
                return;

            _state.IsFurnitureListHolderKnown = true;

            await Presence.SendComposerAsync(new FurniListInvalidateEventMessageComposer(), ct);

            return;
        }

        var sent = await Presence.TrySendComposerToSessionAsync(
            sessionKey,
            new FurniListAddOrUpdateEventMessageComposer { Items = items },
            ct
        );

        if (!sent && _state.FurnitureListSessionKey == sessionKey)
            _state.FurnitureListSessionKey = SessionKey.Invalid;
    }

    /// <summary>
    /// Items left the section: one removal, or one message naming them all. The client updates
    /// its grid, selection and buttons once for the second where it did so per item for each
    /// single removal (Flash <c>FurniModel.removeFurnis</c> against <c>removeFurni</c>).
    /// </summary>
    private Task SendRemovedAsync(ImmutableArray<RoomObjectId> itemIds, CancellationToken ct) =>
        itemIds.IsDefaultOrEmpty ? Task.CompletedTask
        : itemIds.Length == 1
            ? GrainFactory.SendComposerToPlayerAsync(
                PlayerId,
                new FurniListRemoveEventMessageComposer { ItemId = itemIds[0] },
                ct
            )
        : GrainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new FurniListRemoveMultipleEventMessageComposer { ItemIds = itemIds },
            ct
        );

    /// <summary>
    /// Furni the player received (bought, rewarded, traded in) is new until they open the tab;
    /// a pick-up from their own room is not, and never comes through here. A rental goes under
    /// the rentals tab. Told, never awaited: this runs where nothing may be awaited (a trade
    /// receipt is interleaved).
    /// </summary>
    private void MarkUnseen(IEnumerable<FurnitureItemSnapshot> snapshots) =>
        MarkUnseenAsync(snapshots, CancellationToken.None)
            .LogAndForget(_logger, "mark new furni for player {PlayerId}", PlayerId);

    private Task MarkUnseenAsync(
        IEnumerable<FurnitureItemSnapshot> snapshots,
        CancellationToken ct
    ) =>
        Task.WhenAll(
            snapshots
                .GroupBy(snapshot =>
                    snapshot.SecondsToExpiration > 0 || snapshot.HasRentPeriodStarted
                        ? UnseenItemCategory.RentedFurni
                        : UnseenItemCategory.OwnedFurni
                )
                .Select(byCategory =>
                    UnseenItems.AddAsync(
                        byCategory.Key,
                        [.. byCategory.Select(snapshot => snapshot.ItemId.Value)],
                        ct
                    )
                )
        );

    /// <summary>One item of a definition (a saddle taken off a horse, a harvested seed).</summary>
    public async Task<FurnitureItemSnapshot?> GrantAsync(
        int definitionId,
        string? extraDataJson,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var definition = _definitionProvider.TryGetDefinition(definitionId);

        if (definition is null)
        {
            _logger.LogError(
                "Furniture definition {DefinitionId} is missing; cannot grant it to player {PlayerId}",
                definitionId,
                PlayerId
            );

            return null;
        }

        var granted = await GrantAsync([(definition, extraDataJson)], cause, ct);

        return granted.Length > 0 ? granted[0] : null;
    }

    /// <summary>
    /// One item of a definition, once per <paramref name="reference"/> for this player
    /// (<see cref="IFurnitureCustody.CreateInInventoryOnceAsync"/>): false when it was granted
    /// under the reference already, or the definition is missing.
    /// </summary>
    public async Task<bool> GrantOnceAsync(
        int definitionId,
        string reference,
        MovementCause cause,
        CancellationToken ct
    )
    {
        if (_definitionProvider.TryGetDefinition(definitionId) is not { } definition)
            return false;

        var row = await _custody.CreateInInventoryOnceAsync(
            PlayerId,
            new FurniToMake(definition.Id, null),
            reference,
            cause,
            ct
        );

        if (row is null)
            return false;

        await ListGrantedAsync([row], [definition], ct);

        return true;
    }

    /// <summary>
    /// Moves items held here to another player (a completed trade). All or nothing: the rows
    /// change owner in one guarded statement, then both lists and both clients follow.
    /// </summary>
    public async Task<bool> TransferAsync(
        ImmutableArray<RoomObjectId> itemIds,
        PlayerId toPlayerId,
        MovementCause cause,
        CancellationToken ct
    )
    {
        if (itemIds.IsDefaultOrEmpty)
            return true;

        // Handing items to yourself would change nothing, and a trade never does it.
        if (toPlayerId == PlayerId)
        {
            _logger.LogWarning(
                "Player {PlayerId} was asked to transfer {Count} items to themselves; refused",
                PlayerId,
                itemIds.Length
            );

            return false;
        }

        await EnsureReadyAsync(ct);

        var items = new List<IFurnitureItem>(itemIds.Length);

        foreach (var itemId in itemIds)
        {
            if (!_state.FurnitureById.TryGetValue(itemId, out var item))
            {
                _logger.LogWarning(
                    "Player {PlayerId} no longer holds item {ItemId}; the transfer to {ToPlayerId} is refused",
                    PlayerId,
                    itemId,
                    toPlayerId
                );

                return false;
            }

            items.Add(item);
        }

        if (
            !await _custody.TransferBetweenInventoriesAsync(
                PlayerId,
                toPlayerId,
                [.. items.Select(x => x.GetSnapshot())],
                cause,
                ct
            )
        )
        {
            // The list and the rows disagree; reload rather than keep trading on it.
            _state.IsFurnitureReady = false;

            return false;
        }

        foreach (var item in items)
            _state.FurnitureById.Remove(item.ItemId);

        await SendRemovedAsync([.. items.Select(x => x.ItemId)], ct);
        await _inventoryGrain
            .GetInventoryOf(toPlayerId)
            .ReceiveFurnitureAsync([.. items.Select(x => x.GetSnapshot())], ct);

        return true;
    }

    /// <summary>
    /// A delayed receive may describe old ownership. Interleaved and memory-only: invalidate
    /// the generation and client list, and leave current snapshots to a normal inventory turn.
    /// </summary>
    public void Receive(ImmutableArray<FurnitureItemSnapshot> snapshots)
    {
        if (snapshots.IsDefaultOrEmpty)
            return;

        _state.FurnitureReceiveCount++;
        _state.IsFurnitureReady = false;
        // Persist the new-item hint even for an offline owner whose activation is collected
        // before its next list read. Unseen-item reads prune ids no longer owned by this player.
        MarkUnseen(snapshots);
        // A receipt can arrive after this item changed hands again. Historical snapshots must
        // never repopulate a cache or the client's list; its next read uses current custody.
        InvalidateClientAsync(CancellationToken.None)
            .LogAndForget(
                _logger,
                "invalidate the furniture list of player {PlayerId} after a receive",
                PlayerId
            );
    }

    /// <summary>
    /// The definition a grant needs. A missing one means the catalog and the furniture data no
    /// longer agree, so it is logged with the id before the purchase is failed.
    /// </summary>
    public FurnitureDefinitionSnapshot GetDefinitionOrThrow(int definitionId)
    {
        var definition = _definitionProvider.TryGetDefinition(definitionId);

        if (definition is not null)
            return definition;

        _logger.LogError(
            "Furniture definition {DefinitionId} is missing; cannot grant it to player {PlayerId}",
            definitionId,
            PlayerId
        );

        throw new TurboException(TurboErrorCodeEnum.FurnitureDefinitionNotFound);
    }

    /// <summary>Lists items and tells the presence once. Returns how many were new.</summary>
    private async Task<int> AddAsync(IReadOnlyList<IFurnitureItem> items, CancellationToken ct)
    {
        var added = ImmutableArray.CreateBuilder<FurnitureItemSnapshot>(items.Count);

        foreach (var item in items)
        {
            // A load that ran after the row was released may already have listed it.
            if (_state.FurnitureById.TryAdd(item.ItemId, item))
                added.Add(item.GetSnapshot());
        }

        if (added.Count > 0)
            await SendAddedOrUpdatedAsync(added.ToImmutable(), ct);

        return added.Count;
    }
}
