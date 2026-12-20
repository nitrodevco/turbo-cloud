using System.Threading;
using System.Threading.Tasks;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// What the room asks about single wired boxes: may another be placed, what does its editor
/// show, and saving it. Kept here so the placement and furniture code never has to recognise a
/// wired box.
/// </summary>
public sealed partial class RoomWiredSystem : IRoomPlacementLimit
{
    public void EnsureCanPlace(IRoomItem item)
    {
        if (item.Logic is not IWiredBox)
            return;

        var (floor, wall) = CountRoomItems();

        if (item is IRoomWallItem)
        {
            if (wall >= WiredConfig.MaxWallItems)
                throw new TurboException(TurboErrorCodeEnum.WiredWallItemLimitReached);
        }
        else if (floor >= WiredConfig.MaxFloorItems)
        {
            throw new TurboException(TurboErrorCodeEnum.WiredFloorItemLimitReached);
        }
    }

    /// <summary>A box's editor data, or null when the item is not a wired box.</summary>
    public Task<WiredDataSnapshot?> GetBoxSnapshotAsync(
        RoomObjectId itemId,
        CancellationToken ct
    ) => GetBoxSnapshotAsync(itemId, viewer: PlayerId.Invalid, ct);

    /// <summary>The same for a player, with what the editor shows of them.</summary>
    public async Task<WiredDataSnapshot?> GetBoxSnapshotAsync(
        RoomObjectId itemId,
        PlayerId viewer,
        CancellationToken ct
    )
    {
        if (
            !FurniModule.TryGetItemAnywhere(itemId, out var item)
            || item.Logic is not FurnitureWiredLogic wiredLogic
        )
            return null;

        await wiredLogic.EnsureWiredLoadedAsync(ct);
        await wiredLogic.RefreshEditorContextAsync(ct);

        // The cached snapshot keeps what the box saved; what the editor lists from the room (the
        // variables' hash, holders and values) is read as it is now, or a variable made since the
        // box was last saved never reaches its picker.
        return wiredLogic.GetSnapshot() with
        {
            ContextSnapshots =
            [
                .. wiredLogic.GetWiredContextSnapshots(),
                .. await wiredLogic.GetViewerContextSnapshotsAsync(viewer, ct),
            ],
        };
    }

    /// <summary>
    /// Saves a box from its editor. The room's wired permission is not enough for a box that
    /// asks for more (<see cref="FurnitureWiredLogic.MinimumControllerLevelToSave"/>).
    /// </summary>
    /// <summary>
    /// Re-captures a box's furni snapshot from the editor. It changes what the box has stored,
    /// so it asks for the same permission as saving the box.
    /// </summary>
    public async Task<bool> ApplySnapshotAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        if (
            !FurniModule.TryGetItemAnywhere(itemId, out var item)
            || item.Logic is not FurnitureWiredLogic wiredLogic
        )
            throw new TurboException(TurboErrorCodeEnum.FloorItemNotFound);

        var controllerLevel = await SecurityModule.GetControllerLevelAsync(ctx);
        var (canModify, _) = GetPermissions(controllerLevel);

        if (!canModify || controllerLevel < wiredLogic.MinimumControllerLevelToSave)
            throw new TurboException(TurboErrorCodeEnum.NoPermissionToModifyWired);

        // The box has to be loaded before its picked furni can be read back.
        await wiredLogic.LoadWiredAsync(ct);

        return wiredLogic.ApplyFurniSnapshot();
    }

    /// <summary>
    /// A box's settings as its editor would save them again, with <paramref name="wiring"/> over
    /// them; null when the item is not a wired box. Nothing is saved here.
    /// </summary>
    public async Task<UpdateWiredMessage?> GetRewiredUpdateAsync(
        RoomObjectId itemId,
        WiredBoxWiringSnapshot wiring,
        CancellationToken ct
    )
    {
        if (
            !FurniModule.TryGetItemAnywhere(itemId, out var item)
            || item.Logic is not FurnitureWiredLogic wiredLogic
        )
            return null;

        await wiredLogic.EnsureWiredLoadedAsync(ct);

        var stored = wiredLogic.CaptureConfig();

        return new UpdateWiredMessage
        {
            Id = itemId.Value,
            IntParams = [.. stored.IntParams],
            StringParam = stored.StringParam,
            StuffIds = wiring.StuffIds ?? WiredFurniIds.ToClient(FurniModule, stored.StuffIds),
            StuffIds2 = wiring.StuffIds2 ?? WiredFurniIds.ToClient(FurniModule, stored.StuffIds2),
            DefinitionSpecifics = [.. stored.DefinitionSpecifics],
            FurniSources = wiring.FurniSources ?? [.. stored.FurniSources],
            PlayerSources = wiring.PlayerSources ?? [.. stored.PlayerSources],
            VariableIds = [.. stored.VariableIds],
            TypeSpecifics = [.. stored.TypeSpecifics],
        };
    }

    public async Task<bool> ApplyUpdateAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        if (
            !FurniModule.TryGetItemAnywhere(itemId, out var item)
            || item.Logic is not FurnitureWiredLogic wiredLogic
        )
            throw new TurboException(TurboErrorCodeEnum.FloorItemNotFound);

        var controllerLevel = await SecurityModule.GetControllerLevelAsync(ctx);
        var (canModify, _) = GetPermissions(controllerLevel);

        if (!canModify || controllerLevel < wiredLogic.MinimumControllerLevelToSave)
            throw new TurboException(TurboErrorCodeEnum.NoPermissionToModifyWired);

        // Too many picks is refused before anything the box itself checks, by every box, a box
        // without a pick list too (official client capture 2026-10-24, wired matrix E2: 21 picks
        // refused on all 159 box types with the server error, none with a box's own text).
        if (FurnitureWiredLogic.PicksOverLimit(update, WiredConfig.SelectedItemsLimit))
            return false;

        await wiredLogic.EnsureWiredLoadedAsync(ct);

        // A run still waiting on a delay keeps the box as it was when its trigger fired.
        if (wiredLogic is IWiredAction action)
            HoldConfigForPendingRuns(action, wiredLogic);

        return await wiredLogic.ApplyWiredUpdateAsync(ctx, update, ct);
    }
}
