namespace Turbo.Rooms.Grains;

/// <summary>
/// A place the room's line keeps for the player whose turn came, until when (room time, ms), and
/// whether they walk in from watching the room (<see cref="Modules.RoomQueueModule"/>).
/// </summary>
internal readonly record struct RoomHeldPlace(long ExpiresAtMs, bool FromSpectating);
