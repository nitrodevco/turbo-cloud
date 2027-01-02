using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>
/// Writes a room to a <see cref="RoomCopy"/> and builds a new room from one, of this hotel or
/// another. Furni are known by their class names; everything that names a furni by its id (wired
/// picks and snapshots, teleporters, variables) is given the new furni's. What the copy cannot bring
/// (a furni this hotel does not have, a chest's contents, what belongs to other players) is left out
/// and said in the plan.
/// </summary>
public interface IRoomCopyService
{
    /// <summary>
    /// The room as a copy, read from what the hotel stores of it once what waits to be written is;
    /// the room is not loaded for it. Null when there is no such room. Left out is what is not the
    /// room's to share: its password, its Web API keys, what its reward boxes give, what is in its
    /// chests and presents, and what its variables hold for players.
    /// </summary>
    public Task<RoomCopy?> ExportAsync(RoomId roomId, CancellationToken ct);

    /// <summary>What building the copy would make; nothing is changed.</summary>
    public Task<RoomCopyOutcome<RoomCopyPlan>> PlanAsync(RoomCopy copy, CancellationToken ct);

    /// <summary>
    /// What building the copy as <paramref name="target"/> would make, or why
    /// <see cref="BuildAsync"/> would refuse to before it makes anything: the room's name, how
    /// many rooms the owner may have, a model to make it on. Nothing is changed.
    /// </summary>
    public Task<RoomCopyOutcome<RoomCopyPlan>> PlanAsync(
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    );

    /// <summary>
    /// Makes the room. Its furni, bots and pets are made for the owner and written with the room's
    /// look and settings in one save; a room whose save fails is taken away again. The pictures its
    /// background and billboards show are taken into the hotel's own image library first.
    /// </summary>
    public Task<RoomCopyOutcome<BuiltRoomCopy>> BuildAsync(
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    );
}
