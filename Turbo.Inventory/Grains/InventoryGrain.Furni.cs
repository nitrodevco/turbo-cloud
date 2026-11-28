using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Inventory.Grains;

internal sealed partial class InventoryGrain
{
    public Task<ImmutableArray<FurnitureItemSnapshot>> GetAllItemSnapshotsAsync(
        CancellationToken ct
    ) => FurniModule.GetAllAsync(ct);

    public Task<FurnitureItemSnapshot?> GetItemSnapshotAsync(
        RoomObjectId itemId,
        CancellationToken ct
    ) => FurniModule.GetAsync(itemId, ct);

    public Task<ImmutableArray<FurnitureItemSnapshot>> GetItemSnapshotsAsync(
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    ) => FurniModule.GetManyAsync(itemIds, ct);

    public Task<int> GetOwnedFurnitureCountAsync(CancellationToken ct) =>
        FurniModule.CountOwnedAsync(ct);

    public Task<ImmutableArray<FurnitureRoomSnapshot>> GetFurnitureRoomsAsync(
        CancellationToken ct
    ) => FurniModule.GetRoomsAsync(ct);

    public Task<int> GetFurnitureCountInRoomAsync(RoomId roomId, CancellationToken ct) =>
        FurniModule.CountInRoomAsync(roomId, ct);

    public async Task<bool> AddFurnitureFromRoomItemSnapshotAsync(
        RoomItemSnapshot snapshot,
        CancellationToken ct
    ) => await FurniModule.AddFromRoomItemsAsync([snapshot], ct) > 0;

    public Task<int> AddFurnitureFromRoomItemSnapshotsAsync(
        ImmutableArray<RoomItemSnapshot> snapshots,
        CancellationToken ct
    ) => FurniModule.AddFromRoomItemsAsync(snapshots, ct);

    public Task<bool> RemoveFurnitureAsync(RoomObjectId itemId, CancellationToken ct) =>
        FurniModule.RemoveAsync(itemId, ct);

    public Task<FurnitureItemSnapshot?> ConsumeFurnitureAsync(
        RoomObjectId itemId,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.ConsumeAsync(itemId, cause, ct);

    public Task<ImmutableArray<FurnitureItemSnapshot>> ConsumeAllFurnitureAsync(
        ImmutableArray<RoomObjectId> itemIds,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.ConsumeAllAsync(itemIds, cause, ct);

    public Task<PostItSheetTakenSnapshot?> TakePostItSheetAsync(
        RoomObjectId padId,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.TakePostItSheetAsync(padId, cause, ct);

    public Task ReturnPostItSheetAsync(
        PostItSheetTakenSnapshot taken,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.ReturnPostItSheetAsync(taken, cause, ct);

    public Task<bool> ReleaseTeleportLinkAsync(
        RoomObjectId itemId,
        RoomObjectId formerPartnerId,
        CancellationToken ct
    ) => FurniModule.ReleaseTeleportLinkAsync(itemId, formerPartnerId, ct);

    public Task ReleaseFurnitureAsync(ImmutableArray<RoomObjectId> itemIds, CancellationToken ct) =>
        FurniModule.ReleaseAsync(itemIds, ct);

    public Task<FurnitureItemSnapshot?> GrantFurnitureAsync(
        int definitionId,
        string? extraDataJson,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.GrantAsync(definitionId, extraDataJson, cause, ct);

    public Task<bool> GrantFurnitureOnceAsync(
        int definitionId,
        string reference,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.GrantOnceAsync(definitionId, reference, cause, ct);

    public Task<ImmutableArray<FurnitureItemSnapshot>> GrantLtdFurnitureAsync(
        int catalogProductId,
        int serialNumber,
        int seriesSize,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.GrantLimitedAsync(catalogProductId, serialNumber, seriesSize, cause, ct);

    public Task<bool> TransferFurnitureAsync(
        ImmutableArray<RoomObjectId> itemIds,
        PlayerId toPlayerId,
        MovementCause cause,
        CancellationToken ct
    ) => FurniModule.TransferAsync(itemIds, toPlayerId, cause, ct);

    public Task ReceiveFurnitureAsync(
        ImmutableArray<FurnitureItemSnapshot> items,
        CancellationToken ct
    )
    {
        FurniModule.Receive(items);

        return Task.CompletedTask;
    }

    public Task SendFurnitureInventoryAsync(SessionKey sessionKey, CancellationToken ct) =>
        FurniModule.SendListAsync(sessionKey, ct);
}
