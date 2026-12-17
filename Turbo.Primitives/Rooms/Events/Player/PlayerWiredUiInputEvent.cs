using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Events.Player;

/// <summary>A button, a choice or a key was pressed in a wired window the player has open.</summary>
[GenerateSerializer]
public sealed record PlayerWiredUiInputEvent : PlayerEvent
{
    /// <summary>The wired UI furni the window belongs to.</summary>
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }

    /// <summary>What was pressed, as the "UI Input received" box names it: <c>&lt;window&gt;.&lt;input&gt;</c>.</summary>
    [Id(1)]
    public required string InputPath { get; init; }
}
