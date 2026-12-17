using System.Collections.Generic;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>
/// A room as a JSON file, to build it again somewhere else: its plan, look and settings, every furni
/// with its place, state and wired, its bots and pets. <see cref="IRoomCopyService"/> writes one of a
/// room of this hotel and builds a room from one; the QX script "Room Copy" writes one of a room on
/// Habbo, as its client was told of it. The ids in it are the hotel's it came from and mean nothing
/// here but to the rest of the file. Every list is empty when the file leaves it out; what the script
/// could not read is null.
/// </summary>
public sealed record RoomCopy
{
    /// <summary>What <see cref="Format"/> says in a file of this kind.</summary>
    public const string FORMAT = "turbo-room-copy";

    /// <summary>The newest layout of the file this hotel reads.</summary>
    public const int VERSION = 1;

    public string? Format { get; init; }
    public int Version { get; init; }

    /// <summary>Whether the room is whole: a script stopped early writes what it had.</summary>
    public bool Complete { get; init; }

    public RoomCopySummary? Summary { get; init; }
    public RoomCopyRoom? Room { get; init; }
    public RoomCopyModel? Model { get; init; }
    public RoomCopyPaint? Paint { get; init; }
    public IReadOnlyList<RoomCopyFloorItem> FloorItems { get; init; } = [];
    public IReadOnlyList<RoomCopyWallItem> WallItems { get; init; } = [];
    public IReadOnlyList<RoomCopyVariable> Variables { get; init; } = [];
    public IReadOnlyList<RoomCopyBot> Bots { get; init; } = [];
    public IReadOnlyList<RoomCopyPet> Pets { get; init; } = [];
}
