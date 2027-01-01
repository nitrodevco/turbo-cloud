using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Avatar;

/// <summary>Client build 153's avatar switcher asking to go on as another avatar of the account.</summary>
public record SwitchAvatarMessage : IMessageEvent
{
    /// <summary>The client's number for the request, which the answer carries back.</summary>
    public required int RequestId { get; init; }

    public required string AvatarId { get; init; }
}
