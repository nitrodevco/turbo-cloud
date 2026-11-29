using Turbo.Primitives.Players;

namespace Turbo.Rooms.Grains;

/// <summary>A player in the room's line (<see cref="Modules.RoomQueueModule"/>).</summary>
internal sealed class RoomQueueEntry
{
    public required PlayerId PlayerId { get; init; }

    /// <summary>
    /// The password they came to the door with, and whether they came a way that passes it (a
    /// teleporter): the door is asked again with both when their turn comes, so one that
    /// changed meanwhile lets them in only if it still would.
    /// </summary>
    public string? Password { get; set; }

    public bool BypassDoor { get; set; }

    /// <summary>Watching the room while they wait, with no avatar in it.</summary>
    public bool IsSpectating { get; set; }
}
