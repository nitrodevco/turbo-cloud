using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>The answer to <c>SaveWiredUi</c>: the editor closes, or shows why not.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiSaveResultMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }

    [Id(1)]
    public required WiredUiSaveErrorType Error { get; init; }
}
