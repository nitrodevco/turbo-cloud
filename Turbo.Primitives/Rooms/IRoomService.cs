using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums.Messenger;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms;

public partial interface IRoomService
{
    /// <summary>Follows an online friend into their active room when normal room entry allows it.</summary>
    public Task<FollowFriendErrorCodeType?> FollowFriendAsync(
        PlayerId playerId,
        PlayerId friendId,
        CancellationToken ct
    );

    /// <summary>
    /// Checks access using hydrated room metadata and loads contents only if allowed, then
    /// rechecks access before returning. <paramref name="password"/>
    /// is only consulted for password doors; <paramref name="bypassDoor"/> is for server-driven
    /// moves (teleporters) that ignore the door mode but still honour bans and capacity.
    /// </summary>
    public Task<RoomEntryAccessType> CheckRoomEntryAccessAsync(
        PlayerId playerId,
        RoomId roomId,
        string? password,
        bool bypassDoor,
        CancellationToken ct
    );

    /// <summary>
    /// Acts on an access decision from <see cref="CheckRoomEntryAccessAsync"/>: opens the
    /// connection, then either streams the room, rings the doorbell, puts the player in the line
    /// of a full room, or reports the rejection. <paramref name="password"/> and
    /// <paramref name="bypassDoor"/> are what the decision was asked with: the line asks them
    /// again when the player's turn comes.
    /// </summary>
    public Task OpenRoomForPlayerIdAsync(
        ActionContext ctx,
        PlayerId playerId,
        RoomId roomId,
        RoomEntryAccessType access,
        string? password,
        bool bypassDoor,
        CancellationToken ct
    );

    /// <summary>
    /// The queue window's change button (<c>ChangeQueue</c>) for the line the player waits in: to
    /// watch the room as a spectator, or back. Nothing for a player waiting in no line.
    /// </summary>
    public Task ChangeQueueAsync(
        PlayerId playerId,
        RoomQueueTargetType target,
        CancellationToken ct
    );

    /// <summary>
    /// A controller inside <c>ctx.RoomId</c> answered the doorbell for the named player.
    /// </summary>
    public Task AnswerDoorbellAsync(
        ActionContext ctx,
        string playerName,
        bool accepted,
        CancellationToken ct
    );
    public Task CloseRoomForPlayerAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// Kicks a player: the room removes the avatar, the service closes the session. False when the
    /// room refused (the actor may not kick them) or they were not in it.
    /// </summary>
    public Task<bool> KickPlayerAsync(ActionContext ctx, PlayerId targetId, CancellationToken ct);

    /// <summary>Bans a player from the room, sending them out if inside. False when the room refused.</summary>
    public Task<bool> BanPlayerAsync(
        ActionContext ctx,
        PlayerId targetId,
        RoomBanDurationType duration,
        CancellationToken ct
    );

    /// <summary>Deletes the owner's room, evicting everyone inside first.</summary>
    public Task DeleteRoomAsync(ActionContext ctx, CancellationToken ct);
    public Task ClickTileAsync(ActionContext ctx, int targetX, int targetY, CancellationToken ct);
    public Task PickupItemInRoomAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        bool confirmed,
        CancellationToken ct
    );
    public Task UseItemInRoomAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct,
        int param = -1
    );
    public Task ClickItemInRoomAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct,
        int param = -1
    );
}
