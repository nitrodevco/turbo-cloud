using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Avatar;

/// <summary>
/// "Confirm" in client build 116's paid name change window: the player changes their name to the
/// one they checked, for the offer's price.
/// </summary>
public record PurchaseNameChangeMessage : IMessageEvent
{
    public required string Name { get; init; }
}
