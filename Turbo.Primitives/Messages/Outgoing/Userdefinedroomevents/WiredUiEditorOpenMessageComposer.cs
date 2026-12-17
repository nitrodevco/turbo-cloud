using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>A wired UI furni was used: the client asks for its contents (<c>GetWiredUiEditor</c>).</summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiEditorOpenMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }
}
