using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

/// <summary>
/// A button, a choice or a key pressed in a wired window, or the window closed (<c>close</c>).
/// </summary>
public record WiredUiInputMessage : IMessageEvent
{
    public required RoomObjectId FurniId { get; init; }

    /// <summary>The client's own count, sent back with the answer.</summary>
    public required int RequestId { get; init; }

    /// <summary><c>primary</c>, <c>secondary</c>, <c>close</c>, a key's name or a choice's id.</summary>
    public required string Input { get; init; }

    /// <summary>Build 140 always sends it empty.</summary>
    public required string Value { get; init; }
}
