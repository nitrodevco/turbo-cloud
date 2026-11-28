using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Avatar;

/// <summary>
/// "Release name" in client build 116's paid name change window: an old name the player keeps
/// reserved is freed for anyone. Answered with the reserved names again.
/// </summary>
public record ReleaseReservedNameMessage : IMessageEvent
{
    /// <summary>The reserved name's id, as the list the client holds gives it.</summary>
    public required int ReservedNameId { get; init; }
}
