using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Users;

/// <summary>Who may invite the player to a group, asked for or just changed.</summary>
[GenerateSerializer, Immutable]
public sealed record GroupInvitationModeMessageComposer : IComposer
{
    [Id(0)]
    public required GuildInvitationResultType Result { get; init; }

    /// <summary>The mode in force, which a refused change leaves as it was.</summary>
    [Id(1)]
    public required GuildInvitationModeType Mode { get; init; }
}
