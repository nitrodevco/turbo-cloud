using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Users;

/// <summary>How many group invitations the player has open, for the toolbar. The client forgets it at login.</summary>
[GenerateSerializer, Immutable]
public sealed record GroupInvitationCountMessageComposer : IComposer
{
    [Id(0)]
    public required int PendingCount { get; init; }
}
