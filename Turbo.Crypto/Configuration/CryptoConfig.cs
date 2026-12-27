using Turbo.Primitives.Settings;

namespace Turbo.Crypto.Configuration;

/// <summary>
/// Encrypting the game connection (<c>Turbo:Crypto</c>, <c>docs/packet-ids.md</c>): whether
/// clients are built to do it, and the key pair the exchange is signed with.
/// </summary>
public class CryptoConfig
{
    public const string SECTION_NAME = "Turbo:Crypto";

    /// <summary>The setting the server saves the pair it makes as.</summary>
    public const string KEY_PAIR_PATH = $"{SECTION_NAME}:{nameof(KeyPair)}";

    /// <summary>
    /// Whether a client build is given the hotel's public key, and so encrypts its connection.
    /// It takes effect with the next client build. Clients built without the key still connect,
    /// unencrypted, and clients built with it stay encrypted after this is turned off.
    /// </summary>
    [LiveSetting]
    public bool Enabled { get; init; }

    /// <summary>
    /// The hotel's RSA key pair: a private key in PKCS#8, as base64. The server makes one and
    /// saves it here when the first client build asks for it. A client built with another pair
    /// cannot connect, so build the client again after changing it or putting it back.
    /// </summary>
    [LiveSetting]
    [SecretSetting]
    public string KeyPair { get; init; } = "";

    /// <summary>
    /// Whether the server encrypts what it sends too. What an encrypting client sends always is.
    /// </summary>
    public bool EnableServerToClientEncryption { get; init; } = true;
}
