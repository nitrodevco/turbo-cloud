using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Watching;

namespace Turbo.Primitives.Rooms.Grains;

/// <summary>
/// A full room's line (<c>docs/room-queue.md</c>): whoever the room would let in but for its
/// being full (<see cref="Enums.RoomEntryAccessType.Queue"/>) waits there for a place, blind or
/// watching the room with no avatar in it. The room keeps the line and tells each waiter where
/// they stand; <c>IRoomService</c> and the waiter's presence drive the entering and the watching,
/// because the room never awaits a presence's flow.
/// </summary>
public partial interface IRoomGrain
{
    /// <summary>
    /// Puts the player at the back of the line, or keeps their place when they are in it already
    /// (waiting blind again: a client that asks again has dropped what it showed), and tells them
    /// where they stand. False when the line is full. The password and the way they came
    /// (<paramref name="arrival"/>: whether it passes the door) are asked again when their turn
    /// comes, and they are sent in by that same way. One whose place is already held is sent in
    /// for it instead.
    /// </summary>
    public Task<bool> JoinQueueAsync(
        PlayerId playerId,
        string? password,
        RoomEntrySnapshot arrival,
        CancellationToken ct
    );

    /// <summary>
    /// The queue window's change button. True when a player waiting blind may watch the room
    /// now, and the caller starts their watch (<c>IPlayerPresenceGrain.SpectateRoomAsync</c>),
    /// which takes the place (<see cref="StartSpectatingAsync"/>); otherwise they are told again
    /// where they stand, and how they wait is unchanged.
    /// </summary>
    public Task<bool> ChangeQueueAsync(
        PlayerId playerId,
        RoomQueueTargetType target,
        CancellationToken ct
    );

    /// <summary>
    /// Takes a spectator's place for a player of the line and shows them the room, in one turn:
    /// YouAreSpectator, the room as an entry draws it with its room info, then where they stand,
    /// in the shape of a watch's view with the last publish it already shows. Null when there is
    /// no place left (they are told again where they stand) or they are no longer in the line.
    /// Asked once the player's presence holds the room's stream.
    /// </summary>
    public Task<RoomWatchView?> StartSpectatingAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// The spectator whose turn came walks in where they stand: their avatar is made the way they
    /// came to the door, and the rest of the entry returned with YouAreNotSpectator ahead of it.
    /// Null, with no avatar made, when the place held for them is gone (a ban, the room closing,
    /// the place running out): the room has told them so.
    /// </summary>
    public Task<ImmutableArray<IComposer>?> WalkInFromLineAsync(
        ActionContext ctx,
        PlayerSummarySnapshot snapshot,
        CancellationToken ct
    );

    /// <summary>
    /// Takes the player out of the line, or gives back the place held for them, and tells
    /// everyone behind where they stand now.
    /// </summary>
    public Task LeaveQueueAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// The player stands here and is about to walk in again (a reload, a forward to this room):
    /// a full room holds their place until they are back, rather than giving it to its line
    /// the moment their avatar is gone.
    /// </summary>
    public Task HoldPlaceForReentryAsync(PlayerId playerId, CancellationToken ct);
}
