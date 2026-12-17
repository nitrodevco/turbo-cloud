using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Events.Avatar;

/// <summary>
/// An avatar took a step from one tile of a furni to another tile of the same one, which neither
/// leaves nor enters it.
/// </summary>
[GenerateSerializer]
public sealed record AvatarStepOnFurniEvent : AvatarEvent
{
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }
}
