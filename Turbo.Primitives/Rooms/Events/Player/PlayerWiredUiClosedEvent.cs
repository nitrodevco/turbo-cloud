using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Events.Player;

/// <summary>A wired window the player had open was closed: by them, by wired or for another one.</summary>
[GenerateSerializer]
public sealed record PlayerWiredUiClosedEvent : PlayerEvent
{
    /// <summary>The wired UI furni the window belongs to.</summary>
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }
}
