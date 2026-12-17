using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

/// <summary>Asks for the contents of a wired UI furni, to edit them.</summary>
public record GetWiredUiEditorMessage : IMessageEvent
{
    public required RoomObjectId FurniId { get; init; }
}
