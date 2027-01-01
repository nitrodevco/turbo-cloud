using Turbo.Primitives.Settings;

namespace Turbo.Crypto.Configuration;

/// <summary>
/// Encrypting the game connection (<c>Turbo:Crypto</c>, <c>docs/packet-ids.md</c>): whether
/// clients are given the key to do it, and which way it goes. The key pair itself is kept with the
/// packet ids and changes with them.
/// </summary>
public class CryptoConfig
{
    public const string SECTION_NAME = "Turbo:Crypto";

    /// <summary>
    /// Whether clients are given the hotel's public key, and so encrypt their connection. It
    /// takes effect with the next client published. Clients without the key still connect,
    /// unencrypted, and clients that have it stay encrypted after this is turned off.
    /// </summary>
    [LiveSetting]
    public bool Enabled { get; init; }

    /// <summary>
    /// Whether the server encrypts what it sends too. What an encrypting client sends always is.
    /// </summary>
    public bool EnableServerToClientEncryption { get; init; } = true;
}
