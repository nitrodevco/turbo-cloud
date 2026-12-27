using System.Collections.Generic;
using Turbo.Primitives.Crypto;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What a client is built with: the packet manifest (<see cref="Primitives.Networking.Protocol.PacketManifest"/>)
/// and the public key it encrypts its connection with, null on a hotel that has encryption off.
/// </summary>
public sealed record ClientBuildManifestResponse(
    string Revision,
    RsaPublicKey? Encryption,
    IReadOnlyDictionary<string, int> Incoming,
    IReadOnlyDictionary<string, int> Outgoing
);
