using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>
/// The account's avatars, answering <c>GetAvatarList</c> (client build 153). The avatar asking is
/// always among them: the client takes an empty list for a failure.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AvatarListMessageComposer : IComposer
{
    [Id(0)]
    public required AvatarRosterSnapshot Roster { get; init; }
}
