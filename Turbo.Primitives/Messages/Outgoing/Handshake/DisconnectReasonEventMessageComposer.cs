using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Handshake;

[GenerateSerializer, Immutable]
public sealed record DisconnectReasonEventMessageComposer : IComposer
{
    public const int ConcurrentLogin = 2;

    /// <summary>"You've been banned!" (<c>disconnected.still_banned</c>): a login while banned.</summary>
    public const int StillBanned = 10;

    /// <summary>"Idle disconnection!" (<c>disconnected.idle</c>; DisconnectReasonEvent.as:87, 147).</summary>
    public const int Idle = 112;

    /// <summary>
    /// "Incompatible client version" (<c>disconnected.incompatible_client_version</c>): the
    /// client's hello named a production the server does not serve.
    /// </summary>
    public const int IncompatibleClientVersion = 122;

    [Id(0)]
    public required int Reason { get; init; }
}
