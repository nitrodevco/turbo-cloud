using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Invites somebody in the room to the group whose homeroom it is.</summary>
public record InviteRoomUserToGroupMessage : IMessageEvent
{
    public PlayerId PlayerId { get; init; }
}
