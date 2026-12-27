using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Crypto;

/// <summary>The key clients are built with to encrypt their connection (<c>docs/packet-ids.md</c>).</summary>
public interface IEncryptionKeys
{
    /// <summary>
    /// The public key the next client is built with, or null while encryption is off. The first
    /// call with encryption on and no key pair set makes the hotel's pair and saves it.
    /// </summary>
    public Task<RsaPublicKey?> GetClientKeyAsync(CancellationToken ct);
}
