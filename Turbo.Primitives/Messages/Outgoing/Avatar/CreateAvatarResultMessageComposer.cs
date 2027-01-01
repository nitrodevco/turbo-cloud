using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>
/// The avatar made, or why none was, answering <c>CreateAvatar</c> (client build 153), which
/// switches to a new avatar at once.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record CreateAvatarResultMessageComposer : IComposer
{
    /// <summary>The new avatar; null when none was made.</summary>
    [Id(0)]
    public required AccountAvatarSnapshot? Avatar { get; init; }

    /// <summary>Why none was made; written as the avatar's id.</summary>
    [Id(1)]
    public required CreateAvatarFailureType Failure { get; init; }

    [Id(2)]
    public required int RequestId { get; init; }
}
