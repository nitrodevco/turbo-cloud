using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Room.Furniture;

/// <summary>
/// The info stand's relink dialog (build 116 on): the owner of a teleporter pairs it with
/// another of their teleporters in the room they are in.
/// </summary>
public record RelinkTeleportMessage : IMessageEvent
{
    public required int SourceItemId { get; init; }
    public required int TargetItemId { get; init; }
}
