using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Rejects every open group invitation, on every page.</summary>
public record RejectAllGroupInvitationsMessage : IMessageEvent;
