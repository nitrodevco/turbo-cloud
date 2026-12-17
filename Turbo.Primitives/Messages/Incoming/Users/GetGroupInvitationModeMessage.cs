using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Asks who may invite the player to a group.</summary>
public record GetGroupInvitationModeMessage : IMessageEvent;
