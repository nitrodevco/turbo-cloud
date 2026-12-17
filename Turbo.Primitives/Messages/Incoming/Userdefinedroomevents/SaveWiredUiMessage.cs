using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

/// <summary>New contents for a wired UI furni, as its editor holds them.</summary>
public record SaveWiredUiMessage : IMessageEvent
{
    public required WiredUiSnapshot Ui { get; init; }
}
