using Turbo.Primitives.Crypto;

namespace Turbo.Primitives.Networking.Protocol;

/// <summary>
/// What makes a client the hotel's own: the packet ids it speaks and the public key it encrypts
/// with, which is null while the hotel's clients do not encrypt.
/// </summary>
public sealed record ClientManifest(PacketManifest Ids, RsaPublicKey? Encryption);
