namespace Turbo.Primitives.Crypto;

/// <summary>
/// Makes and reads the RSA key pairs the hotel keeps with its packet ids
/// (<see cref="Networking.Protocol.IPacketProtocol"/>, <c>docs/packet-ids.md</c>). A pair is a
/// private key in PKCS#8, as base64, which holds the public half too.
/// </summary>
public interface IRsaKeyPairs
{
    /// <summary>Whether clients are given the hotel's public key, and so encrypt their connection.</summary>
    public bool GivenToClients { get; }

    /// <summary>A new pair.</summary>
    public string Create();

    /// <summary>The half a client is given. Throws <see cref="System.InvalidOperationException"/> when it is no pair.</summary>
    public RsaPublicKey PublicKeyOf(string keyPair);
}
