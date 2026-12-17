using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Accepts or rejects one of the player's open group invitations.</summary>
public record RespondGroupInvitationMessage : IMessageEvent
{
    public int InvitationId { get; init; }

    /// <summary>Accept or Reject; the client sends nothing else.</summary>
    public GuildInvitationActionType Response { get; init; }
}
