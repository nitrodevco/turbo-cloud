using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Primitives.Rooms.Grains;

public partial interface IRoomGrain
{
    /// <summary>
    /// A click on an avatar reported for the room's "user clicks user" trigger: fires it, turns
    /// the clicker unless a trigger says not to, and tells the clicker whether the avatar menu may
    /// open.
    /// </summary>
    public Task WiredClickAvatarAsync(
        ActionContext ctx,
        RoomObjectId targetObjectId,
        CancellationToken ct
    );

    /// <summary>
    /// A viewer's leaderboard subscription (<c>VariableLeaderboardReplaceSubscription</c>): what to
    /// send them now, the room's leaderboards for the room open form or the chunks they asked for.
    /// </summary>
    public Task<ImmutableArray<IComposer>> ReplaceVariableLeaderboardSubscriptionAsync(
        ActionContext ctx,
        int overlayInstanceId,
        int queryRevision,
        string selectedVariableId,
        ImmutableArray<int> chunkIndices,
        CancellationToken ct
    );

    /// <summary>
    /// Every wired stack of the room, placed and virtual, with its boxes. Null when the caller
    /// may not read the room's wired or build virtual wired.
    /// </summary>
    public Task<ImmutableArray<WiredStackSnapshot>?> GetWiredStacksAsync(
        ActionContext ctx,
        CancellationToken ct
    );

    /// <summary>
    /// Adds a virtual wired item (a box, an antenna or a Link) of a definition to a virtual
    /// stack: <paramref name="stackId"/> names one (a negative id), or is 0 for a new stack. It
    /// goes above what the stack holds unless <paramref name="position"/> says where. Null when
    /// the caller may not, the definition is no wired furni, or the room refuses it.
    /// </summary>
    public Task<VirtualWiredItemSnapshot?> AddVirtualWiredItemAsync(
        ActionContext ctx,
        int stackId,
        int definitionId,
        int? position,
        CancellationToken ct
    );

    /// <summary>
    /// Moves a virtual wired item to a place in a virtual stack, its own or another
    /// (<paramref name="stackId"/> 0 for a new one). False when refused.
    /// </summary>
    public Task<bool> MoveVirtualWiredItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int stackId,
        int position,
        CancellationToken ct
    );

    /// <summary>Takes a virtual wired item out of the room for good. False when refused.</summary>
    public Task<bool> RemoveVirtualWiredItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    );

    /// <summary>Saves a wired box from its editor; a refusal says why when the box did.</summary>
    /// <summary>
    /// How often each virtual wired item has flashed since the room loaded; null when the caller
    /// may not read the room's wired or lacks the virtual wired node.
    /// </summary>
    public Task<ImmutableArray<WiredActivitySnapshot>?> GetVirtualWiredActivityAsync(
        ActionContext ctx,
        CancellationToken ct
    );

    /// <summary>
    /// Runs the stack of a trigger on the next wired tick as though it had fired for the caller,
    /// without asking the trigger what it heard. For whoever may build virtual wired here.
    /// </summary>
    public Task<bool> TestWiredTriggerAsync(
        ActionContext ctx,
        RoomObjectId triggerId,
        CancellationToken ct
    );

    public Task<WiredSaveResult> ApplyWiredUpdateAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        UpdateWiredMessage update,
        CancellationToken ct
    );

    /// <summary>
    /// Saves what a wired box is connected to and leaves the rest of it as it is: the box's own
    /// settings with <paramref name="wiring"/> over them, through the checks of
    /// <see cref="ApplyWiredUpdateAsync"/>.
    /// </summary>
    public Task<WiredSaveResult> ApplyWiredWiringAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        WiredBoxWiringSnapshot wiring,
        CancellationToken ct
    );

    /// <summary>
    /// Stores the current state of a wired box's picked furni as its snapshot (the editor's
    /// "apply furni to set conditions"). False when refused, or when the box keeps no snapshot.
    /// </summary>
    public Task<bool> ApplyWiredSnapshotAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    );

    /// <summary>
    /// A wired box's editor data, or null when the item is not wired or the caller may not read
    /// the room's wired.
    /// </summary>
    public Task<WiredDataSnapshot?> GetWiredDataSnapshotByFloorItemIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    );

    /// <summary>
    /// All variables in the room, or null when the caller may not read the room's wired.
    /// </summary>
    public Task<WiredVariablesSnapshot?> GetWiredVariablesSnapshotAsync(
        ActionContext ctx,
        CancellationToken ct
    );

    /// <summary>
    /// Variable values bound to one target, saying whether the target is in the room at all, or
    /// null when the caller may not read the room's wired.
    /// </summary>
    public Task<WiredObjectVariablesSnapshot?> GetAllVariablesForBindingAsync(
        ActionContext ctx,
        WiredVariableBinding binding,
        CancellationToken ct
    );

    /// <summary>
    /// The wired settings tab data, or null when the caller may not read the room's wired.
    /// </summary>
    public Task<WiredRoomSettingsSnapshot?> GetWiredRoomSettingsAsync(
        ActionContext ctx,
        CancellationToken ct
    );

    /// <summary>
    /// Updates who may read and modify wired plus the room's wired timezone. Owner only.
    /// </summary>
    public Task<bool> SetWiredRoomSettingsAsync(
        ActionContext ctx,
        WiredPermissionFlags modifyPermissionMask,
        WiredPermissionFlags readPermissionMask,
        string timezone,
        CancellationToken ct
    );

    /// <summary>
    /// Wired load and capacity figures, or null when the caller may not read the room's wired.
    /// </summary>
    public Task<WiredRoomStatsSnapshot?> GetWiredRoomStatsAsync(
        ActionContext ctx,
        CancellationToken ct
    );

    /// <summary>
    /// The wired monitor's error list, or null when the caller may not read the room's wired.
    /// </summary>
    public Task<ImmutableArray<WiredErrorLogSnapshot>?> GetWiredErrorLogsAsync(
        ActionContext ctx,
        CancellationToken ct
    );

    /// <summary>
    /// A page of the room's wired log ("View full logs"), or null when the caller may not read
    /// the room's wired.
    /// </summary>
    public Task<WiredRoomLogPageSnapshot?> GetWiredRoomLogsAsync(
        ActionContext ctx,
        int page,
        int pageSize,
        int levelFilter,
        int sourceFilter,
        string query,
        CancellationToken ct
    );

    /// <summary>
    /// Empties the error list. Requires wired modify permission.
    /// </summary>
    public Task<bool> ClearWiredErrorLogsAsync(ActionContext ctx, CancellationToken ct);

    /// <summary>
    /// One variable plus every furni or user currently holding a value for it, or null when the
    /// caller may not read the room wired or the variable is unknown.
    /// </summary>
    public Task<WiredVariableInfoAndHoldersSnapshot?> GetWiredVariableHoldersAsync(
        ActionContext ctx,
        WiredVariableId variableId,
        CancellationToken ct
    );

    /// <summary>
    /// Edits, gives or takes away a variable on one target from the wired menu. Requires wired
    /// modify permission; the target id is a room object id for furni and users.
    /// </summary>
    public Task<bool> ApplyWiredVariableMenuOperationAsync(
        ActionContext ctx,
        WiredVariableBinding binding,
        WiredVariableId variableId,
        WiredVariableMenuOperationType operation,
        WiredVariableValue value,
        CancellationToken ct
    );

    /// <summary>
    /// One page of who holds a permanent user variable (Variable Management), or null when the
    /// caller may not read the room's wired or the variable is not one it manages.
    /// </summary>
    public Task<WiredVariableOwnersPageSnapshot?> GetWiredVariableOwnersPageAsync(
        ActionContext ctx,
        WiredVariableId variableId,
        int page,
        int pageSize,
        int sortType,
        int userTypeFilter,
        CancellationToken ct
    );

    /// <summary>
    /// What one user, pet or bot (by player, pet or bot id) holds of the room's permanent user
    /// variables, or null when the caller may not read the room's wired or the entity is not
    /// found.
    /// </summary>
    public Task<WiredEntityPermanentVariablesSnapshot?> GetWiredEntityPermanentVariablesAsync(
        ActionContext ctx,
        int entityType,
        int entityId,
        CancellationToken ct
    );

    /// <summary>
    /// Variable Management edits, gives or takes away a permanent user variable on one user, pet
    /// or bot, present in the room or not. Requires wired modify permission.
    /// </summary>
    public Task<bool> ApplyWiredVariableManagementChangeAsync(
        ActionContext ctx,
        int entityType,
        int entityId,
        WiredVariableId variableId,
        WiredVariableMenuOperationType operation,
        WiredVariableValue value,
        CancellationToken ct
    );

    /// <summary>
    /// Takes a stored furni or user variable from everything that holds it, in the room or not.
    /// Requires wired modify permission; false when the caller lacks it.
    /// </summary>
    public Task<bool> RemoveWiredVariableFromAllHoldersAsync(
        ActionContext ctx,
        WiredVariableId variableId,
        CancellationToken ct
    );

    /// <summary>
    /// The wired menu's room state (<c>WiredUpdateRoom</c>). A reload, for anyone who may modify
    /// the room's wired, writes everything the room holds; a rollback, for the owner or staff,
    /// puts every furni the room loaded back where and as it was loaded. Either way everyone is
    /// sent out and the room unloads, so it is read from the database again. Returns who was
    /// sent out, for the caller to close their sessions and send back in; empty when the asker
    /// may not.
    /// </summary>
    public Task<ImmutableArray<PlayerId>> UpdateWiredRoomStateAsync(
        ActionContext ctx,
        bool rollback,
        CancellationToken ct
    );
}
