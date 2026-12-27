using Microsoft.Extensions.Options;
using Turbo.Crypto.Configuration;
using Turbo.Primitives.Crypto;

namespace Turbo.Crypto;

/// <summary><see cref="IRsaKeyPairs"/>, on for clients by <see cref="CryptoConfig.Enabled"/>.</summary>
internal sealed class RsaKeyPairs(IOptionsMonitor<CryptoConfig> config) : IRsaKeyPairs
{
    public bool GivenToClients => config.CurrentValue.Enabled;

    public string Create() => RsaKeyPair.Create();

    public RsaPublicKey PublicKeyOf(string keyPair) => RsaKeyPair.Read(keyPair).ClientKey;
}
