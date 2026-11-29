using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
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
    /// where they stand. False when the line is full. The door they came through
    /// (<paramref name="password"/>, <paramref name="bypassDoor"/>) is asked again when their
    /// turn comes.
    /// </summary>
    public Task<bool> JoinQueueAsync(
        PlayerId playerId,
        string? password,
        bool bypassDoor,
        CancellationToken ct
    );

    /// <summary>
    /// The queue window's change button. True when the player now watches the room as a
    /// spectator, and the caller starts their watch (<c>IPlayerPresenceGrain.SpectateRoomAsync</c>);
    /// otherwise they are told again where they stand, and how they wait is unchanged.
    /// </summary>
    public Task<bool> ChangeQueueAsync(
        PlayerId playerId,
        RoomQueueTargetType target,
        CancellationToken ct
    );

    /// <summary>
    /// What a spectator is shown of the room as their watch starts, in the shape of a watch's
    /// view: YouAreSpectator, the room as an entry draws it with its room info, then where they
    /// stand in the line, and the last publish it already shows. Null when they no longer watch
    /// it from its line.
    /// </summary>
    public Task<RoomWatchView?> GetSpectatorViewAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// Takes the player out of the line, or gives back the place held for them, and tells
    /// everyone behind where they stand now.
    /// </summary>
    public Task LeaveQueueAsync(PlayerId playerId, CancellationToken ct);
}
