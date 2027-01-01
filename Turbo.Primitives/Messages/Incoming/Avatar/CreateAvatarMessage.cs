using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Avatar;

/// <summary>Client build 153's avatar switcher making another avatar of the account.</summary>
public record CreateAvatarMessage : IMessageEvent
{
    public required string Name { get; init; }

    /// <summary><c>M</c> or <c>F</c>.</summary>
    public required string Gender { get; init; }

    public required string Figure { get; init; }

    /// <summary>A starter room type; the client has none to choose and always sends it empty.</summary>
    public required string RoomType { get; init; }

    public required bool IsProfilePublic { get; init; }

    /// <summary>The client's number for the request, which the answer carries back.</summary>
    public required int RequestId { get; init; }
}
