using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>Closes a wired window the user has open.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiHideMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }
}
