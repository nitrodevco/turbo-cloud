using System.Collections.Generic;

namespace Turbo.Primitives.Networking.Protocol;

/// <summary>
/// Which header each packet has, as a client reads it: the packets it receives
/// (<see cref="Incoming"/>) and the ones it sends (<see cref="Outgoing"/>), each by the name the
/// client knows it by (<c>AuthenticationOKMessage</c>, <c>ClientHelloComposer</c>), and the
/// <see cref="Revision"/> its hello names. A client is built from one; the server stores the one
/// it speaks.
/// </summary>
public sealed record PacketManifest
{
    public required string Revision { get; init; }

    /// <summary>Packets the server writes and the client reads: name, then header.</summary>
    public required IReadOnlyDictionary<string, int> Incoming { get; init; }

    /// <summary>Packets the client writes and the server reads: name, then header.</summary>
    public required IReadOnlyDictionary<string, int> Outgoing { get; init; }
}
