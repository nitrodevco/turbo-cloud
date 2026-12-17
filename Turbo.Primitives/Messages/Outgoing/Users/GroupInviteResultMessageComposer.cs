using Orleans;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Messages.Outgoing.Users;

/// <summary>What came of inviting somebody, from the invite friends window or the info stand.</summary>
[GenerateSerializer, Immutable]
public sealed record GroupInviteResultMessageComposer : IComposer
{
    /// <summary>0 when the room is no group's homeroom.</summary>
    [Id(0)]
    public required GuildId GuildId { get; init; }

    /// <summary>Who was to be invited, as asked: the client waits for this id.</summary>
    [Id(1)]
    public required PlayerId PlayerId { get; init; }

    [Id(2)]
    public required GuildInvitationResultType Result { get; init; }
}
