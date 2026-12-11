using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Events.Game;

/// <summary>
/// A tagger of a tag game (ice tag, roller skating, bunny run) tagged a skater, who is a tagger
/// now. It is an event of its own: wired's "user collides with furni" (<c>wf_trg_collision</c>)
/// is a furni wired moved catching a user, and a tag never fires it.
/// </summary>
[GenerateSerializer]
public sealed record TagHandedEvent : RoomEvent
{
    /// <summary>The tag game, as the furni data of its field numbers it (1 ice tag, 2 roller skating, 3 bunny run).</summary>
    [Id(0)]
    public required int TagGameId { get; init; }

    [Id(1)]
    public required RoomObjectId TaggerId { get; init; }

    [Id(2)]
    public required RoomObjectId TaggedId { get; init; }
}
