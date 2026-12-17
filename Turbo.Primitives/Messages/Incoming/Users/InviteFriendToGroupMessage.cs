using Turbo.Primitives.Guilds;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Invites a friend from the group's invite friends window.</summary>
public record InviteFriendToGroupMessage : IMessageEvent
{
    public GuildId GuildId { get; init; }
    public PlayerId PlayerId { get; init; }
}
