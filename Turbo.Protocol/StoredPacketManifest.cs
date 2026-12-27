using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Protocol;

/// <summary>
/// A manifest as the hotel keeps it: with the key pair clients built from it encrypt with, or null
/// when none was made for it. One row holds both, so ids and key never change apart.
/// </summary>
internal sealed record StoredPacketManifest(PacketManifest Manifest, string? KeyPair)
{
    /// <summary>Never the private key.</summary>
    public override string ToString() => Manifest.Revision;
}
