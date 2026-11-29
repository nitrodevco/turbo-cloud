using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Grains;

/// <summary>A player in the room's line (<see cref="Modules.RoomQueueModule"/>).</summary>
internal sealed class RoomQueueEntry
{
    public required PlayerId PlayerId { get; init; }

    /// <summary>
    /// The password they came to the door with: the door is asked again with it, and with the
    /// way they came (<see cref="Arrival"/>), when their turn comes, so one that changed meanwhile
    /// lets them in only if it still would.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// How they came to the door (a teleporter's far half, a plugin's linked pair, a plain
    /// entry), which their turn sends them in by, and which says whether they pass the door.
    /// </summary>
    public RoomEntrySnapshot Arrival { get; set; } = RoomEntrySnapshot.Default;

    /// <summary>Watching the room while they wait, with no avatar in it.</summary>
    public bool IsSpectating { get; set; }
}
