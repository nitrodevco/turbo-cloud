using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Room.Avatar;

/// <summary>The own avatar turned whole to face a tile (build 116's drag to turn).</summary>
public record TurnToMessage : IMessageEvent
{
    public required int X { get; init; }
    public required int Y { get; init; }
}
