using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Events.Wired;

/// <summary>
/// A builder asked a trigger's stack to run as though the trigger had fired for them
/// (<see cref="RoomEvent.CausedBy"/>): the trigger is not asked whether it hears anything, the
/// selectors, add-ons and conditions of its stack decide as for any firing.
/// </summary>
[GenerateSerializer]
public sealed record WiredTestRunEvent : RoomEvent
{
    [Id(0)]
    public required RoomObjectId TriggerId { get; init; }
}
