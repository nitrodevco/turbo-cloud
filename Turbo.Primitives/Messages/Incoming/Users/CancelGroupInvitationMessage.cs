using Turbo.Primitives.Guilds;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>The owner or an admin takes an invitation back in the members window.</summary>
public record CancelGroupInvitationMessage : IMessageEvent
{
    public GuildId GuildId { get; init; }
    public int InvitationId { get; init; }
}
