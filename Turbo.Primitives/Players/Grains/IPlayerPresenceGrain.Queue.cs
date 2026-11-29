using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Players.Grains;

/// <summary>
/// Waiting in a full room's line (<c>IRoomGrain.JoinQueueAsync</c>, <c>docs/room-queue.md</c>).
/// The pending entry names the room (<c>RoomEntryState.Queued</c>); a spectator also takes the
/// room's stream, as a watch does, without becoming one of its visitors: no active room, no
/// avatar, counted nowhere. Flows. The room tells the last two and never awaits them.
/// </summary>
public partial interface IPlayerPresenceGrain
{
    /// <summary>
    /// Starts the player's watch of the room whose line they wait in, as its spectator: its
    /// stream first, then the place and its view (<c>IRoomGrain.StartSpectatingAsync</c>), then
    /// only the publishes after that view. Driven by <c>IRoomService</c> once the room said a
    /// spectator's place is free; with none left by then, they keep waiting blind.
    /// </summary>
    public Task SpectateRoomAsync(RoomId roomId, CancellationToken ct);

    /// <summary>
    /// The room the player watches from its line gave them a place: they walk in where they
    /// stand (<c>IRoomGrain.WalkInFromLineAsync</c>, which the room answers only while the place
    /// is still theirs), the stream they watched it through becoming their room's. One asking
    /// for the room again meanwhile is left to that entry; one who moved on gives the place back.
    /// Told by the room, never awaited: it calls the room back to make the avatar.
    /// </summary>
    public Task EnterQueuedRoomAsync(RoomId roomId, PlayerId ownerId, CancellationToken ct);

    /// <summary>
    /// The room let the player go from its line: its door is shut to them now
    /// (<paramref name="refused"/>: told <c>CantConnect</c> with <c>room.queue.error.generic</c>,
    /// which the client answers with Quit), or it closed or unloaded (<c>CloseConnection</c>).
    /// Ends their watch and their pending entry. Never calls the room back, so a room tells it
    /// from inside its own turn.
    /// </summary>
    public Task OnLeftRoomQueueAsync(RoomId roomId, bool refused, CancellationToken ct);
}
