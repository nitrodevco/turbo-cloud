using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents.Wiredmenu;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<ImmutableArray<IComposer>> ReplaceVariableLeaderboardSubscriptionAsync(
        ActionContext ctx,
        int overlayInstanceId,
        int queryRevision,
        string selectedVariableId,
        ImmutableArray<int> chunkIndices,
        CancellationToken ct
    )
    {
        if (ctx.PlayerId <= 0 || !AvatarModule.TryGetPlayer(ctx.PlayerId, out _))
            return [];

        return await VariableLeaderboardSystem.ReplaceSubscriptionAsync(
            ctx.PlayerId,
            new VariableLeaderboardReplaceSubscriptionMessage
            {
                OverlayInstanceId = overlayInstanceId,
                QueryRevision = queryRevision,
                SelectedVariableId = selectedVariableId,
                ChunkIndices = chunkIndices,
            },
            ct
        );
    }

    public async Task WiredClickAvatarAsync(
        ActionContext ctx,
        RoomObjectId targetObjectId,
        CancellationToken ct
    )
    {
        try
        {
            await WiredSystem.OnAvatarClickedAsync(ctx, targetObjectId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Player {PlayerId} failed to report a click on avatar {ObjectId} to the wired of room {RoomId}",
                ctx.PlayerId,
                targetObjectId,
                _state.RoomId
            );
        }
    }

    /// <summary>
    /// Saves a box. A refusal the hotel's texts have no word for (a param out of its range, too
    /// many picks) is answered as Habbo answers it, with the server error the client shows as
    /// "Sorry, received server error: 1" (official client capture 2026-10-24: Join Team team 0
    /// and 5, Chase with 21 picks).
    /// </summary>
    public async Task<WiredSaveResult> ApplyWiredUpdateAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        try
        {
            return await WiredSystem.ApplyUpdateAsync(ctx, itemId, update, ct)
                ? WiredSaveResult.Saved
                : WiredSaveResult.ServerError;
        }
        catch (WiredSaveRefusedException refused)
        {
            _logger.LogWarning(
                "Refused a wired update to item {ItemId} in room {RoomId} for player {PlayerId}: {ErrorKey}",
                itemId,
                _state.RoomId,
                ctx.PlayerId,
                refused.ErrorKey
            );

            return WiredSaveResult.RefusedWith(refused.ErrorKey, refused.Parameters);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to apply a wired update to item {ItemId} in room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return WiredSaveResult.ServerError;
        }
    }

    public async Task<WiredSaveResult> ApplyWiredWiringAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        WiredBoxWiringSnapshot wiring,
        CancellationToken ct
    ) =>
        await WiredSystem.GetRewiredUpdateAsync(itemId, wiring, ct) is { } update
            ? await ApplyWiredUpdateAsync(ctx, itemId, update, ct)
            : WiredSaveResult.ServerError;

    public async Task<bool> ApplyWiredSnapshotAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        try
        {
            return await WiredSystem.ApplySnapshotAsync(ctx, itemId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to apply a wired snapshot to item {ItemId} in room {RoomId} for player {PlayerId}",
                itemId,
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    public async Task<WiredDataSnapshot?> GetWiredDataSnapshotByFloorItemIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        var snapshot = await WiredSystem.GetBoxSnapshotAsync(itemId, ctx.PlayerId, ct);

        // A Web API add-on's keys are seen by whoever may set them, and nobody else ("Nobody
        // else can see the contents of this box", wiredfurni.params.web_api.usage_info).
        if (
            snapshot is not null
            && FurniModule.TryGetItemAnywhere(itemId, out var item)
            && item.Logic is Object.Logic.Furniture.Floor.Wired.Addons.WiredAddonVariablesWebApi
            && !await MaySeeWiredWebApiKeysAsync(ctx)
        )
            return snapshot with { StringParam = string.Empty };

        return snapshot;
    }

    public async Task<WiredVariablesSnapshot?> GetWiredVariablesSnapshotAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return await WiredSystem.GetWiredVariablesSnapshotAsync(ct);
    }

    public async Task<WiredObjectVariablesSnapshot?> GetAllVariablesForBindingAsync(
        ActionContext ctx,
        WiredVariableBinding binding,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        if (!WiredSystem.IsLiveVariableTarget(binding))
            return new WiredObjectVariablesSnapshot { TargetPresent = false, Values = [] };

        return new WiredObjectVariablesSnapshot
        {
            TargetPresent = true,
            Values = await WiredSystem.GetAllVariablesForBindingAsync(binding, ct),
        };
    }

    public async Task<WiredRoomSettingsSnapshot?> GetWiredRoomSettingsAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return CreateWiredRoomSettingsSnapshot();
    }

    public async Task<bool> SetWiredRoomSettingsAsync(
        ActionContext ctx,
        WiredPermissionFlags modifyPermissionMask,
        WiredPermissionFlags readPermissionMask,
        string timezone,
        CancellationToken ct
    )
    {
        try
        {
            await SecurityModule.EnsureRightsLoadedAsync(ct);

            if (await SecurityModule.GetControllerLevelAsync(ctx) < RoomControllerType.Owner)
                return false;

            // Modify has no "everyone" option in the client; reject anything outside the flags.
            const WiredPermissionFlags allFlags =
                WiredPermissionFlags.Everyone
                | WiredPermissionFlags.Rights
                | WiredPermissionFlags.GroupMembers
                | WiredPermissionFlags.GroupAdmins;

            if (
                (modifyPermissionMask & ~(allFlags & ~WiredPermissionFlags.Everyone)) != 0
                || (readPermissionMask & ~allFlags) != 0
                || timezone is null
                || timezone.Length > RoomEntity.WIRED_TIMEZONE_MAX_LENGTH
            )
            {
                _logger.LogWarning(
                    "Rejected wired settings for room {RoomId} by {PlayerId}: modify {Modify}, read {Read}, timezone length {TimezoneLength}",
                    _state.RoomId,
                    ctx.PlayerId,
                    modifyPermissionMask,
                    readPermissionMask,
                    timezone?.Length ?? -1
                );

                return false;
            }

            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            await dbCtx
                .Rooms.Where(x => x.Id == _state.RoomId.Value)
                .ExecuteUpdateAsync(
                    up =>
                        up.SetProperty(r => r.WiredModifyPermissionMask, modifyPermissionMask)
                            .SetProperty(r => r.WiredReadPermissionMask, readPermissionMask)
                            .SetProperty(r => r.WiredTimezone, timezone),
                    ct
                );

            _state.RoomSnapshot = _state.RoomSnapshot with
            {
                WiredModifyPermissionMask = modifyPermissionMask,
                WiredReadPermissionMask = readPermissionMask,
                WiredTimezone = timezone,
            };

            await _grainFactory.SendComposerToPlayerAsync(
                ctx.PlayerId,
                CreateWiredRoomSettingsComposer(),
                ct
            );

            await WiredSystem.RefreshPermissionsForRoomAsync(ct);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to set wired settings for room {RoomId} by {PlayerId}",
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    /// <summary>
    /// The owner's account level, read once as the room loads: it sizes the room's wired usage
    /// cap until the room unloads, as on Habbo.
    /// </summary>
    private async Task<int> GetOwnerAccountLevelAsync(CancellationToken ct)
    {
        var ownerId = _state.RoomSnapshot.OwnerId;

        if (ownerId.Value <= 0)
            return PlayerAccountLevel.DEFAULT;

        try
        {
            var owner = await _grainFactory.GetPlayerGrain(ownerId).GetSummaryAsync(ct);

            return owner?.AccountLevel ?? PlayerAccountLevel.DEFAULT;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Could not read the account level of player {PlayerId}, owner of room {RoomId}; its wired usage cap is the default level's",
                ownerId,
                _state.RoomId
            );

            return PlayerAccountLevel.DEFAULT;
        }
    }

    public async Task<WiredRoomStatsSnapshot?> GetWiredRoomStatsAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        var (floorItemCount, wallItemCount) = WiredSystem.CountRoomItems();
        var variables = (await WiredSystem.GetWiredVariablesSnapshotAsync(ct)).Variables;
        return new WiredRoomStatsSnapshot
        {
            ExecutionCost = WiredSystem.GetExecutionCost(NowMs()),
            ExecutionCostCap = WiredSystem.ExecutionCostCap,
            IsHeavy = WiredSystem.IsHeavy,
            FloorItemCount = floorItemCount,
            FloorItemCap = _wiredConfig.MaxFloorItems,
            WallItemCount = wallItemCount,
            WallItemCap = _wiredConfig.MaxWallItems,
            PermanentFurniVariables = RoomWiredSystem.CountPermanentVariables(
                variables,
                WiredVariableTargetType.Furni
            ),
            MaxPermanentFurniVariables = WiredSystem.GetMaxPermanentVariables(
                WiredVariableTargetType.Furni
            ),
            PermanentUserVariables = RoomWiredSystem.CountPermanentVariables(
                variables,
                WiredVariableTargetType.User
            ),
            MaxPermanentUserVariables = WiredSystem.GetMaxPermanentVariables(
                WiredVariableTargetType.User
            ),
            PermanentGlobalVariables = RoomWiredSystem.CountPermanentVariables(
                variables,
                WiredVariableTargetType.Global
            ),
            MaxPermanentGlobalVariables = WiredSystem.GetMaxPermanentVariables(
                WiredVariableTargetType.Global
            ),
        };
    }

    public async Task<ImmutableArray<WiredErrorLogSnapshot>?> GetWiredErrorLogsAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return WiredSystem.GetErrorLogs(NowMs());
    }

    public async Task<WiredRoomLogPageSnapshot?> GetWiredRoomLogsAsync(
        ActionContext ctx,
        int page,
        int pageSize,
        int levelFilter,
        int sourceFilter,
        string query,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return WiredSystem.GetRoomLogPage(page, pageSize, levelFilter, sourceFilter, query);
    }

    public async Task<bool> ClearWiredErrorLogsAsync(ActionContext ctx, CancellationToken ct)
    {
        if (!await CanModifyWiredAsync(ctx, ct))
            return false;

        WiredSystem.ClearErrorLogs();

        return true;
    }

    public async Task<WiredVariableInfoAndHoldersSnapshot?> GetWiredVariableHoldersAsync(
        ActionContext ctx,
        WiredVariableId variableId,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return WiredSystem.GetVariableHolders(variableId);
    }

    public async Task<WiredVariableOwnersPageSnapshot?> GetWiredVariableOwnersPageAsync(
        ActionContext ctx,
        WiredVariableId variableId,
        int page,
        int pageSize,
        int sortType,
        int userTypeFilter,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return await WiredSystem.GetVariableOwnersPageAsync(
            variableId,
            page,
            pageSize,
            sortType,
            userTypeFilter,
            ct
        );
    }

    public async Task<WiredEntityPermanentVariablesSnapshot?> GetWiredEntityPermanentVariablesAsync(
        ActionContext ctx,
        int entityType,
        int entityId,
        CancellationToken ct
    )
    {
        if (!await CanReadWiredAsync(ctx, ct))
            return null;

        return await WiredSystem.GetEntityPermanentVariablesAsync(entityType, entityId, ct);
    }

    public async Task<bool> ApplyWiredVariableManagementChangeAsync(
        ActionContext ctx,
        int entityType,
        int entityId,
        WiredVariableId variableId,
        WiredVariableMenuOperationType operation,
        WiredVariableValue value,
        CancellationToken ct
    )
    {
        try
        {
            if (!await CanModifyWiredAsync(ctx, ct))
                return false;

            return await WiredSystem.ApplyVariableManagementChangeAsync(
                entityType,
                entityId,
                variableId,
                operation,
                value,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Player {PlayerId} failed to {Operation} wired variable {VariableId} on entity {EntityType} {EntityId} in room {RoomId}",
                ctx.PlayerId,
                operation,
                variableId,
                entityType,
                entityId,
                _state.RoomId
            );

            return false;
        }
    }

    public async Task<bool> RemoveWiredVariableFromAllHoldersAsync(
        ActionContext ctx,
        WiredVariableId variableId,
        CancellationToken ct
    )
    {
        if (!await CanModifyWiredAsync(ctx, ct))
            return false;

        var removed = WiredSystem.RemoveVariableFromAllHolders(variableId);

        // Wiping a variable for everyone cannot be undone, so it leaves a trace.
        _logger.LogInformation(
            "Player {PlayerId} removed wired variable {VariableId} from {Removed} holders in room {RoomId}",
            ctx.PlayerId,
            variableId,
            removed,
            _state.RoomId
        );

        return true;
    }

    public async Task<bool> ApplyWiredVariableMenuOperationAsync(
        ActionContext ctx,
        WiredVariableBinding binding,
        WiredVariableId variableId,
        WiredVariableMenuOperationType operation,
        WiredVariableValue value,
        CancellationToken ct
    )
    {
        try
        {
            if (!await CanModifyWiredAsync(ctx, ct))
                return false;

            return await WiredSystem.ApplyVariableMenuOperationAsync(
                binding,
                variableId,
                operation,
                value,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Player {PlayerId} failed to {Operation} wired variable {VariableId} on {TargetType} {TargetId} in room {RoomId}",
                ctx.PlayerId,
                operation,
                variableId,
                binding.TargetType,
                binding.TargetId,
                _state.RoomId
            );

            return false;
        }
    }

    /// <summary>
    /// The settings tab enables Reload for whoever may modify the room's wired and Rollback for
    /// the owner or staff only (<c>WiredMenuSettingsTab.updateButtonsUI</c>). Reload saves what
    /// the room holds; Rollback first queues every furni the room loaded as it was loaded, so
    /// furni movement and state changes since the last load are gone, while furni placed or
    /// picked up since stays as it is (<c>wiredmenu.settings.room_state.roll_back.warning</c>
    /// names movement and state changes only). Both write before anyone is sent out, so the room
    /// they come back to is read from what was just written.
    /// </summary>
    public async Task<ImmutableArray<PlayerId>> UpdateWiredRoomStateAsync(
        ActionContext ctx,
        bool rollback,
        CancellationToken ct
    )
    {
        var allowed = rollback
            ? await GetWiredControllerLevelAsync(ctx, ct) >= RoomControllerType.Owner
            : await CanModifyWiredAsync(ctx, ct);

        if (!allowed)
            return [];

        var persistence = _grainFactory.GetRoomPersistenceGrain(_state.RoomId);

        if (rollback)
        {
            var restored = _state
                .ItemsById.Keys.Where(_state.LoadedItemSnapshots.ContainsKey)
                .Select(x => _state.LoadedItemSnapshots[x])
                .ToList();

            _state.IsDiscardingItemChanges = true;

            if (restored.Count > 0)
                await persistence.EnqueueDirtyItemsAsync(_state.RoomId, restored, ct);

            // Thrown-away changes cannot be had back, so a rollback leaves a trace.
            _logger.LogInformation(
                "Player {PlayerId} rolled room {RoomId} back: {Restored} furni put back as loaded",
                ctx.PlayerId,
                _state.RoomId,
                restored.Count
            );
        }

        await HandOverToPersistenceAsync(ct);
        await persistence.FlushNowAsync(ct);

        return await ModerationModule.RemoveEveryoneAndUnloadAsync(ct);
    }

    private async Task<bool> CanReadWiredAsync(ActionContext ctx, CancellationToken ct)
    {
        var (_, canRead) = await GetWiredPermissionsAsync(ctx, ct);

        return canRead;
    }

    internal async Task<bool> CanModifyWiredAsync(ActionContext ctx, CancellationToken ct)
    {
        var (canModify, _) = await GetWiredPermissionsAsync(ctx, ct);

        return canModify;
    }

    private async Task<(bool canModify, bool canRead)> GetWiredPermissionsAsync(
        ActionContext ctx,
        CancellationToken ct
    ) => WiredSystem.GetPermissions(await GetWiredControllerLevelAsync(ctx, ct));

    private async Task<RoomControllerType> GetWiredControllerLevelAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        await SecurityModule.EnsureRightsLoadedAsync(ct);

        var level = await SecurityModule.GetControllerLevelAsync(ctx);

        // The client's wired menu treats staff at security level 4 as the room's owner
        // (WiredMenuController.isRoomOwnerOrStaff), which is what wired.menu projects to.
        if (
            level < RoomControllerType.Owner
            && await SecurityModule.HasPermissionAsync(ctx.PlayerId, PermissionNodes.Wired.MENU)
        )
            level = RoomControllerType.Owner;

        return level;
    }

    private WiredRoomSettingsSnapshot CreateWiredRoomSettingsSnapshot() =>
        new()
        {
            ModifyPermissionMask = _state.RoomSnapshot.WiredModifyPermissionMask,
            ReadPermissionMask = _state.RoomSnapshot.WiredReadPermissionMask,
            Timezone = _state.RoomSnapshot.WiredTimezone,
        };

    private WiredRoomSettingsEventMessageComposer CreateWiredRoomSettingsComposer() =>
        new()
        {
            ModifyPermissionMask = _state.RoomSnapshot.WiredModifyPermissionMask,
            ReadPermissionMask = _state.RoomSnapshot.WiredReadPermissionMask,
            Timezone = _state.RoomSnapshot.WiredTimezone,
        };
}
