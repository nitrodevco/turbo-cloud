using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

/// <summary>A button of a "Context Menu Item" add-on pressed in a furni's or a user's menu.</summary>
public record WiredContextMenuSelectMessage : IMessageEvent
{
    public required bool IsUser { get; init; }

    /// <summary>The user's room index, or the furni as wired names it to the client (a wall item's id is negative).</summary>
    public required int ObjectId { get; init; }

    /// <summary>The add-on's furni id.</summary>
    public required RoomObjectId OptionId { get; init; }
}
