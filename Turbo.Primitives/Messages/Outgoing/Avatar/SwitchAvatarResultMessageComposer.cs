using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>
/// The ticket another avatar logs in with, answering <c>SwitchAvatar</c> (client build 153): the
/// client closes this connection and logs in again with it.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record SwitchAvatarResultMessageComposer : IComposer
{
    [Id(0)]
    public required int RequestId { get; init; }

    [Id(1)]
    public required SwitchAvatarStatusType Status { get; init; }

    /// <summary>Empty unless <see cref="Status"/> is <see cref="SwitchAvatarStatusType.Ok"/>.</summary>
    [Id(2)]
    public required string Ticket { get; init; }

    /// <summary>Leaves the ticket out: it logs in as the avatar.</summary>
    public override string ToString() =>
        $"SwitchAvatarResultMessageComposer {{ RequestId = {RequestId}, Status = {Status} }}";
}
