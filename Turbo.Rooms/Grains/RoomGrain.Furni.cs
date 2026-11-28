using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Rooms.Object.Logic.Plugins;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<bool> AddItemAsync(IRoomItem item, CancellationToken ct)
    {
        try
        {
            if (!await ActionModule.AddItemAsync(item, ct))
                return false;

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add an item to room {RoomId}", _state.RoomId);

            return false;
        }
    }

    public async Task<bool> RemoveItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        bool confirmed,
        CancellationToken ct
    )
    {
        try
        {
            if (
                !await ActionModule.RemoveItemByIdAsync(
                    ctx,
                    itemId,
                    confirmed,
                    MovementCause.New(MovementCauses.ROOM_PICKUP, ctx.PlayerId),
                    ct
                )
            )
                return false;

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove item {ItemId} from room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<FurniLogicReply> InvokeFurniLogicAsync(
        int itemId,
        FurniLogicMessage message,
        CancellationToken ct
    )
    {
        // A room nobody is in may not be loaded: its furni and their logic are loaded for it.
        await MapModule.EnsureMapBuiltAsync(ct);
        await FurniModule.EnsureFurniLoadedAsync(ct);

        if (!FurniModule.TryGetFloorItem(itemId, out var item))
            return FurniLogicReply.UnknownItem;

        if (
            item.Logic is not PluginFurniLogic plugin
            || !string.Equals(item.Definition.LogicName, message.Key, StringComparison.Ordinal)
        )
            return FurniLogicReply.WrongLogic;

        return await plugin.ReceiveMessageAsync(message, ct);
    }

    public Task<bool> StaffPickupItemAsync(int itemId, int staffPlayerId, CancellationToken ct) =>
        RunLoggedAsync(
            ActionContext.CreateForSystem(RoomId),
            "staff pick up item",
            itemId,
            async () =>
            {
                // A room nobody is in may not be loaded: its furniture stands on its map.
                await MapModule.EnsureMapBuiltAsync(ct);
                await FurniModule.EnsureFurniLoadedAsync(ct);

                var ctx = ActionContext.CreateForSystem(RoomId);
                var id = new RoomObjectId(itemId);

                return _state.ItemsById.ContainsKey(id)
                    && await ActionModule.RemoveItemByIdAsync(
                        ctx,
                        id,
                        confirmed: true,
                        MovementCause.New(MovementCauses.ROOM_PICKUP, staffPlayerId, RoomId.Value),
                        ct
                    );
            }
        );

    public Task<bool> PickUpAllOwnedFromAfarAsync(PlayerId ownerId, CancellationToken ct)
    {
        var ctx = ActionContext.CreateForPlayer(ownerId, RoomId);

        return RunLoggedAsync(
            ctx,
            "pick up all their furni",
            "from the inventory's By Room tab",
            async () =>
            {
                // The owner may be anywhere, and nobody may be in this room: its furniture
                // stands on its map.
                await MapModule.EnsureMapBuiltAsync(ct);
                await FurniModule.EnsureFurniLoadedAsync(ct);

                await ActionModule.PickUpAllOwnedAsync(
                    ctx,
                    buildersClub: false,
                    MovementCause.New(MovementCauses.ROOM_PICKALL_BY_ROOM, ownerId, RoomId.Value),
                    ct
                );

                return true;
            }
        );
    }

    public async Task<bool> UseItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int param,
        CancellationToken ct
    )
    {
        try
        {
            try
            {
                return await ActionModule.UseItemByIdAsync(ctx, itemId, param, ct);
            }
            finally
            {
                // After the item's own update, as Habbo does (ObjectDataUpdate, then Sleep false).
                AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to use item {ItemId} in room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<bool> ClickItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int param,
        CancellationToken ct
    )
    {
        try
        {
            AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

            if (!await ActionModule.ClickItemByIdAsync(ctx, itemId, param, ct))
                return false;

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to click item {ItemId} in room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<bool> InteractWithMusicPlayerAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        try
        {
            return await ActionModule.InteractWithMusicPlayerAsync(ctx, interaction, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed music interaction {Interaction} in room {RoomId} for player {PlayerId}",
                interaction,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<bool> InteractWithItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        try
        {
            AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

            return await ActionModule.InteractWithItemAsync(ctx, itemId, interaction, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed interaction {Interaction} with item {ItemId} in room {RoomId} for player {PlayerId}",
                interaction,
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<bool> InteractWithItemRemotelyAsync(
        RoomObjectId itemId,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        try
        {
            // Whoever asks is elsewhere: the furni may not be loaded, or this room not at all.
            await EnsureRoomActiveAsync(ct);

            // Picked up or moved on since the sender looked: no longer this room's to change.
            if (!FurniModule.HasItem(itemId))
            {
                _logger.LogInformation(
                    "Item {ItemId} no longer stands in room {RoomId}; {Interaction} from another room is dropped",
                    itemId,
                    _state.RoomId,
                    interaction.GetType().Name
                );

                return false;
            }

            return await ActionModule.InteractWithItemAsync(
                ActionContext.CreateForSystem(_state.RoomId),
                itemId,
                interaction,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed remote interaction {Interaction} with item {ItemId} in room {RoomId}",
                interaction,
                itemId,
                _state.RoomId
            );

            return false;
        }
    }

    public async Task<bool> SetItemDataAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        string color,
        string text,
        CancellationToken ct
    )
    {
        try
        {
            return await ActionModule.SetItemDataAsync(ctx, itemId, color, text, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to set item data on {ItemId} in room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<bool> SetObjectDataAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        IReadOnlyDictionary<string, string> entries,
        CancellationToken ct
    )
    {
        try
        {
            return await ActionModule.SetObjectDataAsync(ctx, itemId, entries, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to set object data on {ItemId} in room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public Task<string?> GetItemDataAsync(RoomObjectId itemId, CancellationToken ct) =>
        Task.FromResult(
            _state.ItemsById.TryGetValue(itemId, out var item) ? item.Logic.GetLegacyString() : null
        );

    public async Task<bool> DeleteItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        try
        {
            return await ActionModule.DeleteItemByIdAsync(
                ctx,
                itemId,
                MovementCause.New(MovementCauses.ROOM_DELETE_ITEM, ctx.PlayerId),
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to delete item {ItemId} from room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<bool> RemoveWallItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        try
        {
            return await ActionModule.RemoveWallItemAsync(ctx, itemId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove wall item {ItemId} from room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public Task<int> GetItemCountByOwnerAsync(PlayerId ownerId, CancellationToken ct) =>
        FurniModule.GetItemCountByOwnerAsync(ownerId, ct);

    public Task<RoomItemSnapshot?> GetItemSnapshotByIdAsync(
        RoomObjectId itemId,
        CancellationToken ct
    ) =>
        Task.FromResult(
            _state.ItemsById.TryGetValue(itemId, out var item) ? item.GetSnapshot() : null
        );
}
