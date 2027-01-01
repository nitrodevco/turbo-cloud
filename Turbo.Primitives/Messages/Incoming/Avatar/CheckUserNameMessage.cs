using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Avatar;

public record CheckUserNameMessage : IMessageEvent
{
    public required string Name { get; init; }

    /// <summary>
    /// The paid name change asks, as client build 153 says; false from an older client and for
    /// any other name.
    /// </summary>
    public required bool IsPaidChange { get; init; }
}
