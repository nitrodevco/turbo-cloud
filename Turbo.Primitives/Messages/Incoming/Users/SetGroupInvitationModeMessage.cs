using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Chooses who may invite the player to a group.</summary>
public record SetGroupInvitationModeMessage : IMessageEvent
{
    public GuildInvitationModeType Mode { get; init; }
}
