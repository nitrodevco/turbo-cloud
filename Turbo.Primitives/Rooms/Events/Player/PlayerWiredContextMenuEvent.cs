using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Events.Player;

/// <summary>A player pressed a "Context Menu Item" in a user's or a furni's menu.</summary>
[GenerateSerializer]
public sealed record PlayerWiredContextMenuEvent : PlayerEvent
{
    /// <summary>The item's button id, the name its trigger waits for.</summary>
    [Id(0)]
    public required string ButtonId { get; init; }

    /// <summary>Whether it was in a user's menu rather than a furni's.</summary>
    [Id(1)]
    public required bool IsUser { get; init; }

    /// <summary>The user or the furni whose menu it was, by the room's id.</summary>
    [Id(2)]
    public required RoomObjectId TargetId { get; init; }
}
