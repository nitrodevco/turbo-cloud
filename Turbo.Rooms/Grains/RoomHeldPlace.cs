using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Grains;

/// <summary>
/// A place the room keeps for a player, until when (room time, ms): one whose turn in the line
/// came, the way they came to the door (<paramref name="Entry"/>) and whether they walk in from
/// watching the room, or one who stands here and is walking in again (a reload)
/// (<see cref="Modules.RoomQueueModule"/>).
/// </summary>
internal readonly record struct RoomHeldPlace(
    long ExpiresAtMs,
    RoomEntrySnapshot Entry,
    bool FromSpectating
);
